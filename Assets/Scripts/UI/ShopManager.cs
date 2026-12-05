using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ShopManager : MonoBehaviour
{
    [Serializable]
    public class SkinEntry
    {
        public string id;
        public string displayName;
        public int price = 500;
        public Sprite skinSprite;
        public Button cardButton;
        public TextMeshProUGUI priceOrStatusText;
    }

    [Header("Target Coin Button")]
    [SerializeField] private Image tapCoinImage;

    [Header("Skin Catalog")]
    [SerializeField] private List<SkinEntry> skins = new List<SkinEntry>();

    [Header("Confirm Purchase Modal")]
    [SerializeField] private GameObject buyConfirmModal;
    [SerializeField] private RawImage modalPreviewImage;
    [SerializeField] private TextMeshProUGUI modalMessageText;
    [SerializeField] private Button modalYesButton;
    [SerializeField] private Button modalCloseButton;

    [Header("Daily Boost & Lucky Dice")]
    [SerializeField] private Button dailyBoosterButton;
    [SerializeField] private TextMeshProUGUI dailyBoosterText;
    [SerializeField] private Button luckyDiceButton;
    [SerializeField] private TextMeshProUGUI luckyDiceText;
    [SerializeField] private TextMeshProUGUI shopFeedbackText;
    [SerializeField] private ClickCoinSystem clickCoinSystem;

    private const string EquippedSkinKey = "EquippedSkinId";
    private const string BoostDayKey = "DailyBoostDay";
    private const string BoostUsedKey = "DailyBoostUsed";
    private const string DiceDayKey = "LuckyDiceDay";
    private const string DiceUsedKey = "LuckyDiceUsed";
    private const int MaxDailyUses = 3;

    private SkinEntry pendingSkin;

    private void Start()
    {
        WireSkinButtons();
        WireModalButtons();
        WireBoosters();
        ApplyEquippedSkin();
        RefreshUI();
    }

    private void OnEnable()
    {
        RefreshUI();
    }

    private void WireSkinButtons()
    {
        for (int i = 0; i < skins.Count; i++)
        {
            SkinEntry entry = skins[i];
            if (entry == null || entry.cardButton == null) continue;

            entry.cardButton.onClick.RemoveAllListeners();
            SkinEntry captured = entry;
            entry.cardButton.onClick.AddListener(() => OnSkinClicked(captured));
        }
    }

    private void WireModalButtons()
    {
        if (modalYesButton != null)
        {
            modalYesButton.onClick.RemoveAllListeners();
            modalYesButton.onClick.AddListener(ConfirmPurchase);
        }

        if (modalCloseButton != null)
        {
            modalCloseButton.onClick.RemoveAllListeners();
            modalCloseButton.onClick.AddListener(CloseModal);
        }
    }

    private void WireBoosters()
    {
        if (dailyBoosterButton != null)
        {
            dailyBoosterButton.onClick.RemoveAllListeners();
            dailyBoosterButton.onClick.AddListener(UseDailyBooster);
        }

        if (luckyDiceButton != null)
        {
            luckyDiceButton.onClick.RemoveAllListeners();
            luckyDiceButton.onClick.AddListener(UseLuckyDice);
        }
    }

    private bool IsOwned(string skinId) => PlayerPrefs.GetInt($"ShopSkinOwned_{skinId}", 0) == 1;

    private void OnSkinClicked(SkinEntry entry)
    {
        if (entry == null) return;

        if (IsOwned(entry.id))
        {
            EquipSkin(entry);
            ShowFeedback($"Equipped {entry.displayName}!");
            RefreshUI();
            return;
        }

        pendingSkin = entry;
        if (buyConfirmModal != null)
        {
            if (modalPreviewImage != null && entry.skinSprite != null)
                modalPreviewImage.texture = entry.skinSprite.texture;

            if (modalMessageText != null)
                modalMessageText.text = $"Buy {entry.displayName} for {entry.price} coins?";

            foreach (CanvasGroup cg in buyConfirmModal.GetComponentsInChildren<CanvasGroup>(true))
                cg.alpha = 1f;

            buyConfirmModal.SetActive(true);
        }
        else
        {
            ConfirmPurchase();
        }
    }

    public void ConfirmPurchase()
    {
        if (pendingSkin == null)
        {
            CloseModal();
            return;
        }

        if (CoinManager.Instance == null)
        {
            ShowFeedback("CoinManager unavailable.");
            CloseModal();
            return;
        }

        if (IsOwned(pendingSkin.id) || CoinManager.Instance.SpendCoin(pendingSkin.price))
        {
            PlayerPrefs.SetInt($"ShopSkinOwned_{pendingSkin.id}", 1);
            PlayerPrefs.Save();
            EquipSkin(pendingSkin);
            ShowFeedback($"Unlocked & equipped {pendingSkin.displayName}!");
        }
        else
        {
            ShowFeedback("Not enough coins!");
        }

        pendingSkin = null;
        CloseModal();
        RefreshUI();
    }

    public void CloseModal()
    {
        pendingSkin = null;
        if (buyConfirmModal != null)
            buyConfirmModal.SetActive(false);
    }

    private void EquipSkin(SkinEntry entry)
    {
        if (entry == null) return;
        PlayerPrefs.SetString(EquippedSkinKey, entry.id);
        PlayerPrefs.Save();

        if (tapCoinImage != null && entry.skinSprite != null)
            tapCoinImage.sprite = entry.skinSprite;
    }

    private void ApplyEquippedSkin()
    {
        string equippedId = PlayerPrefs.GetString(EquippedSkinKey, string.Empty);
        if (string.IsNullOrEmpty(equippedId)) return;

        foreach (SkinEntry entry in skins)
        {
            if (entry != null && entry.id == equippedId && IsOwned(entry.id))
            {
                if (tapCoinImage != null && entry.skinSprite != null)
                    tapCoinImage.sprite = entry.skinSprite;
                break;
            }
        }
    }

    private int GetRemainingDailyUses(string dayKey, string countKey)
    {
        string today = DateTime.UtcNow.ToString("yyyyMMdd");
        if (PlayerPrefs.GetString(dayKey, string.Empty) != today)
        {
            PlayerPrefs.SetString(dayKey, today);
            PlayerPrefs.SetInt(countKey, 0);
            PlayerPrefs.Save();
        }
        int used = PlayerPrefs.GetInt(countKey, 0);
        return Mathf.Max(0, MaxDailyUses - used);
    }

    private void IncrementDailyUse(string dayKey, string countKey)
    {
        string today = DateTime.UtcNow.ToString("yyyyMMdd");
        PlayerPrefs.SetString(dayKey, today);
        int used = PlayerPrefs.GetInt(countKey, 0) + 1;
        PlayerPrefs.SetInt(countKey, used);
        PlayerPrefs.Save();
    }

    private void UseDailyBooster()
    {
        int rem = GetRemainingDailyUses(BoostDayKey, BoostUsedKey);
        if (rem <= 0)
        {
            ShowFeedback("No daily energy refills left today.");
            RefreshUI();
            return;
        }

        if (clickCoinSystem != null)
        {
            clickCoinSystem.RefillEnergyFromBoost();
        }

        IncrementDailyUse(BoostDayKey, BoostUsedKey);
        ShowFeedback("Energy refilled to 1500/1500!");
        RefreshUI();
    }

    private void UseLuckyDice()
    {
        int rem = GetRemainingDailyUses(DiceDayKey, DiceUsedKey);
        if (rem <= 0)
        {
            ShowFeedback("No Lucky Dice rolls left today.");
            RefreshUI();
            return;
        }

        int bonus = UnityEngine.Random.Range(1, 6) * 100;
        if (CoinManager.Instance != null)
            CoinManager.Instance.AddCoin(bonus);

        IncrementDailyUse(DiceDayKey, DiceUsedKey);
        ShowFeedback($"Lucky Dice rolled +{bonus} coins!");
        RefreshUI();
    }

    private void RefreshUI()
    {
        string equippedId = PlayerPrefs.GetString(EquippedSkinKey, string.Empty);

        foreach (SkinEntry entry in skins)
        {
            if (entry == null || entry.priceOrStatusText == null) continue;
            if (IsOwned(entry.id))
            {
                entry.priceOrStatusText.text = (entry.id == equippedId) ? "Equipped" : "Owned";
            }
            else
            {
                entry.priceOrStatusText.text = entry.price.ToString();
            }
        }

        int boostRem = GetRemainingDailyUses(BoostDayKey, BoostUsedKey);
        if (dailyBoosterText != null)
            dailyBoosterText.text = $"{boostRem}/{MaxDailyUses} Energy";
        if (dailyBoosterButton != null)
            dailyBoosterButton.interactable = boostRem > 0;

        int diceRem = GetRemainingDailyUses(DiceDayKey, DiceUsedKey);
        if (luckyDiceText != null)
            luckyDiceText.text = $"{diceRem}/{MaxDailyUses} Lucky Dice";
        if (luckyDiceButton != null)
            luckyDiceButton.interactable = diceRem > 0;
    }

    private void ShowFeedback(string msg)
    {
        if (shopFeedbackText != null)
            shopFeedbackText.text = msg;
    }
}
