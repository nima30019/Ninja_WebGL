using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class EndGameManager : MonoBehaviour
{
    [SerializeField] private Text scoreText;
    [SerializeField] private InputField nameInput;
    [SerializeField] private InputField phoneInput;
    [SerializeField] private Button submitButton;
    [SerializeField] private Button restartButton;
    [SerializeField] private Button playAgainButton;
    [SerializeField] private Text messageText;
    [SerializeField] private string homeSceneName = "HomeScene";
    [SerializeField] private string gameSceneName = "GameScene";

    private const string PLAYER_DATA_KEY = "PlayerData";

    [System.Serializable]
    private class PlayerData
    {
        public string name;
        public string phone;
        public int score;
    }

    [System.Serializable]
    private class PlayerDataList
    {
        public List<PlayerData> players = new List<PlayerData>();
    }

    private void Start()
    {
        if (scoreText != null)
        {
            int scoreVal = GameManager.Instance != null ? GameManager.Instance.CurrentScore : 0;
            scoreText.text = $"{scoreVal}";
        }

        if (messageText != null)
            messageText.text = "";

        if (submitButton != null)
        {
            submitButton.onClick.RemoveListener(OnSubmitButtonClicked);
            submitButton.onClick.AddListener(OnSubmitButtonClicked);
        }

        if (restartButton != null)
        {
            restartButton.onClick.RemoveListener(OnRestartButtonClicked);
            restartButton.onClick.AddListener(OnRestartButtonClicked);
        }

        if (playAgainButton != null)
        {
            playAgainButton.onClick.RemoveListener(OnPlayAgainClicked);
            playAgainButton.onClick.AddListener(OnPlayAgainClicked);
        }
    }

    private void OnSubmitButtonClicked()
    {
        if (nameInput == null || phoneInput == null)
        {
            DisplayMessage("Input fields are not assigned!");
            return;
        }

        string playerName = nameInput.text.Trim();
        string phone = phoneInput.text.Trim();

        if (string.IsNullOrEmpty(playerName) || string.IsNullOrEmpty(phone))
        {
            DisplayMessage("Please enter both name and phone number!");
            return;
        }

        int currentScore = GameManager.Instance != null ? GameManager.Instance.CurrentScore : 0;

        if (SavePlayerData(playerName, phone, currentScore))
        {
            DisplayMessage("Score saved to Leaderboard!");
            nameInput.text = "";
            phoneInput.text = "";
        }
        else
        {
            DisplayMessage("Phone number already exists!");
        }
    }

    private bool SavePlayerData(string playerName, string phone, int score)
    {
        PlayerDataList dataList = new PlayerDataList();

        if (PlayerPrefs.HasKey(PLAYER_DATA_KEY))
        {
            string json = PlayerPrefs.GetString(PLAYER_DATA_KEY);
            if (!string.IsNullOrEmpty(json))
            {
                PlayerDataList loaded = JsonUtility.FromJson<PlayerDataList>(json);
                if (loaded != null && loaded.players != null)
                    dataList = loaded;
            }
        }

        foreach (PlayerData player in dataList.players)
        {
            if (player.phone == phone)
            {
                return false;
            }
        }

        dataList.players.Add(new PlayerData { name = playerName, phone = phone, score = score });

        string newJson = JsonUtility.ToJson(dataList, true);
        PlayerPrefs.SetString(PLAYER_DATA_KEY, newJson);
        PlayerPrefs.Save();
        return true;
    }

    public void OnRestartButtonClicked()
    {
        SceneManager.LoadScene(homeSceneName);
    }

    public void OnPlayAgainClicked()
    {
        SceneManager.LoadScene(gameSceneName);
    }

    private void DisplayMessage(string message)
    {
        if (messageText != null)
        {
            messageText.text = message;
            StopAllCoroutines();
            StartCoroutine(ClearMessageAfterDelay(3f));
        }
        else
        {
            Debug.Log(message);
        }
    }

    private IEnumerator ClearMessageAfterDelay(float delay)
    {
        yield return new WaitForSeconds(delay);
        if (messageText != null)
        {
            messageText.text = "";
        }
    }
}
