using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using NinjaVision;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Connects MediaPipe HandLandmarker (WebGL) or synthetic frames (Editor/Tests) to Ninja_WebGL.
/// Automatically initializes across all scenes; integrates center calibration and smooth 60fps interpolation.
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class HandVisionInput : MonoBehaviour
{
    public static HandVisionInput Instance { get; private set; }

    [Header("Camera & Model (WebGL)")]
    [Range(15, 60)] public int maxFps = 60;
    public int cameraWidth = 480;
    public int cameraHeight = 360;
    public int cameraFps = 30;
    [Range(1, 2)] public int numHands = 1;

    [Header("Ergonomic Calibration & Filtering")]
    public TargetHandMode defaultHandMode = TargetHandMode.RightOnly;
    public SliceTriggerMode defaultTriggerMode = SliceTriggerMode.Fist;
    [Range(0.10f, 0.38f)] public float halfSpanX = 0.26f;
    [Range(0.10f, 0.38f)] public float halfSpanY = 0.23f;
    [Tooltip("High-speed follow rate on micro-steps; fast slashes snap instantaneously for zero lag.")]
    [Range(25f, 120f)] public float renderFollowRate = 75f;

    public VisionStatus Status { get; private set; } = VisionStatus.Idle;
    public bool HasHand { get; private set; }
    public bool HasWrongHand { get; private set; }
    public bool IsFist { get; private set; }
    public bool FistDown { get; private set; }
    public bool FistUp { get; private set; }
    public float FistScore { get; private set; }
    public Vector2 NormalizedScreenPos { get; private set; } = new Vector2(0.5f, 0.5f);
    public Vector2 ScreenPosition => new Vector2(NormalizedScreenPos.x * Screen.width, NormalizedScreenPos.y * Screen.height);
    public float Fps { get; private set; }
    public float InferMs { get; private set; }

    private readonly HandTracker tracker = new HandTracker();
    private readonly List<HandObservation> hands = new List<HandObservation>(2);
    private readonly HandObservation[] pool = { new HandObservation(), new HandObservation() };

    private Vector2 goalNormalizedPos = new Vector2(0.5f, 0.5f);
    private HandTrackerState lastTrackerState;
    private bool started;
    private bool prevActiveEdge;
    private bool prevHasHand;
    private float calCenterX = 0.58f;
    private float calCenterY = 0.44f;

#if UNITY_WEBGL && !UNITY_EDITOR
    private readonly float[] buf = new float[HandFeedBuffer.Length];
    private int lastSeq = -1;
    private float lastWebGLFrameTime = -10f;

    [DllImport("__Internal")] private static extern void HandVision_Start(string configJson);
    [DllImport("__Internal")] private static extern int HandVision_Read(float[] buffer, int length);
    [DllImport("__Internal")] private static extern void HandVision_SetUi(int activeIndex, int hasHand, int hasWrongHand, int isActive, float meterScore, float normX, float normY, int showReticle);
    [DllImport("__Internal")] private static extern void HandVision_SetPaused(int paused);
    [DllImport("__Internal")] private static extern void HandVision_Stop();
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        HandVisionInput existing = FindFirstObjectByType<HandVisionInput>(FindObjectsInactive.Include);
        if (existing != null) return;

        GameObject go = new GameObject("HandVisionInput");
        go.AddComponent<HandVisionInput>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        if (Application.isPlaying)
        {
            DontDestroyOnLoad(transform.root.gameObject);
        }
        SyncTrackerSettings();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        StartVision();
    }

    public void StartVision()
    {
        if (started) return;
        started = true;
#if UNITY_WEBGL && !UNITY_EDITOR
        string cfg = $"{{\"delegate\":\"GPU\",\"numHands\":{numHands},\"maxFps\":{maxFps},\"width\":{cameraWidth},\"height\":{cameraHeight},\"fps\":{cameraFps}}}";
        HandVision_Start(cfg);
        Status = VisionStatus.Loading;
#else
        Status = VisionStatus.Running;
#endif
    }

    public void SetCalibrationCenter(float centerX, float centerY)
    {
        calCenterX = Mathf.Clamp(centerX, 0.20f, 0.80f);
        calCenterY = Mathf.Clamp(centerY, 0.20f, 0.80f);
        SyncTrackerSettings();
    }

    private void SyncTrackerSettings()
    {
        tracker.CenterX = calCenterX;
        tracker.CenterY = calCenterY;
        tracker.HalfSpanX = halfSpanX;
        tracker.HalfSpanY = halfSpanY;
    }

    private void Update()
    {
        SyncTrackerSettings();
        FistDown = false;
        FistUp = false;

#if UNITY_WEBGL && !UNITY_EDITOR
        PollWebGL();
#endif

        if (HasHand)
        {
            float dist = Vector2.Distance(NormalizedScreenPos, goalNormalizedPos);
            if (dist >= 0.025f)
            {
                // Instant snap on deliberate swipes -> zero rubber-band lag!
                NormalizedScreenPos = goalNormalizedPos;
            }
            else
            {
                float alpha = 1f - Mathf.Exp(-renderFollowRate * Mathf.Max(Time.unscaledDeltaTime, 0.001f));
                NormalizedScreenPos = Vector2.Lerp(NormalizedScreenPos, goalNormalizedPos, alpha);
            }
        }

        bool activeNow = HasHand && IsFist;
        FistDown = activeNow && !prevActiveEdge;
        FistUp = !activeNow && prevActiveEdge;
        prevActiveEdge = activeNow;

#if UNITY_WEBGL && !UNITY_EDITOR
        bool showReticle = HasHand && IsGameplaySceneActive();
        HandVision_SetUi(
            lastTrackerState.ActiveIndex,
            HasHand ? 1 : 0,
            HasWrongHand ? 1 : 0,
            activeNow ? 1 : 0,
            FistScore,
            NormalizedScreenPos.x,
            NormalizedScreenPos.y,
            showReticle ? 1 : 0);
#endif
    }

    private static bool IsGameplaySceneActive()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        return string.Equals(sceneName, "GameScene", StringComparison.OrdinalIgnoreCase);
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    private void PollWebGL()
    {
        int n = HandVision_Read(buf, buf.Length);
        if (n < HandFeedBuffer.HandData) return;

        Fps = buf[HandFeedBuffer.Fps];
        InferMs = buf[HandFeedBuffer.InferMs];

        int feedStatus = (int)buf[HandFeedBuffer.Status];
        if (feedStatus != HandFeedBuffer.StatusRunning)
        {
            Status = (VisionStatus)feedStatus;
            if (feedStatus >= 5) ClearHandState();
            return;
        }

        Status = VisionStatus.Running;
        int seq = (int)buf[HandFeedBuffer.Seq];
        if (seq == lastSeq)
        {
            // Keep grace >= 550ms so 8 FPS hardware cameras don't wipe tracking between slow frames
            if (HasHand && Time.unscaledTime - lastWebGLFrameTime > 0.55f) ClearHandState();
            return;
        }

        lastSeq = seq;
        lastWebGLFrameTime = Time.unscaledTime;
        if (buf[HandFeedBuffer.CalValid] > 0.5f)
        {
            calCenterX = Mathf.Clamp(buf[HandFeedBuffer.CalX], 0.20f, 0.80f);
            calCenterY = Mathf.Clamp(buf[HandFeedBuffer.CalY], 0.20f, 0.80f);
            SyncTrackerSettings();
        }

        float aspect = Mathf.Max(0.5f, buf[HandFeedBuffer.Aspect]);
        TargetHandMode handMode = (TargetHandMode)Mathf.Clamp((int)buf[HandFeedBuffer.HandMode], 0, 2);
        SliceTriggerMode triggerMode = (SliceTriggerMode)Mathf.Clamp((int)buf[HandFeedBuffer.TriggerMode], 0, 2);
        HandFeedBuffer.ReadHands(buf, pool, hands);
        ApplyState(tracker.Update(hands, HandFeedBuffer.TimestampMs(buf), aspect, handMode, triggerMode));
    }
