using System.Collections.Generic;
using UnityEngine;

namespace NinjaVision
{
    public enum VisionStatus
    {
        Idle = 0,
        Loading = 1,
        Running = 2,
        PermissionDenied = 5,
        NoCamera = 6,
        CameraBusy = 7,
        Insecure = 8,
        Unsupported = 9,
        Error = 10,
        ModelFailed = 11,
    }

    public enum TargetHandMode
    {
        RightOnly = 0,
        LeftOnly = 1,
        Any = 2,
    }

    public enum SliceTriggerMode
    {
        Pinch = 0,
        VelocityKatana = 1,
        Fist = 2,
    }

    public sealed class HandObservation
    {
        public const int LandmarkCount = 21;

        public int Side;
        public float Score;
        /// <summary>True when HandLandmarker missed a blurred/far frame and PoseLandmarker rescued exact wrist position.</summary>
        public bool IsPoseFallback;
        public readonly Vector3[] Landmarks = new Vector3[LandmarkCount];
        public readonly Vector3[] WorldLandmarks = new Vector3[LandmarkCount];
    }

    /// <summary>
    /// Exact C# mirror of handvision/feed-buffer.js v3.
    /// Zero per-frame allocation reader for WebGL JS -> C# landmark transfer.
    /// </summary>
    public static class HandFeedBuffer
    {
        public const int LandmarkCount = 21;
        public const int HandMeta = 4;
        public const int ImageFloats = LandmarkCount * 3;
        public const int WorldFloats = LandmarkCount * 3;
        public const int HandStride = HandMeta + ImageFloats + WorldFloats; // 130

        public const int Version = 0;
        public const int Status = 1;
        public const int Seq = 2;
        public const int THi = 3;
        public const int TLo = 4;
        public const int Aspect = 5;
        public const int Hands = 6;
        public const int Fps = 7;
        public const int InferMs = 8;
        public const int LatencyMs = 9;
        public const int Paused = 10;
        public const int Gain = 11;
        public const int Lum = 12;
        public const int HandMode = 13;
        public const int TriggerMode = 14;
        public const int CalX = 15;
        public const int CalY = 16;
        public const int CalValid = 17;

        public const int HandData = 20;
        public const int MaxHands = 2;
        public const int Length = HandData + MaxHands * HandStride; // 280
        public const int BufferVersion = 3;
        public const int StatusRunning = 2;

        public static double TimestampMs(float[] b)
        {
            return b[THi] * 65536.0 + b[TLo];
        }

        public static int ReadHands(float[] b, HandObservation[] pool, List<HandObservation> into)
        {
            into.Clear();
            int count = Mathf.Clamp((int)b[Hands], 0, Mathf.Min(MaxHands, pool.Length));
            for (int h = 0; h < count; h++)
            {
                HandObservation obs = pool[h];
                int basePos = HandData + h * HandStride;
                obs.Side = Mathf.RoundToInt(b[basePos]);
                obs.Score = b[basePos + 1];
                obs.IsPoseFallback = b[basePos + 2] > 0.5f;

                int imgOff = basePos + HandMeta;
                int worldOff = imgOff + ImageFloats;
                for (int i = 0; i < LandmarkCount; i++)
                {
                    int o = imgOff + i * 3;
                    int wo = worldOff + i * 3;
                    obs.Landmarks[i] = new Vector3(b[o], b[o + 1], b[o + 2]);
                    obs.WorldLandmarks[i] = new Vector3(b[wo], b[wo + 1], b[wo + 2]);
                }
                into.Add(obs);
            }
            return count;
        }
    }
}
