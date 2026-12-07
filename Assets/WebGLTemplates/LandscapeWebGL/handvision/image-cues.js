// Lightweight image preparation beside HandLandmarker:
// downscales into 256px GPU canvas (0 readback overhead in normal lighting) and lifts dark rooms cleanly.

const TW = 32, TH = 24;
const MAX_SIDE = 256;
const LIFT_GAMMA = 0.52;
const PROBE_AFTER = 8;
const RELAX_FRAMES = 45;
const ANALYSE_EVERY = 30;

export class FrameCues {
  /** @param {(w:number,h:number)=>OffscreenCanvas|HTMLCanvasElement} makeCanvas */
  constructor(makeCanvas) {
    this.tiny = makeCanvas(TW, TH);
    this.tctx = this.tiny.getContext('2d', { willReadFrequently: true });
    this.work = makeCanvas(2, 2);
    this.wctx = this.work.getContext('2d', { willReadFrequently: true });
    this.gpu = makeCanvas(2, 2);
    this.gctx = this.gpu.getContext('2d');
    this.frame = 0;
    this.lum = 0.5;
    this.lift = false;
    this.keepLift = false;
    this.miss = 0;
    this.bright = 0;
    this.lut = new Uint8ClampedArray(256);
    for (let i = 0; i < 256; i++) this.lut[i] = Math.round(Math.pow(i / 255, LIFT_GAMMA) * 255);
  }

  get gain() { return this.lift ? 1 / LIFT_GAMMA : 1; }

  prepare(src, sx, sy, sw, sh, adaptive = true) {
    if (this.frame % ANALYSE_EVERY === 0) {
      this.tctx.drawImage(src, sx, sy, sw, sh, 0, 0, TW, TH);
      const px = this.tctx.getImageData(0, 0, TW, TH).data;
      let sum = 0, n = 0;
      for (let y = 3; y < TH - 3; y++) {
        for (let x = 4; x < TW - 4; x++) {
          const o = (y * TW + x) * 4;
          sum += 0.299 * px[o] + 0.587 * px[o + 1] + 0.114 * px[o + 2];
          n++;
        }
      }
      this.lum = n > 0 ? sum / n / 255 : 0.5;
    }
    this.frame++;

    const darkRoom = this.lum < 0.22;
    this.lift = adaptive && darkRoom && (this.miss >= PROBE_AFTER ? (this.miss % 2 === 0) !== this.keepLift : this.keepLift);

    const scale = Math.min(1, MAX_SIDE / Math.max(sw, sh));
    const w = Math.max(2, Math.round(sw * scale));
    const h = Math.max(2, Math.round(sh * scale));

    if (!this.lift) {
      if (this.gpu.width !== w || this.gpu.height !== h) { this.gpu.width = w; this.gpu.height = h; }
      this.gctx.drawImage(src, sx, sy, sw, sh, 0, 0, w, h);
      return this.gpu;
    }

    if (this.work.width !== w || this.work.height !== h) { this.work.width = w; this.work.height = h; }
    this.wctx.drawImage(src, sx, sy, sw, sh, 0, 0, w, h);
    const img = this.wctx.getImageData(0, 0, w, h);
    const d = img.data, lut = this.lut;
    for (let i = 0; i < d.length; i += 4) {
      d[i] = lut[d[i]];
      d[i + 1] = lut[d[i + 1]];
      d[i + 2] = lut[d[i + 2]];
    }
    this.wctx.putImageData(img, 0, 0);
    return this.work;
  }

  feedback(foundCount) {
    if (foundCount > 0) {
      if (this.miss >= PROBE_AFTER) this.keepLift = this.lift;
      this.miss = 0;
      if (this.keepLift && this.lum > 0.35) {
        if (++this.bright >= RELAX_FRAMES) { this.keepLift = false; this.bright = 0; }
      } else {
        this.bright = 0;
      }
    } else {
      this.miss++;
      this.bright = 0;
    }
  }
}
