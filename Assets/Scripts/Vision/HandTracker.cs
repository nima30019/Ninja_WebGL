using System;
using System.Collections.Generic;
using UnityEngine;

namespace NinjaVision
{
    /// <summary>
    /// Low-latency 1-Euro filter tuned for 8-30 FPS webcams: minimal lag without lookahead overshoot.
    /// </summary>
    public sealed class OneEuroFilter2D
    {
        private readonly float minCutoff;
        private readonly float beta;
        private readonly float dCutoff;

        private bool initialized;
        private Vector2 prevRaw;
        private Vector2 prevFiltered;
        private Vector2 prevDeriv;

        public Vector2 SmoothedVelocity => prevDeriv;

        public OneEuroFilter2D(float minCutoff = 9.5f, float beta = 0.85f, float dCutoff = 2.0f)
        {
            this.minCutoff = minCutoff;
            this.beta = beta;
            this.dCutoff = dCutoff;
        }

        public void Reset()
        {
            initialized = false;
            prevDeriv = Vector2.zero;
        }

        private static float Alpha(float cutoff, float dt)
        {
            float tau = 1f / (2f * Mathf.PI * Mathf.Max(0.001f, cutoff));
            return 1f / (1f + tau / Mathf.Max(1e-4f, dt));
        }

        public Vector2 Filter(Vector2 value, float dt)
        {
            dt = Mathf.Clamp(dt, 1f / 240f, 0.25f);
            if (!initialized)
            {
                initialized = true;
                prevRaw = value;
                prevFiltered = value;
                prevDeriv = Vector2.zero;
                return value;
            }

            Vector2 rawVel = (value - prevRaw) / dt;
            prevRaw = value;

            float dAlpha = Alpha(dCutoff, dt);
            Vector2 ed = Vector2.Lerp(prevDeriv, rawVel, dAlpha);
            prevDeriv = ed;

            float speed = ed.magnitude;
            float cutoff = minCutoff + beta * speed * 14f;
            float alpha = Alpha(cutoff, dt);
            Vector2 filtered = Vector2.Lerp(prevFiltered, value, alpha);
            prevFiltered = filtered;
            return filtered;
        }
    }

    public struct HandTrackerState
    {
        public int ActiveIndex;
        public bool HasHand;
        public bool HasWrongHand;
        public bool IsActive;
        public float TriggerScore;
        public int CurledFingers;
        public Vector2 RawNormalizedPos;
        public Vector2 FilteredNormalizedPos;
    }

    /// <summary>
    /// Precision right-hand tracker engineered for real webcam ergonomics and 8-30 FPS resilience:
    /// - Ergonomic right-shoulder default center (0.58, 0.44) + live 1-tap calibration support.
    /// - Dual 2D+3D pinch metric resilient to hand tilt angles.
    /// - Extended 320ms tracking grace so occasional missed low-FPS frames never cut off a slice.
    /// </summary>
    public sealed class HandTracker
    {
        private static readonly int[][] FingerJoints =
        {
            new[] { 5, 6, 8 },
            new[] { 9, 10, 12 },
            new[] { 13, 14, 16 },
            new[] { 17, 18, 20 },
        };

        private readonly OneEuroFilter2D cursorFilter = new OneEuroFilter2D(minCutoff: 9.5f, beta: 0.85f, dCutoff: 2.0f);

        private double lastFrameMs = -10000;
        private double lastSeenMs = -10000;
        private double lastRealHandMs = -10000;
        private double offConfirmSinceMs = -10000;
        private double lastKatanaMoveMs = -10000;
        private bool prevActive;
        private bool wasTracking;

        // Dual-metric Pinch tuning
        public float PinchEnterScore { get; set; } = 0.52f;
        public float PinchExitScore { get; set; } = 0.32f;
        public double PinchReleaseHoldMs { get; set; } = 20.0;

        // Velocity Katana tuning
        public float KatanaEnterSpeed { get; set; } = 0.28f;
        public float KatanaExitSpeed { get; set; } = 0.16f;
        public double KatanaSustainMs { get; set; } = 130.0;

        // Fist tuning
        public float FistEnterScore { get; set; } = 0.50f;
        public float FistExitScore { get; set; } = 0.36f;
        public int FistEnterMinFingers { get; set; } = 3;
        public double FistReleaseHoldMs { get; set; } = 20.0;

        // Shared tracking & ergonomic mapping tuning
        public double TrackingGraceMs { get; set; } = 220.0;
        public double PoseFallbackActiveHoldMs { get; set; } = 300.0;
        public float ContinuityLockRadius { get; set; } = 0.24f;
        public float CenterX { get; set; } = 0.58f;
        public float CenterY { get; set; } = 0.44f;
        public float HalfSpanX { get; set; } = 0.26f;
        public float HalfSpanY { get; set; } = 0.23f;
        public float Deadzone { get; set; } = 0.0020f;
        public bool MirrorX { get; set; } = true;

