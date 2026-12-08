// Fast Hybrid Pose-Guided + Zoomed HandLandmarker Web Worker:
// - PoseLandmarker (lite, 256x192 GPU) locks onto physical Right Wrist (#16/#18/#20) at any distance (0.4m..3.0m).
// - Isolates ONLY the target Right Hand in a crisp 256x256 crop from 640x480 and runs HandLandmarker (numHands=1)
//   for maximum speed (~20-30fps) and razor-sharp fist/finger detection.
// - While HandLandmarker is locked, Pose only refreshes every 2nd frame to double speed; on any miss, Pose runs
//   immediately to rescue wrist position (meta[2] = 1) with zero tracking dropout!

import { HAND_LANDMARKS, HAND_META, HAND_IMG_FLOATS, HAND_STRIDE } from './feed-buffer.js';

let mp = null;
let fileset = null;
let handLandmarker = null;
let poseLandmarker = null;
let delegate = 'GPU';
let numHands = 1;
let lastHandTs = -1;
let lastPoseTs = -1;
let builds = 0;
let frameCount = 0;

let poseCanvas = null;
let poseCtx = null;
let cropCanvas = null;
let cropCtx = null;
let fullHandCanvas = null;
let fullHandCtx = null;

let lastPoseHand = null;
let lastPoseAt = 0;
let lastHandLocked = false;
let lastHandBox = null;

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

function nextFileset() {
  const b = builds++;
  if (b === 0) return fileset;
  const sep = fileset.wasmLoaderPath.includes('?') ? '&' : '?';
  return { ...fileset, wasmLoaderPath: `${fileset.wasmLoaderPath}${sep}b=${b}` };
}

function handOptions(url, del) {
  const o = {
    baseOptions: { modelAssetPath: url, delegate: del },
    runningMode: 'VIDEO',
    numHands,
    minHandDetectionConfidence: 0.22,
    minHandPresenceConfidence: 0.22,
    minTrackingConfidence: 0.20,
  };
  if (del === 'GPU') o.canvas = new OffscreenCanvas(1, 1);
  return o;
}

function poseOptions(url, del) {
  const o = {
    baseOptions: { modelAssetPath: url, delegate: del },
    runningMode: 'VIDEO',
    numPoses: 1,
    minPoseDetectionConfidence: 0.35,
    minPosePresenceConfidence: 0.35,
    minTrackingConfidence: 0.30,
    outputSegmentationMasks: false,
  };
  if (del === 'GPU') o.canvas = new OffscreenCanvas(1, 1);
  return o;
}

function warmUp(lm, isPose) {
  try {
    const c = new OffscreenCanvas(256, 256);
    c.getContext('2d').fillRect(0, 0, 256, 256);
    if (isPose) lm.detectForVideo(c, ++lastPoseTs);
    else lm.detectForVideo(c, ++lastHandTs);
  } catch {}
}

async function buildHand(models, wantDelegate) {
  let lastErr;
  for (const m of models) {
    const dels = wantDelegate === 'CPU' ? ['CPU'] : ['GPU', 'CPU'];
    for (const del of dels) {
      try {
        const next = await mp.HandLandmarker.createFromOptions(nextFileset(), handOptions(m.url, del));
        if (handLandmarker) handLandmarker.close();
        handLandmarker = next;
        delegate = del;
        lastHandTs = -1;
        warmUp(handLandmarker, false);
        return { model: m.model, delegate: del, source: m.source };
      } catch (err) {
        lastErr = err;
      }
    }
  }
  throw lastErr;
}

async function buildPose(models, wantDelegate) {
  if (!models || !models.length) return false;
  for (const m of models) {
    const dels = wantDelegate === 'CPU' ? ['CPU'] : ['GPU', 'CPU'];
    for (const del of dels) {
      try {
        const next = await mp.PoseLandmarker.createFromOptions(nextFileset(), poseOptions(m.url, del));
        if (poseLandmarker) poseLandmarker.close();
        poseLandmarker = next;
        lastPoseTs = -1;
        warmUp(poseLandmarker, true);
        return true;
      } catch (err) {
        console.warn('[handvision] pose init failed:', del, err && err.message || err);
      }
    }
  }
  return false;
}

