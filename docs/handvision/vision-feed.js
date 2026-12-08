// VisionFeed: 640x480 capture + adaptive ROI Focus Crop around tracked hand so MediaPipe gets crisp full-res fingers.

import { openCamera, listCameras, watchCameras, stopStream, cameraSupport, CameraError, CAMERA_ERROR } from './camera.js';
import { createHandDetector } from './hand.js';

export { CAMERA_ERROR };

export const FEED_STATUS = Object.freeze({
  IDLE: 'idle',
  LOADING: 'loading',
  RUNNING: 'running',
  MODEL_FAILED: 'model-failed',
  ...CAMERA_ERROR,
});

const STORE_KEY = 'ninjavision.camera';
const store = {
  get() { try { return localStorage.getItem(STORE_KEY); } catch { return null; } },
  set(v) { try { localStorage.setItem(STORE_KEY, v); } catch {} },
};

function createHiddenVideo() {
  const v = document.createElement('video');
  v.muted = true;
  v.playsInline = true;
  v.style.display = 'none';
  return v;
}

function ema(cur, sample, a) { return cur ? cur + (sample - cur) * a : sample; }

function clampRect(r) {
  const w = Math.max(0.25, Math.min(1, r.w));
  const h = Math.max(0.25, Math.min(1, r.h));
  const x = Math.max(0, Math.min(1 - w, r.x));
  const y = Math.max(0, Math.min(1 - h, r.y));
  return { x, y, w, h };
}

function computeHandRoi(lm) {
  if (!lm || lm.length < 21) return null;
  let x0 = 1, y0 = 1, x1 = 0, y1 = 0;
  for (let i = 0; i < 21; i++) {
    const p = lm[i];
    if (p.x < x0) x0 = p.x; if (p.x > x1) x1 = p.x;
    if (p.y < y0) y0 = p.y; if (p.y > y1) y1 = p.y;
  }
  const cx = (x0 + x1) * 0.5, cy = (y0 + y1) * 0.5;
  const span = Math.max(x1 - x0, y1 - y0);
  // Generous box (~2.4x hand span, at least 46% height) so fast flicks stay inside crop cleanly
  const h = Math.max(0.46, Math.min(1, span * 2.5));
  const w = Math.max(0.38, Math.min(1, h * 0.85));
  if (w >= 0.92 && h >= 0.92) return null;
  return clampRect({ x: cx - w * 0.5, y: cy - h * 0.5, w, h });
}

export class VisionFeed {
  constructor(o = {}) {
    this.opts = {
      delegate: 'GPU',
      numHands: 2,
      worker: 'auto',
      maxFps: 60,
      focus: false,
      exposure: false,
      width: 640,
      height: 480,
      fps: 30,
      assetsBase: new URL('../vendor/', import.meta.url).href,
      ...o,
    };
    this.handMode = o.handMode | 0;
    this.video = o.video || createHiddenVideo();
    this.detector = null;
    this.stream = null;
    this.source = 'none';
    this.cameras = [];
    this.cameraId = null;
    this.cameraLabel = '';
    this.hands = [];
    this.roi = null;
    this._focusSeen = 0;
    this.aspect = 4 / 3;
    this.frameSeq = 0;
    this.frameT = 0;
    this.paused = false;
    this.status = FEED_STATUS.IDLE;
    this._running = false;
    this._loopToken = 0;
    this._lastFrameT = 0;
    this._lastCamT = 0;
    this._lastSent = 0;
    this._busy = false;
    this._dirty = false;
    this._detectorPromise = null;
    this._recovering = false;
    this.stats = { fps: 0, camFps: 0, inferMs: 0, latencyMs: 0, gain: 1, lum: 0.5, resolution: '', model: '', delegate: '' };
    this._unwatch = watchCameras(() => this.refreshCameras());
    this._onVisibility = () => {
      if (document.visibilityState === 'visible' && this._running && this.source === 'camera') {
        this.video.play().catch(() => {});
      }
    };
    document.addEventListener('visibilitychange', this._onVisibility);
  }

  _setStatus(s) { this.status = s; }

  async refreshCameras() {
    this.cameras = await listCameras();
    return this.cameras;
  }

  async useCamera(deviceId) {
    if (deviceId) store.set(deviceId);
    if (!this._running && this.source !== 'camera') return;
    this._setStatus(FEED_STATUS.LOADING);
    try {
      await this._openCamera(deviceId || null);
      this._run();
    } catch (err) {
      this._fail(err);
    }
  }

