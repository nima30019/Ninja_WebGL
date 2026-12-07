// Camera discovery and opening. Works on desktop browsers, Android and iOS.
// Adapted cleanly from DroneVision for Ninja_WebGL HandVision.

export const CAMERA_ERROR = Object.freeze({
  INSECURE: 'insecure',
  UNSUPPORTED: 'unsupported',
  PERMISSION: 'permission-denied',
  NOT_FOUND: 'no-camera',
  BUSY: 'camera-busy',
  FAILED: 'error',
});

export class CameraError extends Error {
  constructor(code, cause) {
    super(code);
    this.code = code;
    this.cause = cause;
  }
}

function guessFacing(label) {
  const l = (label || '').toLowerCase();
  if (/front|user|facetime|selfie|جلو/.test(l)) return 'user';
  if (/back|rear|environment|عقب/.test(l)) return 'environment';
  return 'unknown';
}

export function cameraSupport() {
  if (typeof window !== 'undefined' && window.isSecureContext === false) return CAMERA_ERROR.INSECURE;
  if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return CAMERA_ERROR.UNSUPPORTED;
  return null;
}

export async function listCameras() {
  if (!navigator.mediaDevices || !navigator.mediaDevices.enumerateDevices) return [];
  const devices = await navigator.mediaDevices.enumerateDevices();
  return devices
    .filter(d => d.kind === 'videoinput')
    .map((d, i) => ({ id: d.deviceId, label: d.label || `دوربین ${i + 1}`, facing: guessFacing(d.label) }));
}

export function watchCameras(callback) {
  const md = navigator.mediaDevices;
  if (!md || !md.addEventListener) return () => {};
  const handler = () => callback();
  md.addEventListener('devicechange', handler);
  return () => md.removeEventListener('devicechange', handler);
}

export async function openCamera(video, { deviceId = null, facingMode = 'user', width = 640, height = 480, fps = 30 } = {}) {
  const unsupported = cameraSupport();
  if (unsupported) throw new CameraError(unsupported);

  const highFps = { width: { ideal: width }, height: { ideal: height }, frameRate: { min: 20, ideal: fps, max: Math.max(fps, 30) } };
  const base = { width: { ideal: width }, height: { ideal: height }, frameRate: { ideal: fps, max: Math.max(fps, 30) } };
  const target = deviceId ? { deviceId: { exact: deviceId } } : { facingMode };
  let stream;
  try {
    try {
      stream = await navigator.mediaDevices.getUserMedia({ video: { ...highFps, ...target }, audio: false });
    } catch (innerErr) {
      if (innerErr && innerErr.name === 'OverconstrainedError') {
        stream = await navigator.mediaDevices.getUserMedia({ video: { ...base, ...target }, audio: false });
      } else {
        throw innerErr;
      }
    }
  } catch (err) {
    const name = err && err.name;
    if (name === 'NotAllowedError' || name === 'SecurityError') throw new CameraError(CAMERA_ERROR.PERMISSION, err);
    if (name === 'NotFoundError' || name === 'OverconstrainedError') throw new CameraError(CAMERA_ERROR.NOT_FOUND, err);
    if (name === 'NotReadableError' || name === 'AbortError') throw new CameraError(CAMERA_ERROR.BUSY, err);
    throw new CameraError(CAMERA_ERROR.FAILED, err);
  }
  video.muted = true;
  video.playsInline = true;
  video.setAttribute('playsinline', '');
  video.srcObject = stream;
  await video.play().catch(() => {});
  if (!video.videoWidth) {
    await new Promise(resolve => video.addEventListener('loadedmetadata', resolve, { once: true }));
  }
  const track = stream.getVideoTracks()[0];
  const settings = track && track.getSettings ? track.getSettings() : {};
  return { stream, track, settings, label: track ? track.label : '' };
}

export function stopStream(stream) {
  if (stream) for (const t of stream.getTracks()) t.stop();
}
