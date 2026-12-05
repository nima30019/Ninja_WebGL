using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public class LeaderboardManager : MonoBehaviour
{
    [SerializeField] private GameObject leaderboardEntryPrefab;
    [SerializeField] private Transform contentTransform;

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

    private void OnEnable()
    {
        DisplayLeaderboard();
    }

    public void DisplayLeaderboard()
    {
        if (leaderboardEntryPrefab == null || contentTransform == null)
        {
            return;
        }

        foreach (Transform child in contentTransform)
        {
            Destroy(child.gameObject);
        }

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

        List<PlayerData> sortedPlayers = dataList.players
            .OrderByDescending(player => player.score)
            .ToList();

        if (sortedPlayers.Count == 0)
        {
            GameObject emptyEntry = Instantiate(leaderboardEntryPrefab, contentTransform);
            Text emptyText = emptyEntry.GetComponentInChildren<Text>();
            if (emptyText != null)
            {
                emptyText.text = "No scores yet — play a round to claim #1!";
                emptyText.alignment = TextAnchor.MiddleCenter;
                emptyText.color = new Color(0.95f, 0.88f, 0.72f, 0.85f);
            }
            return;
        }

        for (int i = 0; i < sortedPlayers.Count; i++)
        {
            GameObject entry = Instantiate(leaderboardEntryPrefab, contentTransform);
            Text entryText = entry.GetComponentInChildren<Text>();
            if (entryText != null)
            {
                entryText.text = $"#{i + 1}   {sortedPlayers[i].name}   —   {sortedPlayers[i].score}";
                entryText.alignment = TextAnchor.MiddleLeft;
                entryText.color = i == 0
                    ? new Color(1f, 0.85f, 0.25f, 1f)
                    : (i == 1 ? new Color(0.88f, 0.90f, 0.95f, 1f)
                    : (i == 2 ? new Color(0.98f, 0.68f, 0.42f, 1f)
                    : new Color(1f, 0.96f, 0.88f, 1f)));
            }
        }
    }
}
