// Bridge between MediaPipe HandLandmarker (VisionFeed) and Ninja_WebGL C# (HandVisionInput.cs).
// Features zero-reflow cursor reticle, 1-click gesture mode switcher, and 1-tap ergonomic center calibration.

import { VisionFeed } from './vision-feed.js';
import { drawHandsOverlay } from './overlay.js';
import { BUFFER_LENGTH, packHandFeed } from './feed-buffer.js';

const HAND_MODE_KEY = 'ninjavision.handMode';
const TRIGGER_MODE_KEY = 'ninjavision.triggerMode.v3';
const PREVIEW_VIS_KEY = 'ninjavision.previewVisible';
const CAL_KEY = 'ninjavision.calibration';

const TRIGGER_LABELS = ['👌 نیشگون', '⚡ حرکت دست (مشت=توقف)', '✊ مشت (دقیق)'];
const TRIGGER_HINTS = {
  0: { ready: 'آماده • نیشگون بگیرید 👌', active: 'نیشگون • برش فعال 👌' },
  1: { ready: 'تکان دست = برش • مشت = توقف ✋', active: 'تیغه حرکتی فعال ⚡' },
  2: { ready: 'آماده • مشت کنید ✊', active: 'مشت • برش فعال ✊' },
};

const ERROR_TEXT = {
  loading: 'در حال آماده‌سازی دوربین و مدل دست…',
  'permission-denied': 'دسترسی دوربین رد شد؛ بازی با ماوس فعال است',
  'no-camera': 'دوربینی پیدا نشد؛ بازی با ماوس فعال است',
  'camera-busy': 'دوربین در اختیار برنامه دیگری است',
  insecure: 'دوربین فقط روی HTTPS یا localhost کار می‌کند',
  unsupported: 'این مرورگر از دوربین پشتیبانی نمی‌کند',
  error: 'خطا در راه‌اندازی دوربین',
  'model-failed': 'مدل تشخیص دست بارگذاری نشد',
};
const TERMINAL_ERRORS = new Set(['permission-denied', 'no-camera', 'camera-busy', 'insecure', 'unsupported', 'error', 'model-failed']);

const buf = new Float32Array(BUFFER_LENGTH);
let feed = null;
let view = null;
let handMode = loadInt(HAND_MODE_KEY, 0, 2, 0);
let triggerMode = loadInt(TRIGGER_MODE_KEY, 0, 2, 2);
let previewHidden = loadPreviewHidden();
let cal = loadCalibration();

let cachedCanvas = null;
let cachedRect = null;
let resizeObserver = null;

const ui = {
  activeIndex: -1,
  hasHand: false,
  hasWrongHand: false,
  isActive: false,
  meterScore: 0,
  normX: 0.5,
  normY: 0.5,
  showReticle: false,
  triggerMode,
  calX: cal.x,
  calY: cal.y,
};

function loadInt(key, min, max, def) {
  try {
    const v = parseInt(localStorage.getItem(key) || '', 10);
    return Number.isInteger(v) && v >= min && v <= max ? v : def;
  } catch { return def; }
}

function saveInt(key, v) {
  try { localStorage.setItem(key, String(v)); } catch {}
}

function loadCalibration() {
  try {
    const raw = localStorage.getItem(CAL_KEY);
    if (!raw) return { x: 0.58, y: 0.44, valid: false };
    const p = JSON.parse(raw);
    if (Number.isFinite(p.x) && Number.isFinite(p.y)) {
      return { x: Math.max(0.2, Math.min(0.8, p.x)), y: Math.max(0.2, Math.min(0.8, p.y)), valid: true };
    }
  } catch {}
  return { x: 0.58, y: 0.44, valid: false };
}

function saveCalibration(x, y) {
  cal = { x: Math.max(0.2, Math.min(0.8, x)), y: Math.max(0.2, Math.min(0.8, y)), valid: true };
  ui.calX = cal.x;
  ui.calY = cal.y;
  try { localStorage.setItem(CAL_KEY, JSON.stringify(cal)); } catch {}
}

function loadPreviewHidden() {
  try { return localStorage.getItem(PREVIEW_VIS_KEY) === '1'; } catch { return false; }
}

