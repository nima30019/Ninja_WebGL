using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class FadeUIManager : MonoBehaviour
{
    [SerializeField] private GameObject panel1;
    [SerializeField] private GameObject panel2;
    [SerializeField] private float fadeDuration = 0.35f;
    [SerializeField] private string gameSceneName = "GameScene";

    private void Start()
    {
        if (panel1 == null || panel2 == null) return;
        panel2.SetActive(false);
        SetAlpha(panel1, 1f);
        panel1.SetActive(true);
    }

    public void SwitchToPanel2()
    {
        if (panel1 == null || panel2 == null) return;
        AddCanvasGroup(panel1);
        AddCanvasGroup(panel2);
        StopAllCoroutines();
        StartCoroutine(FadeOut(panel1, () =>
        {
            panel1.SetActive(false);
            LeaderboardManager lb = FindFirstObjectByType<LeaderboardManager>(FindObjectsInactive.Include);
            lb?.DisplayLeaderboard();
            StartCoroutine(FadeIn(panel2));
        }));
    }

    public void Start_Btn()
    {
        if (panel1 == null)
        {
            SceneManager.LoadScene(gameSceneName);
            return;
        }

        AddCanvasGroup(panel1);
        StopAllCoroutines();
        StartCoroutine(FadeOut(panel1, () =>
        {
            SceneManager.LoadScene(gameSceneName);
        }));
    }

    public void SwitchToPanel1()
    {
        if (panel1 == null || panel2 == null) return;
        AddCanvasGroup(panel1);
        AddCanvasGroup(panel2);
        StopAllCoroutines();
        StartCoroutine(FadeOut(panel2, () =>
        {
            panel2.SetActive(false);
            StartCoroutine(FadeIn(panel1));
        }));
    }

    private void AddCanvasGroup(GameObject panel)
    {
        if (panel == null) return;
        if (panel.GetComponent<CanvasGroup>() == null)
        {
            panel.AddComponent<CanvasGroup>();
        }
    }

    private void SetAlpha(GameObject panel, float alpha)
    {
        if (panel == null) return;
        AddCanvasGroup(panel);
        foreach (CanvasGroup cg in panel.GetComponentsInChildren<CanvasGroup>(true))
        {
            if (cg != null) cg.alpha = alpha;
        }
    }

    private IEnumerator FadeOut(GameObject panel, System.Action onComplete)
    {
        CanvasGroup cg = panel.GetComponent<CanvasGroup>();
        if (cg == null) cg = panel.AddComponent<CanvasGroup>();
        float elapsedTime = 0f;

        while (elapsedTime < fadeDuration)
        {
            cg.alpha = Mathf.Lerp(1f, 0f, elapsedTime / fadeDuration);
            elapsedTime += Time.deltaTime;
            yield return null;
        }

        cg.alpha = 0f;
        onComplete?.Invoke();
    }

    private IEnumerator FadeIn(GameObject panel)
    {
        SetAlpha(panel, 0f);
        panel.SetActive(true);
        CanvasGroup cg = panel.GetComponent<CanvasGroup>();
        if (cg == null) cg = panel.AddComponent<CanvasGroup>();

        // Ensure child CanvasGroups stay visible while parent fades
        foreach (CanvasGroup childCg in panel.GetComponentsInChildren<CanvasGroup>(true))
        {
            if (childCg != null && childCg != cg)
                childCg.alpha = 1f;
        }

        float elapsedTime = 0f;
        while (elapsedTime < fadeDuration)
        {
            cg.alpha = Mathf.Lerp(0f, 1f, elapsedTime / fadeDuration);
            elapsedTime += Time.deltaTime;
            yield return null;
        }

        cg.alpha = 1f;
    }
}