  async start() {
    const unsupported = cameraSupport();
    if (unsupported) {
      this._fail(new CameraError(unsupported));
      return false;
    }
    this._setStatus(FEED_STATUS.LOADING);
    const saved = store.get();
    try {
      await Promise.all([this._ensureDetector(), this._openCamera(saved)]);
    } catch (err) {
      if (saved && err instanceof CameraError && err.code === CAMERA_ERROR.NOT_FOUND) {
        try {
          await Promise.all([this._ensureDetector(), this._openCamera(null)]);
        } catch (err2) {
          this._fail(err2);
          return false;
        }
      } else {
        this._fail(err);
        return false;
      }
    }
    this._run();
    return true;
  }

  async _recoverCamera() {
    if (this._recovering) return;
    this._recovering = true;
    this._setStatus(FEED_STATUS.LOADING);
    const id = this.cameraId;
    try {
      for (let attempt = 0; attempt < 5 && this.source === 'camera'; attempt++) {
        await new Promise(r => setTimeout(r, 600 + attempt * 400));
        await this.refreshCameras();
        const same = id && this.cameras.some(c => c.id === id);
        try {
          await this._openCamera(same ? id : null);
          this._run();
          return;
        } catch {}
      }
      this._fail(new CameraError(CAMERA_ERROR.NOT_FOUND));
    } finally {
      this._recovering = false;
    }
  }

  async _openCamera(deviceId) {
    stopStream(this.stream);
    this.video.removeAttribute('src');
    const cam = await openCamera(this.video, {
      deviceId, width: this.opts.width, height: this.opts.height, fps: this.opts.fps,
    });
    this.stream = cam.stream;
    this.source = 'camera';
    this.roi = null;
    this.cameraId = cam.settings.deviceId || deviceId || null;
    this.cameraLabel = cam.label;
    if (this.cameraId) store.set(this.cameraId);
    const st = cam.settings || {};
    this.stats.resolution = `${this.video.videoWidth}x${this.video.videoHeight}@${Math.round(st.frameRate || 0)}`;
    await this.refreshCameras();
    cam.track?.addEventListener('ended', () => {
      if (this.source === 'camera' && this.stream === cam.stream) this._recoverCamera();
    });
  }

  setPaused(paused) { this.paused = !!paused; }
  setHandMode(mode) { this.handMode = mode | 0; }

  async _ensureDetector() {
    if (this.detector) return this.detector;
    if (!this._detectorPromise) {
      this._detectorPromise = createHandDetector({
        delegate: this.opts.delegate,
        worker: this.opts.worker,
        numHands: this.opts.numHands,
        assetsBase: this.opts.assetsBase,
      }).then(d => {
        this.detector = d;
        this.stats.model = d.poseReady ? 'hybrid' : (d.model || 'hand');
        this.stats.delegate = d.delegate || 'GPU';
        return d;
      }).catch(err => {
        this._detectorPromise = null;
        const e = err instanceof Error ? err : new Error(String(err));
        e.modelFailed = true;
        throw e;
      });
    }
    return this._detectorPromise;
  }

  _fail(err) {
    const code = err instanceof CameraError ? err.code : err && err.modelFailed ? FEED_STATUS.MODEL_FAILED : FEED_STATUS.FAILED;
    console.warn('[handvision]', code, err && err.message || err);
    this._running = false;
    this._setStatus(code);
  }

  _run() {
    const token = ++this._loopToken;
    this._running = true;
    this._lastFrameT = 0;
    this._busy = false;
    this._dirty = false;
    this._setStatus(FEED_STATUS.RUNNING);
    const v = this.video;
    if ('requestVideoFrameCallback' in HTMLVideoElement.prototype) {
      const tick = (now, meta) => {
        if (token !== this._loopToken) return;
        this._frame(now, meta.captureTime || meta.presentationTime || now);
        v.requestVideoFrameCallback(tick);
      };
      v.requestVideoFrameCallback(tick);
    } else {
      let lastTime = -1;
      const tick = now => {
        if (token !== this._loopToken) return;
        if (v.currentTime !== lastTime) {
          lastTime = v.currentTime;
          this._frame(now, now);
        }
        requestAnimationFrame(tick);
      };
      requestAnimationFrame(tick);
    }
  }

