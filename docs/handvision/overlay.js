// Hand preview drawing inside the mirrored webcam box (#dv-cam).
// Draws the active comfort workspace box, 21 hand landmarks, and pinch feedback.

const HAND_CONNECTIONS = [
  [0, 1], [1, 2], [2, 3], [3, 4],
  [0, 5], [5, 6], [6, 7], [7, 8],
  [5, 9], [9, 10], [10, 11], [11, 12],
  [9, 13], [13, 14], [14, 15], [15, 16],
  [13, 17], [17, 18], [18, 19], [19, 20],
  [0, 17],
];

export function drawHandsOverlay(ctx, hands, ui) {
  const { width: w, height: h } = ctx.canvas;
  ctx.clearRect(0, 0, w, h);

  // Subtle dashed guide showing ergonomic comfort workspace box (halfSpan 0.26 x 0.23)
  const calRawX = 1 - (ui.calX ?? 0.58);
  const calRawY = 1 - (ui.calY ?? 0.44);
  const rx = (calRawX - 0.26) * w;
  const ry = (calRawY - 0.23) * h;
  const rw = 0.52 * w;
  const rh = 0.46 * h;
  ctx.save();
  ctx.strokeStyle = 'rgba(255, 255, 255, 0.22)';
  ctx.lineWidth = 1;
  ctx.setLineDash([4, 4]);
  ctx.strokeRect(rx, ry, rw, rh);
  ctx.restore();

  if (!hands || !hands.length) return;

  const s = Math.min(w, h);
  for (let idx = 0; idx < hands.length; idx++) {
    const hand = hands[idx];
    const lm = hand && hand.lm;
    if (!lm || lm.length < 21) continue;

    const isSelected = ui.activeIndex === idx;
    const isActive = isSelected && ui.isActive;
    const stroke = isSelected
      ? (isActive ? '#34d399' : '#fbbf24')
      : 'rgba(148, 163, 184, 0.55)';

    if (hand.poseFallback) {
      // Pose wrist lock rescue indicator (crisp pulsing wrist ring)
      const p = lm[0];
      ctx.save();
      ctx.strokeStyle = stroke;
      ctx.lineWidth = Math.max(2.5, s * 0.015);
      ctx.beginPath();
      ctx.arc(p.x * w, p.y * h, Math.max(7, s * 0.045), 0, Math.PI * 2);
      ctx.stroke();
      ctx.fillStyle = stroke;
      ctx.beginPath();
      ctx.arc(p.x * w, p.y * h, Math.max(3, s * 0.018), 0, Math.PI * 2);
      ctx.fill();
      ctx.restore();
      continue;
    }

    ctx.save();
    ctx.lineCap = 'round';
    ctx.lineWidth = Math.max(1.5, s * (isSelected ? 0.011 : 0.007));
    ctx.strokeStyle = stroke;
    if (!isSelected) ctx.setLineDash([4, 4]);

    ctx.beginPath();
    for (const [a, b] of HAND_CONNECTIONS) {
      const pa = lm[a], pb = lm[b];
      ctx.moveTo(pa.x * w, pa.y * h);
      ctx.lineTo(pb.x * w, pb.y * h);
    }
    ctx.stroke();

    ctx.fillStyle = stroke;
    const r = Math.max(2, s * (isSelected ? 0.012 : 0.008));
    for (let i = 0; i < 21; i++) {
      ctx.beginPath();
      const mult = (i === 5 || i === 9) ? 1.35 : 1;
      ctx.arc(lm[i].x * w, lm[i].y * h, r * mult, 0, Math.PI * 2);
      ctx.fill();
    }

    if (isSelected && ui.triggerMode === 0) {
      const t = lm[4], idxTip = lm[8];
      ctx.strokeStyle = isActive ? '#34d399' : 'rgba(255,255,255,0.8)';
      ctx.lineWidth = Math.max(2, s * 0.015);
      ctx.beginPath();
      ctx.moveTo(t.x * w, t.y * h);
      ctx.lineTo(idxTip.x * w, idxTip.y * h);
      ctx.stroke();

      ctx.fillStyle = isActive ? '#34d399' : '#fff';
      for (const p of [t, idxTip]) {
        ctx.beginPath();
        ctx.arc(p.x * w, p.y * h, r * 1.5, 0, Math.PI * 2);
        ctx.fill();
      }
    }
    ctx.restore();
  }
}
