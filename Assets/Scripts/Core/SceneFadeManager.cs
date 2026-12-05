using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;

public class SceneFadeManager : MonoBehaviour
{
    public static SceneFadeManager Instance { get; private set; }

    [SerializeField] private float fadeDuration = 1f;
    private GameObject fadePanel;
    private CanvasGroup canvasGroup;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Debug.Log($"SceneFadeManager initialized in scene: {SceneManager.GetActiveScene().name}");
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        UpdateFadePanel();
    }

    public void FadeToScene(int sceneIndex)
    {
        if (fadePanel == null || canvasGroup == null)
        {
            Debug.LogError($"Cannot fade: FadePanel or CanvasGroup is missing in scene {SceneManager.GetActiveScene().name}. Loading scene {sceneIndex} directly.");
            SceneManager.LoadScene(sceneIndex);
            return;
        }
        Debug.Log($"Calling FadeToScene({sceneIndex})");
        StartCoroutine(FadeAndSwitchScene(sceneIndex));
    }

    private IEnumerator FadeAndSwitchScene(int sceneIndex)
    {
        yield return StartCoroutine(FadeOut());

        string sceneName = SceneManager.GetSceneByBuildIndex(sceneIndex).name ?? $"Scene at index {sceneIndex}";
        Debug.Log($"Loading scene: {sceneName} (index {sceneIndex})");
        SceneManager.LoadScene(sceneIndex);

        yield return new WaitUntil(() => SceneManager.GetActiveScene().buildIndex == sceneIndex);

        UpdateFadePanel();

        if (fadePanel == null || canvasGroup == null)
        {
            Debug.LogError($"FadePanel not found or CanvasGroup missing in new scene: {SceneManager.GetActiveScene().name}. Skipping FadeIn.");
            yield break;
        }

        yield return StartCoroutine(FadeIn());
    }

    private void UpdateFadePanel()
    {
        fadePanel = GameObject.Find("FadePanel");
        if (fadePanel != null)
        {
            Debug.Log($"FadePanel found in scene: {SceneManager.GetActiveScene().name}");

            Image panelImage = fadePanel.GetComponent<Image>();
            if (panelImage != null)
            {
                panelImage.color = Color.white;
            }
            else
            {
                Debug.LogError($"FadePanel in scene {SceneManager.GetActiveScene().name} is missing Image component! Adding one.");
                panelImage = fadePanel.AddComponent<Image>();
                panelImage.color = Color.white;
            }

            canvasGroup = fadePanel.GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                Debug.LogError($"FadePanel in scene {SceneManager.GetActiveScene().name} is missing CanvasGroup component! Adding one.");
                canvasGroup = fadePanel.AddComponent<CanvasGroup>();
            }
            canvasGroup.alpha = 0f;
            fadePanel.SetActive(true);
        }
        else
        {
            Debug.LogError($"FadePanel not found in scene: {SceneManager.GetActiveScene().name}. Please ensure a GameObject named 'FadePanel' exists.");
        }
    }

    private IEnumerator FadeOut()
    {
        if (canvasGroup == null)
        {
            Debug.LogError("FadeOut skipped: CanvasGroup is null.");
            yield break;
        }
        Debug.Log("Starting FadeOut");
        float elapsedTime = 0f;
        canvasGroup.alpha = 0f;
        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.deltaTime;
            canvasGroup.alpha = Mathf.Lerp(0f, 1f, elapsedTime / fadeDuration);
            yield return null;
        }
        canvasGroup.alpha = 1f;
    }

    private IEnumerator FadeIn()
    {
        if (canvasGroup == null)
        {
            Debug.LogError("FadeIn skipped: CanvasGroup is null.");
            yield break;
        }
        Debug.Log("Starting FadeIn");
        float elapsedTime = 0f;
        canvasGroup.alpha = 1f;
        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.deltaTime;
            canvasGroup.alpha = Mathf.Lerp(1f, 0f, elapsedTime / fadeDuration);
            yield return null;
        }
        canvasGroup.alpha = 0f;
    }
}