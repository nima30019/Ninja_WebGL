// Ultra-low-latency HandLandmarker Web Worker:
// - Passes ImageBitmap directly to MediaPipe when lighting is normal (zero extra canvas copy!).
// - No ROI crop blackout traps on fast slashes.

import { HAND_LANDMARKS, HAND_META, HAND_IMG_FLOATS, HAND_STRIDE } from './feed-buffer.js';

let mp = null;
let fileset = null;
let landmarker = null;
let delegate = 'GPU';
let numHands = 1;
let lastTs = -1;
let builds = 0;

async function loadLibrary(libs) {
  let lastErr;
  for (const l of libs) {
    try {
      mp = await import(l.lib);
      fileset = await mp.FilesetResolver.forVisionTasks(l.wasm, true);
      return l.source;
    } catch (err) {
      lastErr = err;
      mp = null;
    }
  }
  throw lastErr;
}

function makeOptions(url, del) {
  const o = {
    baseOptions: { modelAssetPath: url, delegate: del },
    runningMode: 'VIDEO',
    numHands,
    minHandDetectionConfidence: 0.45,
    minHandPresenceConfidence: 0.45,
    minTrackingConfidence: 0.45,
  };
  if (del === 'GPU') o.canvas = new OffscreenCanvas(1, 1);
  return o;
}

function warmUp() {
  try {
    const c = new OffscreenCanvas(192, 192);
    c.getContext('2d').fillRect(0, 0, 192, 192);
    landmarker.detectForVideo(c, ++lastTs);
  } catch {}
}

async function build(models, wantDelegate) {
  let lastErr;
  for (const m of models) {
    const dels = wantDelegate === 'CPU' ? ['CPU'] : ['GPU', 'CPU'];
    for (const del of dels) {
      try {
        const fs = builds++ === 0
          ? fileset
          : { ...fileset, wasmLoaderPath: `${fileset.wasmLoaderPath}${fileset.wasmLoaderPath.includes('?') ? '&' : '?'}b=${builds}` };
        const next = await mp.HandLandmarker.createFromOptions(fs, makeOptions(m.url, del));
        if (landmarker) landmarker.close();
        landmarker = next;
        delegate = del;
        lastTs = -1;
        warmUp();
        return { model: m.model, delegate: del, source: m.source };
      } catch (err) {
        lastErr = err;
      }
    }
  }
  throw lastErr;
}

function handednessSide(entry) {
  if (!entry || !entry[0]) return { side: 0, score: 0 };
  const name = entry[0].categoryName || entry[0].displayName || '';
  const score = entry[0].score || 0;
  if (name === 'Right') return { side: 1, score };
  if (name === 'Left') return { side: -1, score };
  return { side: 0, score };
}

self.onmessage = async e => {
  const msg = e.data;
  try {
    if (msg.type === 'frame') {
      if (!landmarker) {
        try { msg.bitmap.close(); } catch {}
        return;
      }
      const t0 = performance.now();
      const ts = Math.max(Math.round(msg.ts), lastTs + 1);
      lastTs = ts;

      let result;
      try {
        result = landmarker.detectForVideo(msg.bitmap, ts);
      } finally {
        try { msg.bitmap.close(); } catch {}
      }

      const lms = result.landmarks || [];
      const worlds = result.worldLandmarks || [];
      const hnds = result.handednesses || result.handedness || [];

      const count = Math.min(lms.length, 2);
      const data = new Float32Array(Math.max(1, count * HAND_STRIDE));
      for (let h = 0; h < count; h++) {
        const lm = lms[h];
        const wlm = worlds[h] || lm;
        const meta = handednessSide(hnds[h]);
        const base = h * HAND_STRIDE;
        data[base] = meta.side;
        data[base + 1] = meta.score;
        data[base + 2] = 0;
        data[base + 3] = 0;

        const imgOff = base + HAND_META;
        for (let i = 0; i < HAND_LANDMARKS && i < lm.length; i++) {
          const o = imgOff + i * 3;
          data[o] = lm[i].x;
          data[o + 1] = lm[i].y;
          data[o + 2] = lm[i].z || 0;
        }

        const wOff = imgOff + HAND_IMG_FLOATS;
        for (let i = 0; i < HAND_LANDMARKS && wlm && i < wlm.length; i++) {
          const o = wOff + i * 3;
          data[o] = wlm[i].x;
          data[o + 1] = wlm[i].y;
          data[o + 2] = wlm[i].z || 0;
        }
      }

      self.postMessage(
        { type: 'result', id: msg.id, data, count, inferMs: performance.now() - t0, gain: 1, lum: 0.5 },
        [data.buffer]
      );
    } else if (msg.type === 'init') {
      numHands = msg.numHands || 1;
      const libSource = await loadLibrary(msg.libs);
      const info = await build(msg.models, msg.delegate || 'GPU');
      self.postMessage({ type: 'ready', ...info, libSource });
    } else if (msg.type === 'close') {
      if (landmarker) landmarker.close();
      landmarker = null;
    }
  } catch (err) {
    self.postMessage({ type: 'error', id: msg.id, message: err && err.message || String(err), fatal: msg.type === 'init' });
  }
};