function savePreviewHidden(h) {
  previewHidden = !!h;
  try { localStorage.setItem(PREVIEW_VIS_KEY, h ? '1' : '0'); } catch {}
}

function refreshCanvasRect() {
  if (!cachedCanvas || !cachedCanvas.isConnected) {
    cachedCanvas = document.querySelector('#unity-canvas');
    if (cachedCanvas && typeof ResizeObserver !== 'undefined' && !resizeObserver) {
      resizeObserver = new ResizeObserver(() => {
        if (cachedCanvas) cachedRect = cachedCanvas.getBoundingClientRect();
      });
      resizeObserver.observe(cachedCanvas);
    }
  }
  if (cachedCanvas) cachedRect = cachedCanvas.getBoundingClientRect();
}

window.addEventListener('resize', refreshCanvasRect, { passive: true });
window.addEventListener('scroll', refreshCanvasRect, { passive: true });

function createView() {
  const style = document.createElement('style');
  style.textContent = `
  #dv-root{position:fixed;inset:0;z-index:20;pointer-events:none;font-family:Vazirmatn,Tahoma,system-ui,sans-serif;direction:rtl}
  #dv-root *{box-sizing:border-box}
  #dv-cam{position:absolute;right:14px;bottom:52px;width:min(13.5vw,180px);aspect-ratio:var(--dv-ar,1.333);
    overflow:hidden;background:rgba(6,10,20,.9);border-radius:12px;border:2px solid rgba(255,255,255,.45);
    box-shadow:0 8px 24px rgba(0,0,0,.45);opacity:.92;pointer-events:none;transition:border-color .12s,box-shadow .12s,opacity .2s}
  #dv-cam video,#dv-cam canvas{position:absolute;inset:0;width:100%;height:100%;object-fit:cover;transform:scaleX(-1);pointer-events:none}
  #dv-root.cam-hidden #dv-cam{opacity:0}
  #dv-root.ready #dv-cam{border-color:#fbbf24}
  #dv-root.active #dv-cam{border-color:#34d399;box-shadow:0 0 22px rgba(52,211,153,.55)}
  #dv-box{position:absolute;right:14px;bottom:14px;display:flex;align-items:center;gap:6px;padding:5px 10px;border-radius:999px;
    background:rgba(10,16,32,.9);color:#fff;font-size:12px;font-weight:700;white-space:nowrap;box-shadow:0 4px 14px rgba(0,0,0,.42);pointer-events:none}
  #dv-dot{width:9px;height:9px;border-radius:50%;background:#64748b;flex:none}
  #dv-box.warn #dv-dot{background:#f2c14e}
  #dv-box.err #dv-dot{background:#ef4444}
  #dv-box.active #dv-dot{background:#34d399;box-shadow:0 0 8px #34d399}
  #dv-fps{color:rgba(255,255,255,.6);font-size:11px;font-variant-numeric:tabular-nums;direction:ltr}
  .dv-btn{pointer-events:auto;cursor:pointer;border:1px solid rgba(255,255,255,.22);padding:3px 8px;border-radius:999px;
    background:rgba(255,255,255,.12);color:#fff;font:inherit;font-size:11px;font-weight:700;transition:background .12s,border-color .12s}
  .dv-btn:hover{background:rgba(255,255,255,.24);border-color:rgba(255,255,255,.48)}
  #dv-box.active #dv-mode{background:#34d399;color:#052e1e;border-color:#34d399}
  #dv-meter{width:32px;height:6px;border-radius:999px;background:rgba(255,255,255,.16);overflow:hidden;direction:ltr}
  #dv-meter > i{display:block;height:100%;width:0%;background:#fbbf24;transition:width .04s linear,background .08s}
  #dv-box.active #dv-meter > i{background:#34d399}
  #dv-reticle{position:fixed;left:0;top:0;width:44px;height:44px;margin-left:-22px;margin-top:-22px;border-radius:50%;
    border:3px solid rgba(251,191,36,.95);box-shadow:0 0 14px rgba(251,191,36,.5),inset 0 0 8px rgba(251,191,36,.25);
    display:none;pointer-events:none;will-change:transform}
  #dv-reticle::after{content:'';position:absolute;left:50%;top:50%;width:8px;height:8px;margin:-4px 0 0 -4px;border-radius:50%;background:#fbbf24}
  #dv-reticle.active{width:32px;height:32px;margin-left:-16px;margin-top:-16px;border-color:#34d399;
    box-shadow:0 0 22px rgba(52,211,153,.95),inset 0 0 10px rgba(52,211,153,.5)}
  #dv-reticle.active::after{background:#34d399}
  #dv-toast{position:absolute;left:50%;top:16px;transform:translateX(-50%);padding:8px 18px;border-radius:999px;
    background:rgba(10,18,36,.92);color:#fff;font-size:14px;font-weight:700;display:none;pointer-events:none}`;
  document.head.appendChild(style);

  const root = document.createElement('div');
  root.id = 'dv-root';
  if (previewHidden) root.classList.add('cam-hidden');
  root.innerHTML =
    '<div id="dv-cam"><video muted playsinline></video><canvas></canvas></div>' +
    '<div id="dv-box"><span id="dv-dot"></span><span id="dv-status">در حال آماده‌سازی دوربین…</span>' +
    '<span id="dv-meter"><i></i></span><span id="dv-fps"></span>' +
    `<button id="dv-cal" class="dv-btn" type="button" title="دست را وسط بگیرید و کلیک کنید یا کلید F2 بزنید">🎯 مرکز</button>` +
    `<button id="dv-mode" class="dv-btn" type="button" title="کلیک یا Ctrl+Shift+G برای تغییر حالت">${TRIGGER_LABELS[triggerMode]}</button></div>` +
    '<div id="dv-reticle"></div>' +
    '<div id="dv-toast"></div>';
  document.body.appendChild(root);

  const v = {
    root,
    video: root.querySelector('video'),
    canvas: root.querySelector('canvas'),
    ctx: root.querySelector('canvas').getContext('2d'),
    box: root.querySelector('#dv-box'),
    status: root.querySelector('#dv-status'),
    meter: root.querySelector('#dv-meter > i'),
    fps: root.querySelector('#dv-fps'),
    calBtn: root.querySelector('#dv-cal'),
    modeBtn: root.querySelector('#dv-mode'),
    reticle: root.querySelector('#dv-reticle'),
    toast: root.querySelector('#dv-toast'),
    toastTimer: 0,
    lastDrawAt: 0,
    lastKey: '',
    lastStatusText: '',
  };

  v.modeBtn.addEventListener('click', e => {
    e.stopPropagation();
    cycleTriggerMode();
  });
  v.calBtn.addEventListener('click', e => {
    e.stopPropagation();
    calibrateCenter();
  });

  refreshCanvasRect();
  requestAnimationFrame(t => draw(v, t));
  return v;
}

