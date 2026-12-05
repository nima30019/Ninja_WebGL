using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using System.Collections;

public class SceneTransitionManager : MonoBehaviour
{
    public static SceneTransitionManager Instance { get; private set; }

    [SerializeField] private CanvasGroup fadePanel;
    [SerializeField] private float fadeDuration = 1f;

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

        if (fadePanel == null)
        {
            Debug.LogError("FadePanel is not assigned in SceneTransitionManager!");
            return;
        }
        fadePanel.alpha = 0f;
    }

    public void TransitionToScene(int sceneIndex)
    {
        StartCoroutine(TransitionCoroutine(sceneIndex));
    }

    private IEnumerator TransitionCoroutine(int sceneIndex)
    {
        // Fade Out
        yield return StartCoroutine(Fade(1f));

        // Change scene
        string sceneName = SceneManager.GetSceneByBuildIndex(sceneIndex).name ?? $"Scene at index {sceneIndex}";
        Debug.Log($"Loading scene: {sceneName} (index {sceneIndex})");
        SceneManager.LoadScene(sceneIndex);

        // Wait for scene to load
        yield return new WaitUntil(() => SceneManager.GetActiveScene().buildIndex == sceneIndex);

        // Fade In
        yield return StartCoroutine(Fade(0f));
    }

    private IEnumerator Fade(float targetAlpha)
    {
        float elapsedTime = 0f;
        float startAlpha = fadePanel.alpha;

        while (elapsedTime < fadeDuration)
        {
            elapsedTime += Time.deltaTime;
            fadePanel.alpha = Mathf.Lerp(startAlpha, targetAlpha, elapsedTime / fadeDuration);
            yield return null;
        }
        fadePanel.alpha = targetAlpha;
    }
}