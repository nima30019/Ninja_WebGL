using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class BladeSliceTracker : MonoBehaviour
{
    public static BladeSliceTracker Instance { get; private set; }

    [Header("Reward")]
    public GameObject rewardPrefab;
    public Transform[] spawnPoints;
    public int requiredCoins = 3;

    private readonly List<GameObject> currentSliceCoins = new List<GameObject>();
    private bool slicing;
    private int rewardsGivenInCurrentSlice;
    private bool isProcessingTriggers;
    private Coroutine finalizeCoroutine;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        bool pressed = Input.GetMouseButtonDown(0);
        bool released = Input.GetMouseButtonUp(0);
        if (Input.touchCount > 0)
        {
            Touch t = Input.GetTouch(0);
            if (t.phase == TouchPhase.Began) pressed = true;
            else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled) released = true;
        }

        HandVisionInput vision = HandVisionInput.Instance;
        if (vision != null)
        {
            if (vision.FistDown) pressed = true;
            if (vision.FistUp) released = true;
        }

        if (pressed)
        {
            if (finalizeCoroutine != null)
            {
                StopCoroutine(finalizeCoroutine);
                finalizeCoroutine = null;
            }

            slicing = true;
            isProcessingTriggers = true;
            currentSliceCoins.Clear();
            rewardsGivenInCurrentSlice = 0;
        }
        else if (released && slicing)
        {
            slicing = false;
            finalizeCoroutine = StartCoroutine(FinalizeSlice());
        }
    }

    public void RegisterSlicedCoin(GameObject coinObj)
    {
        if (coinObj == null || !isProcessingTriggers)
            return;

        if (!coinObj.CompareTag("Coin") && !coinObj.CompareTag("Fruit"))
            return;

        if (currentSliceCoins.Contains(coinObj))
            return;

        currentSliceCoins.Add(coinObj);
        CheckForReward();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!slicing || !isProcessingTriggers || other == null)
            return;

        if (!other.gameObject.activeInHierarchy)
            return;

        RegisterSlicedCoin(other.gameObject);
    }

    private void CheckForReward()
    {
        int coinsNotRewarded = currentSliceCoins.Count - (rewardsGivenInCurrentSlice * requiredCoins);
        if (coinsNotRewarded >= requiredCoins)
        {
            SpawnReward();
        }
    }

    private IEnumerator FinalizeSlice()
    {
        yield return new WaitForSeconds(0.15f);
        isProcessingTriggers = false;

        int coinsNotRewarded = currentSliceCoins.Count - (rewardsGivenInCurrentSlice * requiredCoins);
        if (coinsNotRewarded >= requiredCoins)
        {
            SpawnReward();
        }

        currentSliceCoins.Clear();
        finalizeCoroutine = null;
    }

    private void SpawnReward()
    {
        if (rewardPrefab == null || spawnPoints == null || spawnPoints.Length == 0)
            return;

        int index = Random.Range(0, spawnPoints.Length);
        Transform spawnPoint = spawnPoints[index];
        if (spawnPoint != null)
        {
            Instantiate(rewardPrefab, spawnPoint.position, spawnPoint.rotation);
            rewardsGivenInCurrentSlice++;
        }
    }
}