function toast(msg) {
  if (!view) return;
  view.toast.textContent = msg;
  view.toast.style.display = 'block';
  clearTimeout(view.toastTimer);
  view.toastTimer = setTimeout(() => { view.toast.style.display = 'none'; }, 3000);
}

function calibrateCenter() {
  if (!feed || !feed.hands || !feed.hands.length || ui.activeIndex < 0) {
    toast('ابتدا دست راست را مقابل دوربین نگه دارید');
    return;
  }
  const h = feed.hands[ui.activeIndex] || feed.hands[0];
  const lm = h && h.lm;
  if (!lm || lm.length < 21) return;
  const px = 0.45 * lm[5].x + 0.35 * lm[9].x + 0.20 * lm[0].x;
  const py = 0.45 * lm[5].y + 0.35 * lm[9].y + 0.20 * lm[0].y;
  saveCalibration(1 - px, 1 - py);
  if (view) view.lastKey = '';
  toast('مرکز دست راست تنظیم شد 🎯');
}

function paintStatus(v) {
  const err = feed ? ERROR_TEXT[feed.status] : '';
  const hasFatal = feed && TERMINAL_ERRORS.has(feed.status);
  v.root.classList.toggle('cam-hidden', previewHidden || !!hasFatal);
  v.root.classList.toggle('ready', ui.hasHand && !ui.isActive);
  v.root.classList.toggle('active', ui.hasHand && ui.isActive);

  v.box.classList.remove('warn', 'err', 'active');
  let text;
  if (err) {
    v.box.classList.add('err');
    text = err;
  } else if (ui.hasHand) {
    const hints = TRIGGER_HINTS[triggerMode] || TRIGGER_HINTS[0];
    if (ui.isActive) {
      v.box.classList.add('active');
      text = hints.active;
    } else {
      v.box.classList.add('warn');
      text = hints.ready;
    }
  } else if (ui.hasWrongHand) {
    v.box.classList.add('warn');
    text = handMode === 0 ? 'فقط دست راست فعال است (Ctrl+Shift+H)' : 'دست هدف دیده نشد';
  } else if (feed && feed.status === 'running') {
    text = handMode === 1 ? 'دست چپ را نشان دهید' : 'دست راست را نشان دهید';
  } else {
    text = 'در حال آماده‌سازی دوربین…';
  }

  if (text !== v.lastStatusText) {
    v.status.textContent = text;
    v.lastStatusText = text;
  }
  v.meter.style.width = Math.round(Math.max(0, Math.min(1, ui.meterScore)) * 100) + '%';
  const fpsVal = feed && feed.stats.camFps > 0.5
    ? `${Math.round(feed.stats.fps)}/${Math.round(feed.stats.camFps)}fps ${Math.round(feed.stats.inferMs)}ms ${feed.stats.model === 'hybrid' ? 'HP-' : ''}${feed.stats.delegate || ''}`
    : '';
  if (v.fps.textContent !== fpsVal) v.fps.textContent = fpsVal;
}

