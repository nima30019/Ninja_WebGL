// MediaPipe Hybrid Pose+Hand runner (Worker first for smooth WebGL FPS, main-thread fallback).

import { FrameCues } from './image-cues.js';
import { HAND_LANDMARKS, HAND_META, HAND_IMG_FLOATS, HAND_STRIDE } from './feed-buffer.js';

export const TASKS_VISION_VERSION = '1.0.1';
const CDN = `https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@${TASKS_VISION_VERSION}`;
const MODEL_CDN = 'https://storage.googleapis.com/mediapipe-models/hand_landmarker/hand_landmarker/float16/1/hand_landmarker.task';
const POSE_CDN = 'https://storage.googleapis.com/mediapipe-models/pose_landmarker/pose_landmarker_lite/float16/latest/pose_landmarker_lite.task';

function libCandidates(assetsBase) {
  const list = [];
  if (assetsBase) list.push({ lib: `${assetsBase}mediapipe/vision_bundle.js`, wasm: `${assetsBase}mediapipe/wasm`, source: 'local' });
  list.push({ lib: `${CDN}/vision_bundle.mjs`, wasm: `${CDN}/wasm`, source: 'cdn' });
  return list;
}

function modelCandidates(assetsBase) {
  const list = [];
  if (assetsBase) list.push({ url: `${assetsBase}models/hand_landmarker.task`, source: 'local', model: 'hand' });
  list.push({ url: MODEL_CDN, source: 'cdn', model: 'hand' });
  return list;
}

function poseModelCandidates(assetsBase) {
  const list = [];
  if (assetsBase) list.push({ url: `${assetsBase}models/pose_landmarker_lite.task`, source: 'local', model: 'pose_lite' });
  list.push({ url: POSE_CDN, source: 'cdn', model: 'pose_lite' });
  return list;
}

export function workerSupported() {
  return typeof Worker !== 'undefined' && typeof OffscreenCanvas !== 'undefined'
    && typeof createImageBitmap === 'function';
}

function unpackHands(data, count) {
  const hands = [];
  for (let h = 0; h < count; h++) {
    const base = h * HAND_STRIDE;
    const imgOff = base + HAND_META;
    const wOff = imgOff + HAND_IMG_FLOATS;
    const lm = new Array(HAND_LANDMARKS);
    const world = new Array(HAND_LANDMARKS);
    for (let i = 0; i < HAND_LANDMARKS; i++) {
      const o = imgOff + i * 3;
      const wo = wOff + i * 3;
      lm[i] = { x: data[o], y: data[o + 1], z: data[o + 2] };
      world[i] = { x: data[wo], y: data[wo + 1], z: data[wo + 2] };
    }
    hands.push({ side: data[base], score: data[base + 1], poseFallback: data[base + 2] > 0.5 ? 1 : 0, lm, world });
  }
  return hands;
}

function handednessSide(entry) {
  if (!entry || !entry[0]) return { side: 0, score: 0 };
  const name = entry[0].categoryName || entry[0].displayName || '';
  const score = entry[0].score || 0;
  if (name === 'Right') return { side: 1, score };
  if (name === 'Left') return { side: -1, score };
  return { side: 0, score };
}

export class WorkerHandDetector {
  static async create(o = {}) {
    const d = new WorkerHandDetector();
    d.async = true;
    d.mode = 'worker';
    d.assetsBase = o.assetsBase || null;
    d.numHands = o.numHands || 2;
    d._pending = new Map();
    d._seq = 0;
    d.worker = new Worker(new URL('./hand-worker.js', import.meta.url), { type: 'module' });
    const ready = new Promise((resolve, reject) => {
      d._onReady = resolve;
      d._onFatal = reject;
    });
    d.worker.onmessage = e => d._message(e.data);
    d.worker.onerror = e => { e.preventDefault?.(); d._onFatal(new Error(e.message || 'worker failed')); };
    d.worker.postMessage({
      type: 'init',
      libs: libCandidates(d.assetsBase),
      models: modelCandidates(d.assetsBase),
      poseModels: poseModelCandidates(d.assetsBase),
      delegate: o.delegate || 'GPU',
      numHands: d.numHands,
    });
    const timeout = new Promise((_, reject) => setTimeout(() => reject(new Error('hand worker init timeout')), 60000));
    try {
      await Promise.race([ready, timeout]);
    } catch (err) {
      d.close();
      throw err;
    }
    return d;
  }

