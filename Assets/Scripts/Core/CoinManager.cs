using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CoinManager : MonoBehaviour
{
    public static CoinManager Instance { get; private set; }

    [Header("Auto-populated Coin Texts")]
    [HideInInspector]
    public List<TextMeshProUGUI> coinTexts = new List<TextMeshProUGUI>();

    private const string CoinPrefsKey = "Coin";
    private int coin;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        coin = PlayerPrefs.GetInt(CoinPrefsKey, 0);
        SceneManager.sceneLoaded += OnSceneLoaded;

        StartCoroutine(DelayedRefreshUI());
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Instance = null;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StartCoroutine(DelayedRefreshUI());
    }

    private IEnumerator DelayedRefreshUI()
    {
        yield return null;
        RefreshUIReferences();
        UpdateUI();
    }

    private void RefreshUIReferences()
    {
        coinTexts.Clear();
        TextMeshProUGUI[] allTexts = FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (TextMeshProUGUI tmp in allTexts)
        {
            if (tmp != null && tmp.CompareTag("CoinText"))
            {
                coinTexts.Add(tmp);
            }
        }
    }

    public int GetCoin() => coin;

    public void AddCoin(int amount)
    {
        if (amount <= 0) return;
        coin += amount;
        Save();
        UpdateUI();
    }

    public bool SpendCoin(int amount)
    {
        if (amount < 0 || coin < amount)
        {
            return false;
        }

        coin -= amount;
        Save();
        UpdateUI();
        return true;
    }

    private void Save()
    {
        PlayerPrefs.SetInt(CoinPrefsKey, coin);
        PlayerPrefs.Save();
    }

    public void UpdateUI()
    {
        for (int i = coinTexts.Count - 1; i >= 0; i--)
        {
            if (coinTexts[i] == null)
            {
                coinTexts.RemoveAt(i);
                continue;
            }
            coinTexts[i].text = coin.ToString();
        }
    }

    public void RegisterCoinText(TextMeshProUGUI txt)
    {
        if (txt == null) return;
        if (!coinTexts.Contains(txt))
        {
            coinTexts.Add(txt);
            txt.text = coin.ToString();
        }
    }
}