function updateReticle(v) {
  if (!ui.showReticle || !ui.hasHand) {
    if (v.reticle.style.display !== 'none') v.reticle.style.display = 'none';
    return;
  }
  if (!cachedRect || !cachedRect.width) refreshCanvasRect();
  if (!cachedRect || !cachedRect.width || !cachedRect.height) return;

  const px = cachedRect.left + ui.normX * cachedRect.width;
  const py = cachedRect.top + (1 - ui.normY) * cachedRect.height;
  v.reticle.style.display = 'block';
  v.reticle.classList.toggle('active', !!ui.isActive);
  v.reticle.style.transform = `translate3d(${px.toFixed(1)}px, ${py.toFixed(1)}px, 0)`;
}

function draw(v, now) {
  requestAnimationFrame(t => draw(v, t));
  updateReticle(v);
  if (!feed) return;

  const vid = feed.video;
  if (vid.videoWidth && vid.videoHeight) {
    const scale = Math.min(1, 240 / vid.videoWidth);
    const cw = Math.max(2, Math.round(vid.videoWidth * scale));
    const ch = Math.max(2, Math.round(vid.videoHeight * scale));
    if (v.canvas.width !== cw || v.canvas.height !== ch) {
      v.canvas.width = cw;
      v.canvas.height = ch;
      v.root.style.setProperty('--dv-ar', String(vid.videoWidth / vid.videoHeight));
      v.lastKey = '';
    }
  }

  const key = `${feed.frameSeq}:${ui.activeIndex}:${ui.isActive ? 1 : 0}:${triggerMode}:${cal.x.toFixed(2)}`;
  if (key !== v.lastKey) {
    v.lastKey = key;
    drawHandsOverlay(v.ctx, feed.hands, ui);
    paintStatus(v);
  } else if (now - v.lastDrawAt > 250) {
    v.lastDrawAt = now;
    paintStatus(v);
  }
}

async function nextCamera() {
  if (!feed) return;
  const cams = await feed.refreshCameras();
  if (!cams.length) { toast('دوربینی پیدا نشد'); return; }
  const i = cams.findIndex(c => c.id === feed.cameraId);
  const next = cams[(i + 1) % cams.length];
  toast(`دوربین ${((i + 1) % cams.length) + 1} از ${cams.length}: ${next.label}`);
  await feed.useCamera(next.id);
}

