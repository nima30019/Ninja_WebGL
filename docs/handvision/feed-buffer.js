// Shared float buffer polled every frame by Unity C# (HandVisionInput.cs -> HandVision.jslib).
// Keep SLOT indices identical to Assets/Scripts/Vision/HandFeedBuffer.cs.

export const HAND_LANDMARKS = 21;
export const HAND_META = 4;
export const HAND_IMG_FLOATS = HAND_LANDMARKS * 3;
export const HAND_WORLD_FLOATS = HAND_LANDMARKS * 3;
export const HAND_STRIDE = HAND_META + HAND_IMG_FLOATS + HAND_WORLD_FLOATS; // 130

export const SLOT = Object.freeze({
  VERSION: 0, STATUS: 1, SEQ: 2, T_HI: 3, T_LO: 4, ASPECT: 5, HANDS: 6,
  FPS: 7, INFER_MS: 8, LATENCY: 9, PAUSED: 10, GAIN: 11, LUM: 12, HAND_MODE: 13,
  TRIGGER_MODE: 14, CAL_X: 15, CAL_Y: 16, CAL_VALID: 17,
  HAND_DATA: 20, MAX_HANDS: 2, STRIDE: HAND_STRIDE,
});

export const BUFFER_LENGTH = SLOT.HAND_DATA + SLOT.MAX_HANDS * SLOT.STRIDE; // 20 + 260 = 280
export const BUFFER_VERSION = 3;

export const STATUS_CODE = Object.freeze({
  idle: 0, loading: 1, running: 2,
  'permission-denied': 5, 'no-camera': 6, 'camera-busy': 7, insecure: 8, unsupported: 9, error: 10,
  'model-failed': 11,
});

export function packHandFeed(buf, f) {
  buf[SLOT.VERSION] = BUFFER_VERSION;
  buf[SLOT.STATUS] = STATUS_CODE[f.status] ?? STATUS_CODE.error;
  buf[SLOT.SEQ] = f.seq || 0;
  const hi = Math.floor((f.t || 0) / 65536);
  buf[SLOT.T_HI] = hi;
  buf[SLOT.T_LO] = (f.t || 0) - hi * 65536;
  buf[SLOT.ASPECT] = f.aspect || (4 / 3);
  const hands = f.hands || [];
  const n = Math.min(hands.length, SLOT.MAX_HANDS);
  buf[SLOT.HANDS] = n;
  buf[SLOT.FPS] = f.fps || 0;
  buf[SLOT.INFER_MS] = f.inferMs || 0;
  buf[SLOT.LATENCY] = f.latencyMs || 0;
  buf[SLOT.PAUSED] = f.paused ? 1 : 0;
  buf[SLOT.GAIN] = f.gain || 1;
  buf[SLOT.LUM] = f.lum || 0;
  buf[SLOT.HAND_MODE] = f.handMode | 0;
  buf[SLOT.TRIGGER_MODE] = f.triggerMode | 0;
  buf[SLOT.CAL_X] = f.calX ?? 0.58;
  buf[SLOT.CAL_Y] = f.calY ?? 0.44;
  buf[SLOT.CAL_VALID] = f.calValid ? 1 : 0;

  for (let h = 0; h < n; h++) {
    const hand = hands[h];
    const base = SLOT.HAND_DATA + h * SLOT.STRIDE;
    buf[base] = hand.side || 0;
    buf[base + 1] = hand.score || 0;
    buf[base + 2] = hand.poseFallback ? 1 : 0;
    buf[base + 3] = 0;

    const imgOff = base + HAND_META;
    const lm = hand.lm;
    for (let i = 0; i < HAND_LANDMARKS; i++) {
      const q = lm && lm[i];
      const o = imgOff + i * 3;
      if (q) {
        buf[o] = q.x;
        buf[o + 1] = q.y;
        buf[o + 2] = q.z || 0;
      } else {
        buf[o] = 0; buf[o + 1] = 0; buf[o + 2] = 0;
      }
    }

    const wOff = imgOff + HAND_IMG_FLOATS;
    const wlm = hand.world;
    for (let i = 0; i < HAND_LANDMARKS; i++) {
      const q = wlm && wlm[i];
      const o = wOff + i * 3;
      if (q) {
        buf[o] = q.x;
        buf[o + 1] = q.y;
        buf[o + 2] = q.z || 0;
      } else {
        buf[o] = 0; buf[o + 1] = 0; buf[o + 2] = 0;
      }
    }
  }
  return buf;
}