function handednessSide(entry) {
  if (!entry || !entry[0]) return { side: 0, score: 0 };
  const name = entry[0].categoryName || entry[0].displayName || '';
  const score = entry[0].score || 0;
  if (name === 'Right') return { side: 1, score };
  if (name === 'Left') return { side: -1, score };
  return { side: 0, score };
}

function clampRect(r) {
  const w = Math.max(0.24, Math.min(1, r.w));
  const h = Math.max(0.28, Math.min(1, r.h));
  const x = Math.max(0, Math.min(1 - w, r.x));
  const y = Math.max(0, Math.min(1 - h, r.y));
  return { x, y, w, h };
}

function poseTargetHand(poseLm, handMode, aspect) {
  if (!poseLm || poseLm.length < 23) return null;
  const useLeft = handMode === 1;
  const wrist = poseLm[useLeft ? 15 : 16];
  const pinky = poseLm[useLeft ? 17 : 18];
  const index = poseLm[useLeft ? 19 : 20];
  const ls = poseLm[11], rs = poseLm[12];

  if (!wrist || (wrist.visibility ?? 0) < 0.35) return null;
  if (wrist.x < -0.05 || wrist.x > 1.05 || wrist.y < -0.05 || wrist.y > 1.05) return null;

  let hx = wrist.x * 0.45, hy = wrist.y * 0.45, wSum = 0.45;
  if (index && (index.visibility ?? 0) >= 0.25) { hx += index.x * 0.30; hy += index.y * 0.30; wSum += 0.30; }
  if (pinky && (pinky.visibility ?? 0) >= 0.25) { hx += pinky.x * 0.25; hy += pinky.y * 0.25; wSum += 0.25; }
  hx /= wSum; hy /= wSum;

  let shoulderW = 0.24;
  if (ls && rs && (ls.visibility ?? 0) >= 0.3 && (rs.visibility ?? 0) >= 0.3) {
    shoulderW = Math.hypot((ls.x - rs.x) * aspect, ls.y - rs.y);
  }
  const ch = Math.max(0.32, Math.min(0.68, shoulderW * 1.4));
  const cw = Math.max(0.26, Math.min(0.68, ch / Math.max(0.75, aspect)));
  const roi = (cw >= 0.66 && ch >= 0.66) ? null : clampRect({ x: hx - cw * 0.5, y: hy - ch * 0.5, w: cw, h: ch });

  return {
    x: Math.max(0, Math.min(1, hx)),
    y: Math.max(0, Math.min(1, hy)),
    side: useLeft ? -1 : 1,
    score: wrist.visibility ?? 0.8,
    roi,
  };
}

function drawPoseInput(bm) {
  const pw = 256, ph = Math.max(2, Math.round(256 * (bm.height / Math.max(1, bm.width))));
  if (!poseCanvas || poseCanvas.width !== pw || poseCanvas.height !== ph) {
    poseCanvas = new OffscreenCanvas(pw, ph);
    poseCtx = poseCanvas.getContext('2d');
  }
  poseCtx.drawImage(bm, 0, 0, bm.width, bm.height, 0, 0, pw, ph);
  return poseCanvas;
}

function drawFullHandInput(bm) {
  const fw = 384, fh = Math.max(2, Math.round(384 * (bm.height / Math.max(1, bm.width))));
  if (!fullHandCanvas || fullHandCanvas.width !== fw || fullHandCanvas.height !== fh) {
    fullHandCanvas = new OffscreenCanvas(fw, fh);
    fullHandCtx = fullHandCanvas.getContext('2d');
  }
  fullHandCtx.drawImage(bm, 0, 0, bm.width, bm.height, 0, 0, fw, fh);
  return fullHandCanvas;
}

