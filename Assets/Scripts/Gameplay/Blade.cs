using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class Blade : MonoBehaviour
{
    public float sliceForce = 5f;
    public float minSliceVelocity = 0.02f;

    [SerializeField] private AudioClip[] swipeSounds;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private float minSwipeDistance = 50f;
    [SerializeField] private float minSoundInterval = 0.2f;
    [SerializeField] private float sliceRadius = 0.7f;
    [SerializeField] private float handSliceRadius = 1.0f;
    [SerializeField] private float sweepDepthHalfExtent = 6f;

    private Camera mainCamera;
    private Collider sliceCollider;
    private Rigidbody sliceRigidbody;
    private TrailRenderer sliceTrail;

    private Vector2 lastSoundScreenPos;
    private float nextSoundTime;
    private bool pointerOverUIOnPress;

    public Vector3 direction { get; private set; }
    public Vector3 lastValidDirection { get; private set; } = Vector3.right;
    public bool slicing { get; private set; }

    private void Awake()
    {
        mainCamera = Camera.main;
        sliceCollider = GetComponent<Collider>();
        sliceTrail = GetComponentInChildren<TrailRenderer>();

        if (sliceCollider is SphereCollider sc && sc.radius < sliceRadius)
        {
            sc.radius = sliceRadius;
        }
        if (sliceCollider != null)
        {
            sliceCollider.isTrigger = true;
        }

        sliceRigidbody = GetComponent<Rigidbody>();
        if (sliceRigidbody == null)
        {
            sliceRigidbody = gameObject.AddComponent<Rigidbody>();
        }
        sliceRigidbody.isKinematic = true;
        sliceRigidbody.useGravity = false;

        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
            }
        }

        audioSource.playOnAwake = false;
        audioSource.volume = 1f;
    }

    private void OnEnable()
    {
        if (mainCamera == null)
            mainCamera = Camera.main;
        StopSlice();
    }

    private void OnDisable()
    {
        StopSlice();
    }

    private void Update()
    {
        if (mainCamera == null)
        {
            mainCamera = Camera.main;
            if (mainCamera == null) return;
        }

        if (TryGetPointerInput(out Vector2 screenPos, out bool pressed, out bool held, out bool released, out int pointerId))
        {
            if (pressed)
            {
                pointerOverUIOnPress = IsPointerOverUI(screenPos, pointerId);
                if (!pointerOverUIOnPress)
                {
                    StartSlice(screenPos);
                }
            }
            else if (released)
            {
                pointerOverUIOnPress = false;
                StopSlice();
            }
            else if (held && slicing)
            {
                ContinueSlice(screenPos);
            }
        }
        else if (slicing)
        {
            StopSlice();
        }
    }

    private static bool TryGetPointerInput(out Vector2 screenPos, out bool down, out bool held, out bool up, out int pointerId)
    {
        if (Input.touchCount > 0)
        {
            Touch t = Input.GetTouch(0);
            screenPos = t.position;
            pointerId = t.fingerId;
            down = t.phase == TouchPhase.Began;
            up = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
            held = t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary;
            return true;
        }

        screenPos = Input.mousePosition;
        pointerId = -1;
        down = Input.GetMouseButtonDown(0);
        held = Input.GetMouseButton(0);
        up = Input.GetMouseButtonUp(0);
        if (down || held || up)
            return true;

        HandVisionInput vision = HandVisionInput.Instance;
        if (vision != null)
        {
            screenPos = vision.ScreenPosition;
            pointerId = -2;
            down = vision.FistDown;
            held = vision.HasHand && vision.IsFist;
            up = vision.FistUp;
            if (down || held || up)
                return true;
        }
        return false;
    }

    private static readonly List<RaycastResult> uiRaycastResults = new List<RaycastResult>();

    private static bool IsPointerOverUI(Vector2 screenPos, int pointerId)
    {
        if (EventSystem.current == null)
            return false;

        PointerEventData eventData = new PointerEventData(EventSystem.current)
        {
            position = screenPos
        };
        uiRaycastResults.Clear();
        EventSystem.current.RaycastAll(eventData, uiRaycastResults);

        for (int i = 0; i < uiRaycastResults.Count; i++)
        {
            GameObject go = uiRaycastResults[i].gameObject;
            if (go != null && go.GetComponentInParent<Selectable>() != null)
                return true;
        }
        return false;
    }

    private Vector3 ScreenToWorldPlane(Vector2 screenPos)
    {
        float camDist = Mathf.Abs(mainCamera.transform.position.z);
        Vector3 world = mainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, camDist));
        world.z = 0f;
        return world;
    }

    private void StartSlice(Vector2 screenPos)
    {
        Vector3 position = ScreenToWorldPlane(screenPos);
        transform.position = position;

        slicing = true;
        if (sliceCollider != null)
            sliceCollider.enabled = true;

        if (sliceTrail != null)
        {
            sliceTrail.enabled = true;
            sliceTrail.Clear();
        }

        lastSoundScreenPos = screenPos;
        nextSoundTime = 0f;

        SweepSliceSegment(position, position, lastValidDirection);
        PlayRandomSwipeSound();
    }

    private void StopSlice()
    {
        slicing = false;
        if (sliceCollider != null)
            sliceCollider.enabled = false;

        if (sliceTrail != null)
            sliceTrail.enabled = false;
    }

    private void ContinueSlice(Vector2 screenPos)
    {
        if (Time.deltaTime <= Mathf.Epsilon)
            return;

        Vector3 prevPosition = transform.position;
        Vector3 newPosition = ScreenToWorldPlane(screenPos);
        direction = newPosition - prevPosition;

        float dist = direction.magnitude;
        float velocity = dist / Time.deltaTime;

        if (sliceCollider != null)
            sliceCollider.enabled = true;

        if (dist > 0.005f)
        {
            lastValidDirection = direction;

            if (velocity >= minSliceVelocity)
            {
                SweepSliceSegment(prevPosition, newPosition, lastValidDirection);

                if (Time.time >= nextSoundTime && swipeSounds != null && swipeSounds.Length > 0)
                {
                    float screenDist = Vector2.Distance(screenPos, lastSoundScreenPos);
                    if (screenDist >= minSwipeDistance)
                    {
                        PlayRandomSwipeSound();
                        lastSoundScreenPos = screenPos;
                        nextSoundTime = Time.time + minSoundInterval;
                    }
                }
            }
        }
        else
        {
            SweepSliceSegment(newPosition, newPosition, lastValidDirection);
        }

        transform.position = newPosition;
    }

    /// <summary>
    /// Sweeps a continuous Z-spanning capsule from startWorld to endWorld so fast mouse/touch swipes never tunnel over coins or bombs.
    /// </summary>
    public int SweepSliceSegment(Vector3 startWorld, Vector3 endWorld, Vector3 sliceDir)
    {
        startWorld.z = 0f;
        endWorld.z = 0f;
        Vector3 segment = endWorld - startWorld;
        float segLength = segment.magnitude;
        Vector3 effectiveDir = segLength > 0.001f ? segment : (sliceDir.sqrMagnitude > 0.0001f ? sliceDir : Vector3.right);

        int hitsCount = 0;
        HandVisionInput hv = HandVisionInput.Instance;
        bool useHandRadius = hv != null && hv.HasHand && hv.IsFist && !Input.GetMouseButton(0) && Input.touchCount == 0;
        float effectiveRadius = useHandRadius ? Mathf.Max(sliceRadius, handSliceRadius) : sliceRadius;

        Vector3 backOffset = new Vector3(0f, 0f, -sweepDepthHalfExtent);
        Vector3 fwdOffset = new Vector3(0f, 0f, sweepDepthHalfExtent);

        // 1. Check objects currently overlapping the blade end point
        Collider[] endOverlaps = Physics.OverlapCapsule(
            endWorld + backOffset,
            endWorld + fwdOffset,
            effectiveRadius,
            ~0,
            QueryTriggerInteraction.Collide);

        for (int i = 0; i < endOverlaps.Length; i++)
        {
            if (ProcessColliderHit(endOverlaps[i], effectiveDir))
                hitsCount++;
        }

        // 2. Sweep entire path between startWorld and endWorld to eliminate fast-swipe tunneling
        if (segLength > 0.001f)
        {
            RaycastHit[] sweptHits = Physics.CapsuleCastAll(
                startWorld + backOffset,
                startWorld + fwdOffset,
                effectiveRadius,
                segment / segLength,
                segLength,
                ~0,
                QueryTriggerInteraction.Collide);

            for (int i = 0; i < sweptHits.Length; i++)
            {
                if (ProcessColliderHit(sweptHits[i].collider, effectiveDir))
                    hitsCount++;
            }
        }

        return hitsCount;
    }

    private bool ProcessColliderHit(Collider col, Vector3 sliceDir)
    {
        if (col == null || col == sliceCollider)
            return false;

        Fruit fruit = col.GetComponentInParent<Fruit>();
        if (fruit != null && !fruit.IsSliced)
        {
            fruit.TrySlice(sliceDir, sliceForce);
            return true;
        }

        Bomb bomb = col.GetComponentInParent<Bomb>();
        if (bomb != null && !bomb.IsExploded)
        {
            bomb.TryExplode();
            return true;
        }

        return false;
    }

    private void PlayRandomSwipeSound()
    {
        if (swipeSounds == null || swipeSounds.Length == 0 || audioSource == null)
            return;

        int index = Random.Range(0, swipeSounds.Length);
        if (swipeSounds[index] != null)
        {
            audioSource.PlayOneShot(swipeSounds[index]);
        }
    }
}
