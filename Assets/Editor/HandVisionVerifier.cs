using System;
using System.Collections.Generic;
using NinjaVision;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class HandVisionVerifier
{
    private const float Aspect = 4f / 3f;

    [MenuItem("Tools/Verify HandVision Core")]
    public static void VerifyFromMenu()
    {
        RunAllCoreAssertions();
        Debug.Log("[HandVisionVerifier] ALL HandVision precision checks PASSED.");
    }

    public static void VerifyAndExit()
    {
        try
        {
            RunAllCoreAssertions();
            VerifySceneCompileAndComponents();
            VerifyEndToEndGameScenePinchSlice();
            Debug.Log("[HandVisionVerifier] ALL HandVision precision + end-to-end GameScene checks PASSED.");
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            Debug.LogError("[HandVisionVerifier] FAILED: " + ex);
            EditorApplication.Exit(1);
        }
    }

    public static void RunAllCoreAssertions()
    {
        TestHandSelectionRightOnlyVsLeft();
        TestPinchDetectionAndZeroAimJump();
        TestVelocityKatanaAndFistSheath();
        TestFistAndHysteresis();
        TestComfortWorkspaceAndCalibration();
        Test8FpsTrackingGraceResilience();
        TestPoseFallbackWristAndNoFalseFist();
        TestHandednessContinuityLockOnRotatedFist();
        TestFeedBufferDecodeParity();
    }

    public static HandObservation MakeSyntheticHand(int side, Vector2 rawAnchorXY, bool pinch = false, bool fist = false)
    {
        var obs = new HandObservation
        {
            Side = side,
            Score = 0.96f,
        };

        float palmW = 0.08f;
        float palmH = 0.11f;
        Vector2 wrist = rawAnchorXY + new Vector2(0f, palmH * 0.65f);
        Vector2 m5 = rawAnchorXY + new Vector2(-palmW * 0.35f, -palmH * 0.05f);
        Vector2 m9 = rawAnchorXY + new Vector2(-palmW * 0.05f, -palmH * 0.12f);
        Vector2 m13 = rawAnchorXY + new Vector2(palmW * 0.25f, -palmH * 0.08f);
        Vector2 m17 = rawAnchorXY + new Vector2(palmW * 0.55f, 0.02f);

        SetLm(obs, 0, wrist, new Vector3(0f, 0.080f, 0f));
        SetLm(obs, 5, m5, new Vector3(-0.025f, 0.005f, 0f));
        SetLm(obs, 9, m9, new Vector3(-0.005f, 0.000f, 0f));
        SetLm(obs, 13, m13, new Vector3(0.015f, 0.005f, 0f));
        SetLm(obs, 17, m17, new Vector3(0.035f, 0.015f, 0f));

        // Thumb
        Vector3 wThumbTip = pinch ? new Vector3(-0.024f, -0.042f, -0.022f) : new Vector3(-0.070f, 0.005f, 0f);
        SetLm(obs, 1, rawAnchorXY + new Vector2(-palmW * 0.4f, palmH * 0.2f), new Vector3(-0.02f, 0.05f, 0f));
        SetLm(obs, 2, rawAnchorXY + new Vector2(-palmW * 0.65f, 0f), new Vector3(-0.04f, 0.03f, 0f));
        SetLm(obs, 3, rawAnchorXY + new Vector2(-palmW * 0.8f, -palmH * 0.15f), new Vector3(-0.055f, 0.01f, 0f));
        SetLm(obs, 4, rawAnchorXY + new Vector2(-palmW * 0.85f, -palmH * 0.25f), wThumbTip);

        int[][] fingerMeta =
        {
            new[] { 5, 6, 7, 8 },
            new[] { 9, 10, 11, 12 },
            new[] { 13, 14, 15, 16 },
            new[] { 17, 18, 19, 20 },
        };
        float[] xOffsets = { -0.025f, -0.005f, 0.015f, 0.035f };

        for (int f = 0; f < 4; f++)
        {
            Vector3 wMcp = obs.WorldLandmarks[fingerMeta[f][0]];
            Vector2 imgMcp = obs.Landmarks[fingerMeta[f][0]];

            if (pinch && f == 0)
            {
                // Index meets Thumb Tip cleanly (~1.4cm apart vs 8.0cm palmScale -> ratio ~0.175)
                SetLm(obs, 6, imgMcp + new Vector2(0f, -0.035f), new Vector3(-0.025f, -0.028f, -0.018f));
                SetLm(obs, 7, imgMcp + new Vector2(0f, -0.050f), new Vector3(-0.026f, -0.042f, -0.028f));
                SetLm(obs, 8, imgMcp + new Vector2(0f, -0.055f), new Vector3(-0.026f, -0.048f, -0.033f));
            }
            else if (!fist)
            {
                SetLm(obs, fingerMeta[f][1], imgMcp + new Vector2(0f, -0.05f), wMcp + new Vector3(0f, -0.032f, 0f));
                SetLm(obs, fingerMeta[f][2], imgMcp + new Vector2(0f, -0.085f), wMcp + new Vector3(0f, -0.055f, 0f));
                SetLm(obs, fingerMeta[f][3], imgMcp + new Vector2(0f, -0.115f), wMcp + new Vector3(0f, -0.075f, 0f));
            }
            else
            {
                float mx = xOffsets[f];
                SetLm(obs, fingerMeta[f][1], imgMcp + new Vector2(0f, -0.015f), new Vector3(mx, -0.018f, -0.025f));
                SetLm(obs, fingerMeta[f][2], imgMcp + new Vector2(0f, 0.025f), new Vector3(mx, 0.018f, -0.022f));
                SetLm(obs, fingerMeta[f][3], imgMcp + new Vector2(0f, 0.042f), new Vector3(mx, 0.032f, -0.010f));
            }
        }

        return obs;
    }

    private static void SetLm(HandObservation obs, int idx, Vector2 img, Vector3 world)
    {
        obs.Landmarks[idx] = new Vector3(img.x, img.y, 0f);
        obs.WorldLandmarks[idx] = world;
    }

    private static void TestHandSelectionRightOnlyVsLeft()
    {
        var tracker = new HandTracker();
        var list = new List<HandObservation> { MakeSyntheticHand(-1, new Vector2(0.5f, 0.5f), pinch: true) };

        HandTrackerState st = tracker.Update(list, 100.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(!st.HasHand, "Left hand alone must NOT activate RightOnly tracker.");
        Assert(st.HasWrongHand, "HasWrongHand should flag when only Left hand is present.");
        Assert(!st.IsActive, "Left hand pinch must NOT trigger IsActive in RightOnly mode.");

        list.Add(MakeSyntheticHand(1, new Vector2(0.4f, 0.5f), pinch: true));
        st = tracker.Update(list, 133.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(st.HasHand && st.ActiveIndex == 1, "Tracker must select the Right hand even when Left hand is index 0.");
        Assert(st.IsActive, "Right hand pinch should activate immediately.");
    }

    private static void TestPinchDetectionAndZeroAimJump()
    {
        var tracker = new HandTracker();
        var openHand = MakeSyntheticHand(1, new Vector2(0.50f, 0.50f), pinch: false);
        HandTrackerState openSt = tracker.Update(new[] { openHand }, 1000.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(openSt.HasHand && !openSt.IsActive && openSt.TriggerScore < 0.25f,
            $"Open hand must stay idle in Pinch mode (score={openSt.TriggerScore:F2}).");

        var pinchedHand = MakeSyntheticHand(1, new Vector2(0.50f, 0.50f), pinch: true);
        HandTrackerState pinchSt = tracker.Update(new[] { pinchedHand }, 1033.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(pinchSt.IsActive && pinchSt.TriggerScore >= 0.80f,
            $"Pinch must engage on frame 1 (score={pinchSt.TriggerScore:F2}).");

        float jump = Vector2.Distance(openSt.FilteredNormalizedPos, pinchSt.FilteredNormalizedPos);
        Assert(jump < 0.005f, $"Pinch click must NOT jump aim reticle (jump={jump:F4}).");

        // Sustained release (>= 40ms)
        tracker.Update(new[] { openHand }, 1050.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        HandTrackerState rel = tracker.Update(new[] { openHand }, 1100.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(!rel.IsActive, "Opening pinch must deactivate cleanly.");
    }

    private static void TestVelocityKatanaAndFistSheath()
    {
        var tracker = new HandTracker();
        // Steady open hand -> NOT active (aim only)
        double ts = 2000.0;
        for (int i = 0; i < 4; i++)
        {
            ts += 33.0;
            HandTrackerState still = tracker.Update(
                new[] { MakeSyntheticHand(1, new Vector2(0.50f, 0.50f), pinch: false, fist: false) },
                ts, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.VelocityKatana);
            if (i >= 2) Assert(!still.IsActive, "Stationary hand should aim without cutting in VelocityKatana mode.");
        }

        // Fast horizontal swipe -> activates Katana immediately!
        HandTrackerState swipe = default;
        for (int i = 1; i <= 4; i++)
        {
            ts += 25.0;
            swipe = tracker.Update(
                new[] { MakeSyntheticHand(1, new Vector2(0.50f - i * 0.06f, 0.50f), pinch: false, fist: false) },
                ts, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.VelocityKatana);
        }
        Assert(swipe.IsActive, "Fast swipe must activate VelocityKatana automatically.");

        // Moving quickly WHILE making a safety fist -> sheaths immediately!
        ts += 25.0;
        HandTrackerState sheathed = tracker.Update(
            new[] { MakeSyntheticHand(1, new Vector2(0.22f, 0.50f), pinch: false, fist: true) },
            ts, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.VelocityKatana);
        Assert(!sheathed.IsActive, "Fist must sheath VelocityKatana safely near bombs.");
    }

    private static void TestFistAndHysteresis()
    {
        var tracker = new HandTracker();
        var open = MakeSyntheticHand(1, new Vector2(0.5f, 0.5f), fist: false);
        var closed = MakeSyntheticHand(1, new Vector2(0.5f, 0.5f), fist: true);

        HandTrackerState st1 = tracker.Update(new[] { open }, 3000.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(!st1.IsActive, "Open hand must not trigger Fist.");

        HandTrackerState st2 = tracker.Update(new[] { closed }, 3033.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(st2.IsActive && st2.CurledFingers == 4, "Closed fist must engage immediately.");

        tracker.Update(new[] { open }, 3050.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        HandTrackerState st3 = tracker.Update(new[] { open }, 3100.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(!st3.IsActive, "Opening fingers must release Fist.");
    }

    private static void TestComfortWorkspaceAndCalibration()
    {
        var tracker = new HandTracker();
        // Default center = (0.58, 0.44), halfSpan = (0.26, 0.23)
        // Raw X = 0.19 -> Mirrored X = 0.81 (near right edge 0.58 + 0.26 = 0.84)
        var rightTop = MakeSyntheticHand(1, new Vector2(0.19f, 0.35f), pinch: false);
        HandTrackerState st = tracker.Update(new[] { rightTop }, 4000.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(st.FilteredNormalizedPos.x > 0.85f && st.FilteredNormalizedPos.y > 0.80f,
            $"Ergonomic box expected >0.85, >0.80, got {st.FilteredNormalizedPos}.");

        // Center calibration snaps user's exact anchor cleanly to (0.5, 0.5)
        var calTracker = new HandTracker();
        var centered = MakeSyntheticHand(1, new Vector2(0.35f, 0.65f), pinch: false);
        Vector3 anchor = 0.45f * centered.Landmarks[5] + 0.35f * centered.Landmarks[9] + 0.20f * centered.Landmarks[0];
        calTracker.CenterX = 1f - anchor.x;
        calTracker.CenterY = 1f - anchor.y;
        HandTrackerState calSt = calTracker.Update(new[] { centered }, 4200.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(Vector2.Distance(calSt.FilteredNormalizedPos, new Vector2(0.5f, 0.5f)) < 0.01f,
            $"Calibrated center must map directly to (0.5, 0.5), got {calSt.FilteredNormalizedPos}.");
    }

    private static void Test8FpsTrackingGraceResilience()
    {
        var tracker = new HandTracker();
        var pinched = MakeSyntheticHand(1, new Vector2(0.45f, 0.55f), pinch: true);
        HandTrackerState st1 = tracker.Update(new[] { pinched }, 6000.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(st1.HasHand && st1.IsActive, "Pinch should start cleanly.");

        // Simulate 180ms missed frame (< TrackingGraceMs=220ms) -> must NOT drop blade!
        HandTrackerState graceSt = tracker.Update(Array.Empty<HandObservation>(), 6180.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        Assert(graceSt.HasHand && graceSt.IsActive, "180ms gap must remain active within grace window.");
    }

    private static void TestPoseFallbackWristAndNoFalseFist()
    {
        var tracker = new HandTracker();

        // 1. Resting PoseFallback (stacked landmarks at wrist, no prior real fist) must NOT trigger false fist!
        var restingPose = new HandObservation { Side = 1, Score = 0.85f, IsPoseFallback = true };
        for (int i = 0; i < HandObservation.LandmarkCount; i++) restingPose.Landmarks[i] = new Vector3(0.42f, 0.56f, 0f);

        HandTrackerState restSt = tracker.Update(new[] { restingPose }, 7000.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(restSt.HasHand && !restSt.IsActive, "Resting PoseFallback must track wrist without triggering false fist!");

        // 2. Real Fist active -> then fast blurred PoseFallback moves wrist across screen within 200ms -> holds fist AND tracks motion!
        var realFist = MakeSyntheticHand(1, new Vector2(0.55f, 0.56f), fist: true);
        HandTrackerState fistSt = tracker.Update(new[] { realFist }, 7100.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(fistSt.HasHand && fistSt.IsActive, "Real fist must activate cleanly.");

        var movingPose = new HandObservation { Side = 1, Score = 0.88f, IsPoseFallback = true };
        for (int i = 0; i < HandObservation.LandmarkCount; i++) movingPose.Landmarks[i] = new Vector3(0.32f, 0.56f, 0f);
        HandTrackerState moveSt = tracker.Update(new[] { movingPose }, 7250.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(moveSt.HasHand && moveSt.IsActive, "PoseFallback within 300ms must preserve active fist mid-slash.");
        Assert(moveSt.FilteredNormalizedPos.x > fistSt.FilteredNormalizedPos.x + 0.15f, "PoseFallback must continuously move cursor along wrist path.");

        // 3. Prolonged PoseFallback (>300ms without real hand) releases active fist cleanly
        HandTrackerState expireSt = tracker.Update(new[] { movingPose }, 7500.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(expireSt.HasHand && !expireSt.IsActive, "Extended PoseFallback (>300ms) must release fist cleanly while keeping wrist lock.");
    }

    private static void TestHandednessContinuityLockOnRotatedFist()
    {
        var tracker = new HandTracker();
        var rightFist = MakeSyntheticHand(1, new Vector2(0.45f, 0.56f), fist: true);
        HandTrackerState st1 = tracker.Update(new[] { rightFist }, 8000.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(st1.HasHand && st1.IsActive, "Initial right fist should lock.");

        // Same hand rotates during slash so MediaPipe briefly flips handedness to Left (-1) nearby
        var flippedFist = MakeSyntheticHand(-1, new Vector2(0.43f, 0.56f), fist: true);
        HandTrackerState st2 = tracker.Update(new[] { flippedFist }, 8040.0, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Fist);
        Assert(st2.HasHand && st2.IsActive, "Spatial continuity lock must keep tracking rotated right fist despite brief handedness flip.");
    }

    private static void TestFeedBufferDecodeParity()
    {
        float[] buf = new float[HandFeedBuffer.Length];
        buf[HandFeedBuffer.Version] = HandFeedBuffer.BufferVersion;
        buf[HandFeedBuffer.Status] = HandFeedBuffer.StatusRunning;
        buf[HandFeedBuffer.Seq] = 42f;
        buf[HandFeedBuffer.Hands] = 1f;
        buf[HandFeedBuffer.TriggerMode] = 0f;

        int b = HandFeedBuffer.HandData;
        buf[b] = 1f;
        buf[b + 1] = 0.92f;
        int img9 = b + HandFeedBuffer.HandMeta + 9 * 3;
        buf[img9] = 0.35f;
        buf[img9 + 1] = 0.62f;
        int w8 = b + HandFeedBuffer.HandMeta + HandFeedBuffer.ImageFloats + 8 * 3;
        buf[w8] = -0.02f;
        buf[w8 + 1] = -0.04f;

        var pool = new[] { new HandObservation(), new HandObservation() };
        var list = new List<HandObservation>(2);
        int n = HandFeedBuffer.ReadHands(buf, pool, list);

        Assert(n == 1 && list.Count == 1, "Expected 1 decoded hand.");
        Assert(list[0].Side == 1 && Mathf.Approximately(list[0].Score, 0.92f), "Hand meta mismatch.");
        Assert(Mathf.Approximately(list[0].Landmarks[9].x, 0.35f), "Image landmark mismatch.");
        Assert(Mathf.Approximately(list[0].WorldLandmarks[8].y, -0.04f), "World landmark mismatch.");
    }

    private static void VerifySceneCompileAndComponents()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", OpenSceneMode.Single);
        Assert(scene.IsValid(), "Failed to open GameScene.unity.");
        Blade blade = UnityEngine.Object.FindFirstObjectByType<Blade>(FindObjectsInactive.Include);
        BladeSliceTracker tracker = UnityEngine.Object.FindFirstObjectByType<BladeSliceTracker>(FindObjectsInactive.Include);
        Assert(blade != null && tracker != null, "Blade or BladeSliceTracker missing from GameScene.");
    }

    private static void VerifyEndToEndGameScenePinchSlice()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity", OpenSceneMode.Single);
        Assert(scene.IsValid(), "Failed to reopen GameScene.unity.");

        Blade blade = UnityEngine.Object.FindFirstObjectByType<Blade>(FindObjectsInactive.Include);
        BladeSliceTracker sliceTracker = UnityEngine.Object.FindFirstObjectByType<BladeSliceTracker>(FindObjectsInactive.Include);
        Spawner spawner = UnityEngine.Object.FindFirstObjectByType<Spawner>(FindObjectsInactive.Include);
        Camera cam = Camera.main;
        Assert(blade != null && sliceTracker != null && spawner != null && cam != null, "Missing GameScene components.");

        GameObject hvGo = new GameObject("HandVisionInput_Test");
        HandVisionInput hv = hvGo.AddComponent<HandVisionInput>();

        InvokeMethod(sliceTracker, "Awake");
        InvokeMethod(blade, "Awake");
        InvokeMethod(hv, "Awake");
        InvokeMethod(hv, "Start");

        var fruitsField = typeof(Spawner).GetField("fruitPrefabs", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        GameObject[] prefabs = fruitsField?.GetValue(spawner) as GameObject[];
        Assert(prefabs != null && prefabs.Length > 0 && prefabs[0] != null, "Spawner fruitPrefabs[0] not found.");

        var spawnedCoins = new List<Fruit>();
        float[] xs = { -2.2f, -0.7f, 0.7f, 2.2f };
        for (int i = 0; i < xs.Length; i++)
        {
            GameObject coinGo = UnityEngine.Object.Instantiate(prefabs[0], new Vector3(xs[i], 0f, 0f), Quaternion.identity);
            Fruit fruit = coinGo.GetComponent<Fruit>();
            Assert(fruit != null, "Spawned prefab lacks Fruit component.");
            InvokeMethod(fruit, "Awake");
            spawnedCoins.Add(fruit);
        }
        Physics.SyncTransforms();

        // Phase 1: Open Right hand hovers across left side -> must NOT slice anything
        double ts = 5000.0;
        for (int i = 0; i < 3; i++)
        {
            ts += 16.0;
            hv.FeedSyntheticHands(new[] { MakeSyntheticHand(1, new Vector2(0.70f, 0.56f), pinch: false) }, ts, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
            TickFrame(hv, blade, sliceTracker);
        }
        Assert(hv.HasHand && !hv.IsFist && !blade.slicing, "Open hand should aim cleanly without activating Blade.");
        Assert(!spawnedCoins[0].IsSliced, "Open hand must not slice any coins.");

        // Phase 2: Pinch Right hand & sweep horizontally right across screen (raw x 0.70 -> 0.20 at neutral center Y=0.56)
        Vector3 prevBladeWorld = Vector3.zero;
        for (int step = 0; step <= 10; step++)
        {
            ts += 20.0;
            float rawX = Mathf.Lerp(0.70f, 0.20f, step / 10f);
            hv.FeedSyntheticHands(new[] { MakeSyntheticHand(1, new Vector2(rawX, 0.56f), pinch: true) }, ts, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
            TickFrame(hv, blade, sliceTracker);

            float camDist = Mathf.Abs(cam.transform.position.z);
            Vector3 handWorld = cam.ScreenToWorldPoint(new Vector3(hv.ScreenPosition.x, hv.ScreenPosition.y, camDist));
            handWorld.z = 0f;
            if (step == 0)
            {
                prevBladeWorld = handWorld;
            }
            else if (Time.deltaTime <= Mathf.Epsilon)
            {
                blade.SweepSliceSegment(prevBladeWorld, handWorld, handWorld - prevBladeWorld);
                blade.transform.position = handWorld;
                prevBladeWorld = handWorld;
            }
        }
        Assert(blade.slicing, "Blade must remain active while Right-hand pinch is held.");
        for (int i = 0; i < spawnedCoins.Count; i++)
        {
            Assert(spawnedCoins[i].IsSliced, $"Coin {i} at x={xs[i]} was missed by pinch sweep!");
        }
        var trackerCoinsField = typeof(BladeSliceTracker).GetField("currentSliceCoins", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var trackedCoins = trackerCoinsField?.GetValue(sliceTracker) as System.Collections.IList;
        Assert(trackedCoins != null && trackedCoins.Count == spawnedCoins.Count,
            $"BladeSliceTracker expected {spawnedCoins.Count} coins in pinch combo, got {trackedCoins?.Count}.");

        // Phase 3: Open hand cleanly >= 30ms -> must deactivate Blade cleanly
        for (int i = 0; i < 4; i++)
        {
            ts += 25.0;
            hv.FeedSyntheticHands(new[] { MakeSyntheticHand(1, new Vector2(0.24f, 0.50f), pinch: false) }, ts, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
            TickFrame(hv, blade, sliceTracker);
        }
        Assert(!blade.slicing, "Opening pinch must deactivate Blade cleanly.");

        // Phase 4: Left-hand pinch alone after tracking grace expires (> 320ms) -> ignored in RightOnly mode
        ts += 400.0;
        hv.FeedSyntheticHands(new[] { MakeSyntheticHand(-1, new Vector2(0.50f, 0.50f), pinch: true) }, ts, Aspect, TargetHandMode.RightOnly, SliceTriggerMode.Pinch);
        TickFrame(hv, blade, sliceTracker);
        Assert(!hv.HasHand && hv.HasWrongHand && !blade.slicing, "Left-hand pinch must never activate Blade in RightOnly mode.");

        for (int i = 0; i < spawnedCoins.Count; i++)
        {
            if (spawnedCoins[i] != null) UnityEngine.Object.DestroyImmediate(spawnedCoins[i].gameObject);
        }
        UnityEngine.Object.DestroyImmediate(hvGo);
        EditorSceneManager.OpenScene("Assets/Scenes/HomeScene.unity", OpenSceneMode.Single);
    }

    private static void TickFrame(HandVisionInput hv, Blade blade, BladeSliceTracker sliceTracker)
    {
        InvokeMethod(hv, "Update");
        InvokeMethod(sliceTracker, "Update");
        InvokeMethod(blade, "Update");
    }

    private static void InvokeMethod(object target, string methodName)
    {
        var m = target.GetType().GetMethod(methodName, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        m?.Invoke(target, null);
    }

    private static void Assert(bool cond, string message)
    {
        if (!cond) throw new Exception(message);
    }
}