function cycleHandMode() {
  handMode = (handMode + 1) % 3;
  saveInt(HAND_MODE_KEY, handMode);
  if (feed) feed.setHandMode(handMode);
  const names = ['فقط دست راست (پیش‌فرض)', 'فقط دست چپ / برعکس', 'هر دو دست'];
  toast('کنترل دست: ' + names[handMode]);
}

function cycleTriggerMode() {
  triggerMode = (triggerMode + 1) % 3;
  ui.triggerMode = triggerMode;
  saveInt(TRIGGER_MODE_KEY, triggerMode);
  if (view) view.modeBtn.textContent = TRIGGER_LABELS[triggerMode];
  toast('حالت برش: ' + TRIGGER_LABELS[triggerMode]);
}

function togglePreview() {
  if (!view) return;
  const next = !previewHidden;
  savePreviewHidden(next);
  view.root.classList.toggle('cam-hidden', next);
  toast(next ? 'نمایش تصویر دوربین مخفی شد (Ctrl+Shift+V)' : 'نمایش دوربین فعال شد');
}

window.addEventListener('keydown', e => {
  if (e.code === 'F2' || (e.ctrlKey && e.shiftKey && e.code === 'Space')) { e.preventDefault(); calibrateCenter(); }
  else if (e.ctrlKey && e.shiftKey && e.code === 'KeyC') { e.preventDefault(); nextCamera(); }
  else if (e.ctrlKey && e.shiftKey && e.code === 'KeyH') { e.preventDefault(); cycleHandMode(); }
  else if (e.ctrlKey && e.shiftKey && e.code === 'KeyG') { e.preventDefault(); cycleTriggerMode(); }
  else if (e.ctrlKey && e.shiftKey && e.code === 'KeyV') { e.preventDefault(); togglePreview(); }
}, true);

const api = {
  async start(json) {
    let cfg = {};
    try { cfg = json ? JSON.parse(json) : {}; } catch {}
    if (feed) { feed.start(); return; }
    view = createView(cfg);
    const qDel = new URLSearchParams(location.search).get('delegate');
    feed = new VisionFeed({
      delegate: qDel === 'CPU' || qDel === 'GPU' ? qDel : 'GPU',
      numHands: 1,
      handMode,
      maxFps: 60,
      focus: false,
      exposure: false,
      width: 640,
      height: 480,
      fps: 30,
      video: view.video,
    });
    window.HandVisionFeed = feed;
    await feed.start();
  },

  read() {
    if (!feed) {
      return packHandFeed(buf, {
        status: 'idle', seq: 0, t: 0, aspect: 4 / 3, hands: [], handMode, triggerMode,
        calX: cal.x, calY: cal.y, calValid: cal.valid,
      });
    }
    const st = feed.stats;
    return packHandFeed(buf, {
      status: feed.status,
      seq: feed.frameSeq,
      t: feed.frameT,
      aspect: feed.aspect,
      hands: feed.hands,
      fps: st.fps,
      inferMs: st.inferMs,
      latencyMs: st.latencyMs,
      paused: feed.paused,
      gain: st.gain,
      lum: st.lum,
      handMode,
      triggerMode,
      calX: cal.x,
      calY: cal.y,
      calValid: cal.valid,
    });
  },

  setUi(activeIndex, hasHand, hasWrongHand, isActive, meterScore, normX, normY, showReticle) {
    ui.activeIndex = activeIndex | 0;
    ui.hasHand = !!hasHand;
    ui.hasWrongHand = !!hasWrongHand;
    ui.isActive = !!isActive;
    ui.meterScore = Number.isFinite(meterScore) ? meterScore : 0;
    ui.normX = Number.isFinite(normX) ? normX : 0.5;
    ui.normY = Number.isFinite(normY) ? normY : 0.5;
    ui.showReticle = !!showReticle;
    ui.triggerMode = triggerMode;
    if (view) updateReticle(view);
  },

  setPaused(p) { if (feed) feed.setPaused(p); },
  stop() { if (feed) feed.stop(); },
  retry() { if (feed) feed.start(); },
};

window.HandVisionUnity = api;
if (window.__handVisionPending !== undefined) {
  api.start(window.__handVisionPending);
  delete window.__handVisionPending;
}
