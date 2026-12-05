using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ShopItem : MonoBehaviour
{
    [SerializeField] private string itemId = "ice_skin";
    [SerializeField] private int itemPrice = 500;
    [SerializeField] private Button targetButton;
    [SerializeField] private Sprite newSpriteAfterBuy;
    [SerializeField] private TextMeshProUGUI feedbackText;

    private bool itemBought;

    private string PrefsKey => $"ShopItemBought_{itemId}";

    private void Start()
    {
        itemBought = PlayerPrefs.GetInt(PrefsKey, 0) == 1;
        if (itemBought)
        {
            ApplyPurchasedSprite();
        }
    }

    public void TryBuyItem()
    {
        if (itemBought)
        {
            ShowFeedback("Already purchased!");
            return;
        }

        if (CoinManager.Instance == null)
        {
            Debug.LogError("CoinManager.Instance is null!");
            return;
        }

        if (CoinManager.Instance.SpendCoin(itemPrice))
        {
            itemBought = true;
            PlayerPrefs.SetInt(PrefsKey, 1);
            PlayerPrefs.Save();

            ApplyPurchasedSprite();
            ShowFeedback("Purchase successful!");
        }
        else
        {
            ShowFeedback("Not enough coins!");
        }
    }

    private void ApplyPurchasedSprite()
    {
        if (targetButton != null && targetButton.image != null && newSpriteAfterBuy != null)
        {
            targetButton.image.sprite = newSpriteAfterBuy;
        }
    }

    private void ShowFeedback(string msg)
    {
        if (feedbackText != null)
            feedbackText.text = msg;
    }
}