#endif

    public void FeedSyntheticHands(
        IReadOnlyList<HandObservation> syntheticHands,
        double timestampMs,
        float cameraAspect = 4f / 3f,
        TargetHandMode? handModeOverride = null,
        SliceTriggerMode? triggerModeOverride = null)
    {
        SyncTrackerSettings();
        Status = VisionStatus.Running;
        HandTrackerState st = tracker.Update(
            syntheticHands,
            timestampMs,
            cameraAspect,
            handModeOverride ?? defaultHandMode,
            triggerModeOverride ?? defaultTriggerMode);
        ApplyState(st);
        if (st.HasHand) NormalizedScreenPos = goalNormalizedPos;
    }

    public void ClearHandState()
    {
        HasHand = false;
        HasWrongHand = false;
        IsFist = false;
        FistScore = 0f;
        prevHasHand = false;
        lastTrackerState = new HandTrackerState { ActiveIndex = -1 };
    }

    private void ApplyState(HandTrackerState st)
    {
        lastTrackerState = st;
        HasWrongHand = st.HasWrongHand;
        FistScore = st.TriggerScore;
        HasHand = st.HasHand;
        IsFist = st.IsActive;

        if (st.HasHand)
        {
            goalNormalizedPos = st.FilteredNormalizedPos;
            if (!prevHasHand) NormalizedScreenPos = goalNormalizedPos;
            prevHasHand = true;
        }
        else
        {
            prevHasHand = false;
        }
    }
}