function drawCrop(bm, roi) {
  const size = 256;
  if (!cropCanvas) {
    cropCanvas = new OffscreenCanvas(size, size);
    cropCtx = cropCanvas.getContext('2d');
  }
  const sx = Math.round(roi.x * bm.width);
  const sy = Math.round(roi.y * bm.height);
  const sw = Math.max(2, Math.round(roi.w * bm.width));
  const sh = Math.max(2, Math.round(roi.h * bm.height));
  cropCtx.drawImage(bm, sx, sy, sw, sh, 0, 0, size, size);
  return cropCanvas;
}

function handBoxRoi(lm, aspect) {
  let x0 = 1, y0 = 1, x1 = 0, y1 = 0;
  for (let i = 0; i < 21; i++) {
    if (lm[i].x < x0) x0 = lm[i].x; if (lm[i].x > x1) x1 = lm[i].x;
    if (lm[i].y < y0) y0 = lm[i].y; if (lm[i].y > y1) y1 = lm[i].y;
  }
  const cx = (x0 + x1) * 0.5, cy = (y0 + y1) * 0.5;
  const ch = Math.max(0.36, Math.min(0.70, Math.max(x1 - x0, y1 - y0) * 2.8));
  const cw = Math.max(0.28, Math.min(0.70, ch / Math.max(0.75, aspect)));
  return clampRect({ x: cx - cw * 0.5, y: cy - ch * 0.5, w: cw, h: ch });
}

