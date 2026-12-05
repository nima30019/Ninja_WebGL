using System;
using System.Collections;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ClickCoinSystem : MonoBehaviour
{
    [Header("UI")]
    public TextMeshProUGUI energyText;
    public TextMeshProUGUI timerText;
    public Button coinButton;
    public GameObject floatingTextPrefab;
    public Canvas canvas;

    [Header("Settings")]
    public int clickValue = 1;
    public int maxEnergy = 1500;
    public float rechargeDuration = 600f;

    private const string EnergyKey = "Energy";
    private const string RechargeUtcTicksKey = "RechargeStartUtcTicks";

    private int energy;
    private long rechargeStartUtcTicks = -1;
    private Vector3 baseCoinScale = Vector3.one;
    private Coroutine punchCoroutine;

    private void Start()
    {
        energy = PlayerPrefs.GetInt(EnergyKey, maxEnergy);
        energy = Mathf.Clamp(energy, 0, maxEnergy);

        string savedTicks = PlayerPrefs.GetString(RechargeUtcTicksKey, string.Empty);
        if (!long.TryParse(savedTicks, NumberStyles.Integer, CultureInfo.InvariantCulture, out rechargeStartUtcTicks))
        {
            rechargeStartUtcTicks = -1;
        }

        if (energy <= 0)
        {
            if (rechargeStartUtcTicks > 0)
            {
                if (GetElapsedRechargeSeconds() >= rechargeDuration)
                {
                    RefillEnergy();
                }
            }
            else
            {
                rechargeStartUtcTicks = DateTime.UtcNow.Ticks;
                PlayerPrefs.SetString(RechargeUtcTicksKey, rechargeStartUtcTicks.ToString(CultureInfo.InvariantCulture));
                PlayerPrefs.Save();
            }
        }

        if (coinButton != null)
        {
            baseCoinScale = coinButton.transform.localScale;
            coinButton.onClick.RemoveListener(OnClick);
            coinButton.onClick.AddListener(OnClick);
        }

        UpdateEnergyUI();
        UpdateTimerUI();
    }

    private void Update()
    {
        if (energy <= 0 && rechargeStartUtcTicks > 0)
        {
            if (GetElapsedRechargeSeconds() >= rechargeDuration)
            {
                RefillEnergy();
                UpdateEnergyUI();
            }
            UpdateTimerUI();
        }
    }

    public void RefillEnergyFromBoost()
    {
        RefillEnergy();
        UpdateEnergyUI();
        UpdateTimerUI();
    }

    private double GetElapsedRechargeSeconds()
    {
        if (rechargeStartUtcTicks <= 0) return 0d;
        return (DateTime.UtcNow - new DateTime(rechargeStartUtcTicks, DateTimeKind.Utc)).TotalSeconds;
    }

    private void RefillEnergy()
    {
        energy = maxEnergy;
        rechargeStartUtcTicks = -1;
        PlayerPrefs.SetInt(EnergyKey, energy);
        PlayerPrefs.DeleteKey(RechargeUtcTicksKey);
        PlayerPrefs.Save();
    }

    private void OnClick()
    {
        if (energy < clickValue)
            return;

        if (CoinManager.Instance != null)
            CoinManager.Instance.AddCoin(clickValue);

        energy = Mathf.Max(0, energy - clickValue);
        PlayerPrefs.SetInt(EnergyKey, energy);

        if (energy <= 0 && rechargeStartUtcTicks <= 0)
        {
            rechargeStartUtcTicks = DateTime.UtcNow.Ticks;
            PlayerPrefs.SetString(RechargeUtcTicksKey, rechargeStartUtcTicks.ToString(CultureInfo.InvariantCulture));
        }

        PlayerPrefs.Save();

        UpdateEnergyUI();
        UpdateTimerUI();
        ShowFloatingText();
        TriggerPunch();
    }

    private void TriggerPunch()
    {
        if (coinButton == null) return;
        if (punchCoroutine != null) StopCoroutine(punchCoroutine);
        punchCoroutine = StartCoroutine(PunchScale());
    }

    private IEnumerator PunchScale()
    {
        Transform t = coinButton.transform;
        t.localScale = baseCoinScale * 0.94f;
        float elapsed = 0f;
        while (elapsed < 0.08f)
        {
            elapsed += Time.deltaTime;
            t.localScale = Vector3.Lerp(baseCoinScale * 0.94f, baseCoinScale, elapsed / 0.08f);
            yield return null;
        }
        t.localScale = baseCoinScale;
        punchCoroutine = null;
    }

    private void UpdateEnergyUI()
    {
        if (energyText != null)
        {
            energyText.text = $"{energy}/{maxEnergy}";
            energyText.enabled = true;
        }

        if (coinButton != null)
            coinButton.interactable = energy >= clickValue;
    }

    private void UpdateTimerUI()
    {
        if (timerText == null)
            return;

        if (energy > 0)
        {
            timerText.text = string.Empty;
            return;
        }

        float timeLeft = Mathf.Max(0f, rechargeDuration - (float)GetElapsedRechargeSeconds());
        int minutes = Mathf.FloorToInt(timeLeft / 60f);
        int seconds = Mathf.FloorToInt(timeLeft % 60f);
        timerText.text = $"{minutes:00}:{seconds:00}";
    }

    private void ShowFloatingText()
    {
        if (floatingTextPrefab == null || canvas == null)
            return;

        Camera uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvas.GetComponent<RectTransform>(),
                Input.mousePosition,
                uiCam,
                out Vector2 localPoint))
        {
            GameObject floatingText = Instantiate(floatingTextPrefab, canvas.transform);
            RectTransform rect = floatingText.GetComponent<RectTransform>();
            if (rect != null)
                rect.anchoredPosition = localPoint;

            TextMeshProUGUI tmp = floatingText.GetComponent<TextMeshProUGUI>();
            if (tmp != null)
            {
                tmp.text = $"+{clickValue}";
                tmp.color = Color.white;
                StartCoroutine(FadeOutAndMoveUp(floatingText));
            }
            else
            {
                Destroy(floatingText);
            }
        }
    }

    private IEnumerator FadeOutAndMoveUp(GameObject obj)
    {
        float duration = 1f;
        float elapsed = 0f;

        RectTransform rect = obj.GetComponent<RectTransform>();
        TextMeshProUGUI tmp = obj.GetComponent<TextMeshProUGUI>();

        Vector2 startPos = rect != null ? rect.anchoredPosition : Vector2.zero;
        Vector2 targetPos = startPos + new Vector2(0f, 100f);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);

            if (rect != null)
                rect.anchoredPosition = Vector2.Lerp(startPos, targetPos, t);

            if (tmp != null)
                tmp.alpha = Mathf.Lerp(1f, 0f, t);

            yield return null;
        }

        if (obj != null)
            Destroy(obj);
    }
}