        public HandTrackerState Update(
            IReadOnlyList<HandObservation> hands,
            double timestampMs,
            float cameraAspect,
            TargetHandMode mode,
            SliceTriggerMode triggerMode = SliceTriggerMode.Pinch)
        {
            int picked = SelectHand(hands, mode, out bool wrongHand);

            if (picked < 0)
            {
                bool inGrace = wasTracking && (timestampMs - lastSeenMs) <= TrackingGraceMs;
                if (!inGrace)
                {
                    wasTracking = false;
                    prevActive = false;
                    cursorFilter.Reset();
                    return new HandTrackerState
                    {
                        ActiveIndex = -1,
                        HasHand = false,
                        HasWrongHand = wrongHand,
                        IsActive = false,
                        TriggerScore = 0f,
                        CurledFingers = 0,
                        RawNormalizedPos = LastFilteredPos,
                        FilteredNormalizedPos = LastFilteredPos,
                    };
                }

                return new HandTrackerState
                {
                    ActiveIndex = -1,
                    HasHand = true,
                    HasWrongHand = false,
                    IsActive = prevActive,
                    TriggerScore = LastTriggerScore,
                    CurledFingers = LastCurled,
                    RawNormalizedPos = LastRawPos,
                    FilteredNormalizedPos = LastFilteredPos,
                };
            }

            HandObservation hand = hands[picked];
            float dt = lastFrameMs > 0 ? Mathf.Max(0.004f, (float)((timestampMs - lastFrameMs) * 0.001)) : (1f / 15f);
            lastFrameMs = timestampMs;
            lastSeenMs = timestampMs;

            Vector2 anchorRaw = ComputeAimAnchorNormalized(hand.Landmarks);
            Vector2 mapped = MapToComfortWorkspace(anchorRaw);
            Vector2 filtered = cursorFilter.Filter(mapped, dt);
            if (wasTracking && Vector2.Distance(filtered, LastFilteredPos) < Deadzone)
            {
                filtered = LastFilteredPos;
            }
            wasTracking = true;

            LastRawPos = mapped;
            LastFilteredPos = filtered;

            float triggerScore;
            int curledCount = 0;
            bool activeNow;

            if (hand.IsPoseFallback)
            {
                // Pose rescued the exact wrist position on a fast blurred/far frame:
                // NEVER run finger geometry on stacked fallback points (prevents false fist clicks!).
                if (triggerMode == SliceTriggerMode.VelocityKatana)
                {
                    float speed = cursorFilter.SmoothedVelocity.magnitude;
                    triggerScore = Mathf.Clamp01(speed / Mathf.Max(0.1f, KatanaEnterSpeed * 1.4f));
                    activeNow = EvaluateVelocityKatana(speed, sheathedByFist: false, timestampMs);
                }
                else
                {
                    bool canHold = prevActive && (timestampMs - lastRealHandMs) <= PoseFallbackActiveHoldMs;
                    activeNow = canHold;
                    prevActive = canHold;
                    triggerScore = canHold ? LastTriggerScore : 0f;
                }
            }
            else
            {
                lastRealHandMs = timestampMs;
                if (triggerMode == SliceTriggerMode.Pinch)
                {
                    triggerScore = ComputePinchScore(hand.WorldLandmarks, hand.Landmarks, cameraAspect);
                    activeNow = EvaluateSchmittHysteresis(triggerScore, PinchEnterScore, PinchExitScore, PinchReleaseHoldMs, timestampMs);
                }
                else if (triggerMode == SliceTriggerMode.VelocityKatana)
                {
                    float speed = cursorFilter.SmoothedVelocity.magnitude;
                    float fistSafety = ComputeFistScore(hand.WorldLandmarks, hand.Landmarks, cameraAspect, out curledCount);
                    bool sheathedByFist = fistSafety >= 0.62f && curledCount >= 3;
                    triggerScore = sheathedByFist ? 0f : Mathf.Clamp01(speed / Mathf.Max(0.1f, KatanaEnterSpeed * 1.4f));
                    activeNow = EvaluateVelocityKatana(speed, sheathedByFist, timestampMs);
                }
                else
                {
                    triggerScore = ComputeFistScore(hand.WorldLandmarks, hand.Landmarks, cameraAspect, out curledCount);
                    bool canEnter = triggerScore >= FistEnterScore && curledCount >= FistEnterMinFingers;
                    bool wantsExit = triggerScore <= FistExitScore || curledCount <= 1;
                    activeNow = EvaluateBooleanHysteresis(canEnter, wantsExit, FistReleaseHoldMs, timestampMs);
                }
            }

            LastTriggerScore = triggerScore;
            LastCurled = curledCount;

            return new HandTrackerState
            {
                ActiveIndex = picked,
                HasHand = true,
                HasWrongHand = false,
                IsActive = activeNow,
                TriggerScore = triggerScore,
                CurledFingers = curledCount,
                RawNormalizedPos = mapped,
                FilteredNormalizedPos = filtered,
            };
        }