  _frame(now, captureT) {
    const v = this.video;
    if (this._lastCamT) {
      const cdt = now - this._lastCamT;
      if (cdt > 1 && cdt < 1000) this.stats.camFps = ema(this.stats.camFps, 1000 / cdt, 0.15);
    }
    this._lastCamT = now;
    if (this.paused || !this.detector || !v.videoWidth || v.readyState < 2) return;
    const t = performance.now();
    if (this.opts.maxFps < 60 && t - this._lastSent < 1000 / this.opts.maxFps - 3) return;
    if (this.detector.async) {
      if (this._busy) this._dirty = true;
      else this._sendFrame(captureT);
      return;
    }
    this._lastSent = t;
    let r;
    try {
      r = this.detector.detect(v, t, this.opts.exposure);
    } catch (err) {
      console.warn('[handvision] detect failed', err);
      return;
    }
    this.stats.inferMs = ema(this.stats.inferMs, performance.now() - t, 0.12);
    this.stats.gain = r.gain;
    this.stats.lum = r.lum;
    this._deliver(r.hands, v.videoWidth / v.videoHeight, t, captureT);
  }

  async _sendFrame(captureT) {
    const token = this._loopToken;
    const v = this.video;
    this._busy = true;
    try {
      const t0 = performance.now();
      this._lastSent = t0;
      const w = v.videoWidth, h = v.videoHeight;
      // Pass crisp full 640x480 bitmap directly to GPU worker (no 224px downscale loss!)
      const bitmap = await createImageBitmap(v, 0, 0, w, h);
      if (token !== this._loopToken || !this.detector) { bitmap.close(); return; }
      const r = await this.detector.detect(bitmap, t0, this.handMode);
      if (token !== this._loopToken) return;
      this.stats.inferMs = ema(this.stats.inferMs, r.inferMs, 0.12);
      this.stats.gain = r.gain;
      this.stats.lum = r.lum;
      this._deliver(r.hands, w / h, t0, captureT);
    } catch (err) {
      if (token === this._loopToken) console.warn('[handvision] frame skipped:', err && err.message || err);
    } finally {
      this._busy = false;
      if (this._dirty && token === this._loopToken && !this.paused) {
        this._dirty = false;
        this._sendFrame(performance.now());
      }
    }
  }

  _updateFocus(hands, t) {
    if (!this.opts.focus) { this.roi = null; return; }
    if (hands && hands.length > 0 && hands[0].lm) {
      this._focusSeen = t;
      const cand = computeHandRoi(hands[0].lm);
      if (!cand) { this.roi = null; return; }
      const cur = this.roi;
      // Keep stable ROI until hand drifts close to crop boundary
      if (cur) {
        let minX = 1, maxX = 0, minY = 1, maxY = 0;
        const lm = hands[0].lm;
        for (let i = 0; i < 21; i++) {
          if (lm[i].x < minX) minX = lm[i].x; if (lm[i].x > maxX) maxX = lm[i].x;
          if (lm[i].y < minY) minY = lm[i].y; if (lm[i].y > maxY) maxY = lm[i].y;
        }
        const inside = minX > cur.x + cur.w * 0.12 && maxX < cur.x + cur.w * 0.88 &&
                       minY > cur.y + cur.h * 0.12 && maxY < cur.y + cur.h * 0.88;
        if (inside) return;
      }
      this.roi = cand;
    } else if (this.roi) {
      // Drop back to full frame quickly if hand vanishes so re-acquisition is immediate
      if (t - this._focusSeen > 180) this.roi = null;
    }
  }

  _deliver(hands, aspect, t, captureT) {
    if (this._lastFrameT) {
      const dt = t - this._lastFrameT;
      if (dt > 0) this.stats.fps = ema(this.stats.fps, 1000 / dt, 0.12);
    }
    this._lastFrameT = t;
    this.stats.latencyMs = ema(this.stats.latencyMs, Math.max(0, performance.now() - captureT), 0.12);
    this.hands = hands || [];
    this.aspect = aspect || (4 / 3);
    this.frameT = t;
    this.frameSeq = (this.frameSeq + 1) % 16777216;
    this._updateFocus(this.hands, t);
  }

  stop() {
    this._loopToken++;
    this._running = false;
    stopStream(this.stream);
    this.stream = null;
    this.source = 'none';
    this._setStatus(FEED_STATUS.IDLE);
  }
}
