using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    [Header("Scene Names")]
    [SerializeField] private string gameSceneName = "GameScene";
    [SerializeField] private string endGameSceneName = "EndGameScene";

    [Header("UI")]
    [SerializeField] private TextMeshProUGUI timerText;
    [SerializeField] private TextMeshProUGUI scoreText;
    [SerializeField] private TextMeshProUGUI sessionCoinText;

    [Header("Timer Settings")]
    [SerializeField] private float totalTime = 90f;

    [Header("Fade & Gameplay References")]
    public GameObject disable_Blade;
    public GameObject fadePanel;
    public float fadeDuration = 1.5f;

    private float timeRemaining;
    private bool isTimerRunning;
    private bool isGameEnded;
    private int score;
    private int sessionCoins;
    private Spawner activeSpawner;

    public int CurrentScore => score;
    public int SessionCoins => sessionCoins;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        SceneManager.sceneLoaded += OnSceneLoaded;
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
        if (scene.name == gameSceneName)
        {
            ResolveSceneReferences();
            ResetGameState();
        }
        else
        {
            StopAllCoroutines();
            isTimerRunning = false;
        }
    }

    private void ResolveSceneReferences()
    {
        TextMeshProUGUI foundTimer = GameObject.Find("TimerText")?.GetComponent<TextMeshProUGUI>();
        if (foundTimer != null) timerText = foundTimer;

        TextMeshProUGUI foundScore = GameObject.Find("ScoreText")?.GetComponent<TextMeshProUGUI>();
        if (foundScore != null) scoreText = foundScore;

        TextMeshProUGUI foundCoin = GameObject.Find("SessionCoinText")?.GetComponent<TextMeshProUGUI>();
        if (foundCoin != null) sessionCoinText = foundCoin;

        GameObject foundCanvas = GameObject.Find("GameHUDCanvas") ?? GameObject.Find("Canvas");
        if (foundCanvas != null) fadePanel = foundCanvas;

        GameObject foundBlade = GameObject.Find("Blade");
        if (foundBlade != null) disable_Blade = foundBlade;

        activeSpawner = FindFirstObjectByType<Spawner>();
    }

    private void ResetGameState()
    {
        timeRemaining = totalTime;
        isTimerRunning = true;
        isGameEnded = false;
        score = 0;
        sessionCoins = 0;

        if (disable_Blade != null)
            disable_Blade.SetActive(true);

        if (activeSpawner != null)
            activeSpawner.enabled = true;

        UpdateScoreDisplay();
        UpdateTimerDisplay();
        UpdateSessionCoinDisplay();

        StopAllCoroutines();
        StartCoroutine(TimerCoroutine());
    }

    private IEnumerator TimerCoroutine()
    {
        while (isTimerRunning && timeRemaining > 0f)
        {
            timeRemaining -= Time.deltaTime;
            if (timeRemaining <= 0f)
            {
                timeRemaining = 0f;
                UpdateTimerDisplay();
                isTimerRunning = false;
                OnTimerEnd();
                yield break;
            }

            UpdateTimerDisplay();
            yield return null;
        }
    }

    private void UpdateTimerDisplay()
    {
        if (timerText != null)
        {
            int seconds = Mathf.CeilToInt(timeRemaining);
            timerText.text = seconds.ToString();
        }
    }

    private void UpdateScoreDisplay()
    {
        if (scoreText != null)
        {
            scoreText.text = $"Score: {score}";
        }
    }

    private void UpdateSessionCoinDisplay()
    {
        if (sessionCoinText != null)
        {
            sessionCoinText.text = $"+{sessionCoins}";
        }
    }

    public void IncreaseScore(int points)
    {
        if (isGameEnded) return;
        score += points;
        UpdateScoreDisplay();
    }

    public void AddSessionCoin(int amount)
    {
        if (isGameEnded) return;
        sessionCoins += amount;
        UpdateSessionCoinDisplay();
    }

    public void health_finished()
    {
        TriggerEndGame();
    }

    private void OnTimerEnd()
    {
        TriggerEndGame();
    }

    public void Explode()
    {
        TriggerEndGame();
    }

    private void TriggerEndGame()
    {
        if (isGameEnded) return;
        isGameEnded = true;
        isTimerRunning = false;

        if (disable_Blade != null)
            disable_Blade.SetActive(false);

        if (activeSpawner != null)
            activeSpawner.StopSpawning();

        StartCoroutine(HandleEndGame());
    }

    private IEnumerator HandleEndGame()
    {
        if (CoinManager.Instance != null && sessionCoins > 0)
        {
            CoinManager.Instance.AddCoin(sessionCoins);
        }

        yield return StartCoroutine(FadeOutCoroutine(fadePanel));

        if (!string.IsNullOrEmpty(endGameSceneName))
        {
            SceneManager.LoadScene(endGameSceneName);
        }
        else if (SceneTransitionManager.Instance != null)
        {
            SceneTransitionManager.Instance.TransitionToScene(2);
        }
        else
        {
            SceneManager.LoadScene(0);
        }
    }

    private IEnumerator FadeOutCoroutine(GameObject root)
    {
        if (root == null) yield break;

        CanvasGroup[] canvasGroups = root.GetComponentsInChildren<CanvasGroup>(true);
        if (canvasGroups.Length == 0)
        {
            CanvasGroup cg = root.AddComponent<CanvasGroup>();
            canvasGroups = new[] { cg };
        }

        float elapsedTime = 0f;
        while (elapsedTime < fadeDuration)
        {
            float alpha = Mathf.Lerp(1f, 0f, elapsedTime / fadeDuration);
            foreach (CanvasGroup cg in canvasGroups)
            {
                if (cg != null)
                    cg.alpha = alpha;
            }

            elapsedTime += Time.deltaTime;
            yield return null;
        }

        foreach (CanvasGroup cg in canvasGroups)
        {
            if (cg != null)
                cg.alpha = 0f;
        }
    }
}