self.onmessage = async e => {
  const msg = e.data;
  try {
    if (msg.type === 'frame') {
      if (!handLandmarker) {
        try { msg.bitmap.close(); } catch {}
        return;
      }
      const t0 = performance.now();
      frameCount++;
      const bm = msg.bitmap;
      const aspect = bm.width / Math.max(1, bm.height);
      const handMode = msg.handMode | 0;

      let poseHand = null;
      let handRes = null;
      let activeRoi = null;
      let usedCrop = false;

      try {
        // 1. Run lightweight 256x192 Pose every frame when hand isn't locked, or every 3rd frame when hand IS locked
        const needPose = poseLandmarker && handMode !== 2 && (!lastHandLocked || (frameCount % 3 === 0));
        if (needPose) {
          const pts = Math.max(Math.round(msg.ts), lastPoseTs + 1);
          lastPoseTs = pts;
          const pInput = drawPoseInput(bm);
          const pRes = poseLandmarker.detectForVideo(pInput, pts);
          if (pRes.landmarks && pRes.landmarks.length > 0) {
            poseHand = poseTargetHand(pRes.landmarks[0], handMode, aspect);
            if (poseHand) { lastPoseHand = poseHand; lastPoseAt = t0; }
          } else {
            lastPoseHand = null;
          }
        } else if (lastPoseHand && (t0 - lastPoseAt) < 160) {
          poseHand = lastPoseHand;
        }

        // 2. Single HandLandmarker pass per frame (zoomed 256x256 crop when guided by Pose/Hand, else 384x288)
        const hts = Math.max(Math.round(msg.ts), lastHandTs + 1);
        lastHandTs = hts;
        const guideRoi = (poseHand && poseHand.roi) ? poseHand.roi : (lastHandLocked ? lastHandBox : null);

        if (guideRoi) {
          activeRoi = guideRoi;
          usedCrop = true;
          handRes = handLandmarker.detectForVideo(drawCrop(bm, activeRoi), hts);
        } else {
          handRes = handLandmarker.detectForVideo(drawFullHandInput(bm), hts);
        }
      } finally {
        try { bm.close(); } catch {}
      }

      const lms = (handRes && handRes.landmarks) || [];
      const worlds = (handRes && handRes.worldLandmarks) || [];
      const hnds = (handRes && (handRes.handednesses || handRes.handedness)) || [];

      const outHands = [];
      for (let h = 0; h < lms.length && outHands.length < 2; h++) {
        const lm = lms[h];
        const wlm = worlds[h] || lm;
        const meta = handednessSide(hnds[h]);

        const mappedLm = new Array(HAND_LANDMARKS);
        for (let i = 0; i < HAND_LANDMARKS && i < lm.length; i++) {
          mappedLm[i] = activeRoi
            ? { x: activeRoi.x + lm[i].x * activeRoi.w, y: activeRoi.y + lm[i].y * activeRoi.h, z: lm[i].z || 0 }
            : { x: lm[i].x, y: lm[i].y, z: lm[i].z || 0 };
        }

        let side = meta.side;
        let score = meta.score;
        if (usedCrop && poseHand) {
          side = poseHand.side;
          score = Math.max(score, 0.90);
        } else if (poseHand && mappedLm.length >= 10) {
          const hx = 0.45 * mappedLm[5].x + 0.35 * mappedLm[9].x + 0.20 * mappedLm[0].x;
          const hy = 0.45 * mappedLm[5].y + 0.35 * mappedLm[9].y + 0.20 * mappedLm[0].y;
          if (Math.hypot(hx - poseHand.x, hy - poseHand.y) < 0.18) {
            side = poseHand.side;
            score = Math.max(score, 0.90);
          }
        }

        outHands.push({ side, score, poseFallback: 0, lm: mappedLm, world: wlm });
      }

      if (outHands.length > 0) {
        lastHandLocked = true;
        lastHandBox = handBoxRoi(outHands[0].lm, aspect);
      } else {
        lastHandLocked = false;
        lastHandBox = null;
      }

      // 3. Pose Wrist Rescue when HandLandmarker misses a blurred or far frame
      const hasTargetHand = poseHand && outHands.some(h => h.side === poseHand.side);
      if (poseHand && !hasTargetHand && outHands.length < 2) {
        const synthLm = new Array(HAND_LANDMARKS);
        const synthWorld = new Array(HAND_LANDMARKS);
        for (let i = 0; i < HAND_LANDMARKS; i++) {
          synthLm[i] = { x: poseHand.x, y: poseHand.y, z: 0 };
          synthWorld[i] = { x: 0, y: 0, z: 0 };
        }
        outHands.push({
          side: poseHand.side,
          score: poseHand.score,
          poseFallback: 1,
          lm: synthLm,
          world: synthWorld,
        });
      }

      const count = outHands.length;
      const data = new Float32Array(Math.max(1, count * HAND_STRIDE));
      for (let h = 0; h < count; h++) {
        const hand = outHands[h];
        const base = h * HAND_STRIDE;
        data[base] = hand.side;
        data[base + 1] = hand.score;
        data[base + 2] = hand.poseFallback;
        data[base + 3] = usedCrop ? 1 : 0;

        const imgOff = base + HAND_META;
        for (let i = 0; i < HAND_LANDMARKS; i++) {
          const o = imgOff + i * 3;
          data[o] = hand.lm[i].x;
          data[o + 1] = hand.lm[i].y;
          data[o + 2] = hand.lm[i].z || 0;
        }

        const wOff = imgOff + HAND_IMG_FLOATS;
        for (let i = 0; i < HAND_LANDMARKS && hand.world && i < hand.world.length; i++) {
          const o = wOff + i * 3;
          data[o] = hand.world[i].x;
          data[o + 1] = hand.world[i].y;
          data[o + 2] = hand.world[i].z || 0;
        }
      }

      self.postMessage(
        { type: 'result', id: msg.id, data, count, inferMs: performance.now() - t0, gain: 1, lum: 0.5, hybrid: !!poseLandmarker },
        [data.buffer]
      );
    } else if (msg.type === 'init') {
      numHands = msg.numHands || 1;
      const libSource = await loadLibrary(msg.libs);
      const info = await buildHand(msg.models, msg.delegate || 'GPU');
      const poseReady = await buildPose(msg.poseModels, info.delegate);
      self.postMessage({ type: 'ready', ...info, libSource, poseReady });
    } else if (msg.type === 'close') {
      if (handLandmarker) handLandmarker.close();
      if (poseLandmarker) poseLandmarker.close();
      handLandmarker = null;
      poseLandmarker = null;
    }
  } catch (err) {
    self.postMessage({ type: 'error', id: msg.id, message: err && err.message || String(err), fatal: msg.type === 'init' });
  }
};
