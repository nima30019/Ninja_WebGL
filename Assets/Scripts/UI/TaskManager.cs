using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class TaskManager : MonoBehaviour
{
    [Serializable]
    public class TaskEntry
    {
        public string taskId;
        public string title;
        public int rewardCoins = 5000;
        public Button taskButton;
        public TextMeshProUGUI titleText;
        public TextMeshProUGUI rewardText;
    }

    [SerializeField] private List<TaskEntry> tasks = new List<TaskEntry>();
    [SerializeField] private TextMeshProUGUI feedbackText;

    private void Start()
    {
        WireTasks();
        RefreshUI();
    }

    private void OnEnable()
    {
        RefreshUI();
    }

    private void WireTasks()
    {
        for (int i = 0; i < tasks.Count; i++)
        {
            TaskEntry entry = tasks[i];
            if (entry == null || entry.taskButton == null) continue;
            entry.taskButton.onClick.RemoveAllListeners();
            TaskEntry captured = entry;
            entry.taskButton.onClick.AddListener(() => ClaimTask(captured));
        }
    }

    private bool IsClaimed(string id) => PlayerPrefs.GetInt($"TaskClaimed_{id}", 0) == 1;

    private void ClaimTask(TaskEntry entry)
    {
        if (entry == null || IsClaimed(entry.taskId))
            return;

        if (CoinManager.Instance != null)
            CoinManager.Instance.AddCoin(entry.rewardCoins);

        PlayerPrefs.SetInt($"TaskClaimed_{entry.taskId}", 1);
        PlayerPrefs.Save();

        if (feedbackText != null)
            feedbackText.text = $"Claimed +{entry.rewardCoins} coins!";

        RefreshUI();
    }

    private void RefreshUI()
    {
        foreach (TaskEntry entry in tasks)
        {
            if (entry == null) continue;
            bool claimed = IsClaimed(entry.taskId);

            if (entry.titleText != null && !string.IsNullOrEmpty(entry.title))
                entry.titleText.text = entry.title;

            if (entry.rewardText != null)
                entry.rewardText.text = claimed ? "Claimed" : $"+{entry.rewardCoins}";

            if (entry.taskButton != null)
                entry.taskButton.interactable = !claimed;
        }
    }
}