        private Vector2 LastRawPos { get; set; } = new Vector2(0.5f, 0.5f);
        private Vector2 LastFilteredPos { get; set; } = new Vector2(0.5f, 0.5f);
        private float LastTriggerScore { get; set; }
        private int LastCurled { get; set; }

        private int SelectHand(IReadOnlyList<HandObservation> hands, TargetHandMode mode, out bool wrongHandVisible)
        {
            wrongHandVisible = false;
            if (hands == null || hands.Count == 0)
                return -1;

            int desiredSide = mode == TargetHandMode.RightOnly ? 1 : (mode == TargetHandMode.LeftOnly ? -1 : 0);
            int bestIdx = -1;
            float bestMetric = float.MinValue;

            for (int i = 0; i < hands.Count; i++)
            {
                HandObservation h = hands[i];
                Vector2 p = MapToComfortWorkspace(ComputeAimAnchorNormalized(h.Landmarks));
                float distToLast = Vector2.Distance(p, LastRawPos);

                bool sideMatches = desiredSide == 0 || h.Side == desiredSide;
                // Spatial continuity lock: if already locked onto the user's right hand and a fast rotated fist
                // momentarily flips MediaPipe handedness to Left, keep tracking seamlessly within ContinuityLockRadius!
                bool continuityOverride = !sideMatches && !h.IsPoseFallback && wasTracking && distToLast <= ContinuityLockRadius;
                if (!sideMatches && !continuityOverride)
                {
                    if (h.Side != 0) wrongHandVisible = true;
                    continue;
                }

                float sideBonus = sideMatches ? 0.5f : 0f;
                float realHandBonus = h.IsPoseFallback ? 0f : 0.4f;
                float continuityBonus = wasTracking ? Mathf.Max(0f, 0.6f - distToLast) : 0f;
                float metric = h.Score + sideBonus + realHandBonus + continuityBonus;
                if (metric > bestMetric)
                {
                    bestMetric = metric;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        private Vector2 ComputeAimAnchorNormalized(Vector3[] lm)
        {
            Vector3 p =
                0.45f * lm[5] +
                0.35f * lm[9] +
                0.20f * lm[0];

            float sx = MirrorX ? (1f - p.x) : p.x;
            float sy = 1f - p.y;
            return new Vector2(sx, sy);
        }

        private Vector2 MapToComfortWorkspace(Vector2 p)
        {
            float hx = Mathf.Max(0.10f, HalfSpanX);
            float hy = Mathf.Max(0.10f, HalfSpanY);
            float x = Mathf.InverseLerp(CenterX - hx, CenterX + hx, p.x);
            float y = Mathf.InverseLerp(CenterY - hy, CenterY + hy, p.y);
            return new Vector2(Mathf.Clamp01(x), Mathf.Clamp01(y));
        }

        /// <summary>
        /// Blends 3D metric world distance and 2D aspect-scaled image distance so tilting the hand sideways never breaks Pinch.
        /// </summary>
        public static float ComputePinchScore(Vector3[] worldLm, Vector3[] imgLm, float aspect)
        {
            float a = Mathf.Max(0.5f, aspect);
            Vector2 imgWrist = new Vector2(imgLm[0].x * a, imgLm[0].y);
            Vector2 imgM9 = new Vector2(imgLm[9].x * a, imgLm[9].y);
            Vector2 imgThumb = new Vector2(imgLm[4].x * a, imgLm[4].y);
            Vector2 imgIndex = new Vector2(imgLm[8].x * a, imgLm[8].y);
            float palm2D = Mathf.Max(0.03f, Vector2.Distance(imgWrist, imgM9));
            float ratio2D = Vector2.Distance(imgThumb, imgIndex) / palm2D;

            float ratio = ratio2D;
            if (HasValidWorldGeometry(worldLm))
            {
                float palm3D = Mathf.Max(0.025f, Vector3.Distance(worldLm[0], worldLm[9]));
                float ratio3D = Vector3.Distance(worldLm[4], worldLm[8]) / palm3D;
                ratio = Mathf.Min(ratio3D, ratio2D * 1.05f);
            }

            return Mathf.Clamp01(Mathf.InverseLerp(0.68f, 0.28f, ratio));
        }

        public static float ComputeFistScore(Vector3[] worldLm, Vector3[] imgLm, float aspect, out int curledCount)
        {
            bool hasWorld = HasValidWorldGeometry(worldLm);
            Vector3 scaleAspect = new Vector3(Mathf.Max(0.5f, aspect), 1f, 1f);

            Vector3 wrist = hasWorld ? worldLm[0] : Vector3.Scale(imgLm[0], scaleAspect);
            Vector3 m5 = hasWorld ? worldLm[5] : Vector3.Scale(imgLm[5], scaleAspect);
            Vector3 m9 = hasWorld ? worldLm[9] : Vector3.Scale(imgLm[9], scaleAspect);
            Vector3 m13 = hasWorld ? worldLm[13] : Vector3.Scale(imgLm[13], scaleAspect);
            Vector3 m17 = hasWorld ? worldLm[17] : Vector3.Scale(imgLm[17], scaleAspect);

            float palmScale = Mathf.Max(0.02f, Vector3.Distance(wrist, m9));
            Vector3 palmCenter = (wrist + m5 + m9 + m13 + m17) * 0.2f;

            float total = 0f;
            curledCount = 0;

            for (int f = 0; f < FingerJoints.Length; f++)
            {
                int iMcp = FingerJoints[f][0];
                int iPip = FingerJoints[f][1];
                int iTip = FingerJoints[f][2];

                Vector3 mcp = hasWorld ? worldLm[iMcp] : Vector3.Scale(imgLm[iMcp], scaleAspect);
                Vector3 pip = hasWorld ? worldLm[iPip] : Vector3.Scale(imgLm[iPip], scaleAspect);
                Vector3 tip = hasWorld ? worldLm[iTip] : Vector3.Scale(imgLm[iTip], scaleAspect);

                float wristToMcp = Mathf.Max(0.015f, Vector3.Distance(wrist, mcp));
                float extRatio = Vector3.Distance(wrist, tip) / wristToMcp;
                float palmTipRatio = Vector3.Distance(palmCenter, tip) / palmScale;
                float bendCos = Vector3.Dot((mcp - pip).normalized, (tip - pip).normalized);

                float cExt = Mathf.InverseLerp(1.68f, 1.08f, extRatio);
                float cPalm = Mathf.InverseLerp(1.22f, 0.78f, palmTipRatio);
                float cBend = Mathf.InverseLerp(-0.45f, 0.25f, bendCos);

                float curl = 0.45f * cExt + 0.35f * cPalm + 0.20f * cBend;
                if (curl >= 0.50f) curledCount++;
                total += curl;
            }

            return Mathf.Clamp01(total / FingerJoints.Length);
        }

        private static bool HasValidWorldGeometry(Vector3[] worldLm)
        {
            if (worldLm == null || worldLm.Length < HandObservation.LandmarkCount)
                return false;
            return Vector3.SqrMagnitude(worldLm[9] - worldLm[0]) > 1e-5f;
        }

        private bool EvaluateSchmittHysteresis(float score, float enterScore, float exitScore, double releaseMs, double timestampMs)
        {
            return EvaluateBooleanHysteresis(score >= enterScore, score <= exitScore, releaseMs, timestampMs);
        }

        private bool EvaluateBooleanHysteresis(bool canEnter, bool wantsExit, double releaseMs, double timestampMs)
        {
            if (!prevActive)
            {
                offConfirmSinceMs = -10000;
                if (canEnter) prevActive = true;
                return prevActive;
            }

            if (!wantsExit)
            {
                offConfirmSinceMs = -10000;
                return true;
            }

            if (offConfirmSinceMs < 0)
            {
                offConfirmSinceMs = timestampMs;
                return true;
            }

            if (timestampMs - offConfirmSinceMs >= releaseMs)
            {
                prevActive = false;
                offConfirmSinceMs = -10000;
            }
            return prevActive;
        }

        private bool EvaluateVelocityKatana(float speed, bool sheathedByFist, double timestampMs)
        {
            if (sheathedByFist)
            {
                prevActive = false;
                lastKatanaMoveMs = -10000;
                return false;
            }

            if (speed >= KatanaEnterSpeed)
            {
                prevActive = true;
                lastKatanaMoveMs = timestampMs;
                return true;
            }

            if (prevActive && speed >= KatanaExitSpeed)
            {
                lastKatanaMoveMs = timestampMs;
                return true;
            }

            if (prevActive && (timestampMs - lastKatanaMoveMs) < KatanaSustainMs)
            {
                return true;
            }

            prevActive = false;
            return false;
        }
    }
}