  _message(m) {
    if (m.type === 'result') {
      const p = this._pending.get(m.id);
      if (!p) return;
      this._pending.delete(m.id);
      p.resolve({ hands: unpackHands(m.data, m.count), inferMs: m.inferMs, gain: m.gain, lum: m.lum, hybrid: !!m.hybrid });
    } else if (m.type === 'ready' || m.type === 'model') {
      this.model = m.model;
      this.delegate = m.delegate;
      this.poseReady = !!m.poseReady;
      this.modelSource = m.source;
      if (m.type === 'ready') this._onReady();
    } else if (m.type === 'error') {
      if (m.fatal) { this._onFatal(new Error(m.message)); return; }
      const p = this._pending.get(m.id);
      if (p) { this._pending.delete(m.id); p.reject(new Error(m.message)); }
    }
  }

  detect(bitmap, ts, handMode = 0) {
    const id = ++this._seq;
    return new Promise((resolve, reject) => {
      this._pending.set(id, { resolve, reject });
      this.worker.postMessage({ type: 'frame', id, bitmap, ts, handMode }, [bitmap]);
    });
  }

  close() {
    for (const p of this._pending.values()) p.reject(new Error('detector closed'));
    this._pending.clear();
    if (this.worker) {
      try { this.worker.postMessage({ type: 'close' }); } catch {}
      this.worker.terminate();
      this.worker = null;
    }
  }
}

export class HandDetector {
  static async create(o = {}) {
    const d = new HandDetector();
    d.async = false;
    d.mode = 'main';
    d.assetsBase = o.assetsBase || null;
    d.numHands = o.numHands || 2;
    d.cues = new FrameCues((w, h) => {
      const c = document.createElement('canvas');
      c.width = w; c.height = h;
      return c;
    });

    let lib = null, lastErr = null;
    for (const c of libCandidates(d.assetsBase)) {
      try {
        const mp = await import(/* @vite-ignore */ c.lib);
        const fileset = await mp.FilesetResolver.forVisionTasks(c.wasm);
        lib = { mp, fileset };
        break;
      } catch (err) { lastErr = err; }
    }
    if (!lib) throw lastErr;

    const dels = o.delegate === 'CPU' ? ['CPU'] : ['GPU', 'CPU'];
    for (const m of modelCandidates(d.assetsBase)) {
      for (const del of dels) {
        try {
          d.landmarker = await lib.mp.HandLandmarker.createFromOptions(lib.fileset, {
            baseOptions: { modelAssetPath: m.url, delegate: del },
            runningMode: 'VIDEO',
            numHands: d.numHands,
            minHandDetectionConfidence: 0.22,
            minHandPresenceConfidence: 0.22,
            minTrackingConfidence: 0.20,
          });
          d.model = m.model;
          d.delegate = del;
          d.poseReady = false;
          d.modelSource = m.source;
          return d;
        } catch (err) { lastErr = err; }
      }
    }
    throw lastErr;
  }

  detect(video, ts) {
    const result = this.landmarker.detectForVideo(video, ts);
    const lms = result.landmarks || [];
    const worlds = result.worldLandmarks || [];
    const hnds = result.handednesses || result.handedness || [];
    const hands = [];
    for (let i = 0; i < lms.length && i < 2; i++) {
      const meta = handednessSide(hnds[i]);
      hands.push({ side: meta.side, score: meta.score, poseFallback: 0, lm: lms[i], world: worlds[i] || lms[i] });
    }
    return { hands, gain: 1, lum: 0.5 };
  }

  close() {
    if (this.landmarker) this.landmarker.close();
    this.landmarker = null;
  }
}

export async function createHandDetector(o = {}) {
  const useWorker = o.worker === true || (o.worker !== false && workerSupported());
  if (useWorker) {
    try { return await WorkerHandDetector.create(o); }
    catch (err) {
      if (o.worker === true) throw err;
      console.warn('[handvision] worker failed, falling back to main thread:', err && err.message || err);
    }
  }
  return await HandDetector.create(o);
}
