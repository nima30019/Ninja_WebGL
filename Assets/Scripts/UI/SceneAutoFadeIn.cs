using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneAutoFadeIn : MonoBehaviour
{
    [SerializeField] private GameObject fadeRoot;
    [SerializeField] private float fadeDuration = 1f;
    [SerializeField] private string homeSceneName = "HomeScene";

    private void Start()
    {
        if (fadeRoot == null) return;
        AddCanvasGroups(fadeRoot);
        SetAllAlpha(fadeRoot, 0f);
        StartCoroutine(FadeIn(fadeRoot));
    }

    private void AddCanvasGroups(GameObject root)
    {
        if (root == null) return;
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.GetComponent<CanvasGroup>() == null)
            {
                child.gameObject.AddComponent<CanvasGroup>();
            }
        }
    }

    private void SetAllAlpha(GameObject root, float alpha)
    {
        if (root == null) return;
        foreach (CanvasGroup cg in root.GetComponentsInChildren<CanvasGroup>(true))
        {
            cg.alpha = alpha;
        }
    }

    private IEnumerator FadeIn(GameObject root)
    {
        if (root == null) yield break;
        CanvasGroup[] canvasGroups = root.GetComponentsInChildren<CanvasGroup>(true);
        float elapsedTime = 0f;

        while (elapsedTime < fadeDuration)
        {
            float alpha = Mathf.Lerp(0f, 1f, elapsedTime / fadeDuration);
            foreach (CanvasGroup cg in canvasGroups)
            {
                if (cg != null) cg.alpha = alpha;
            }
            elapsedTime += Time.deltaTime;
            yield return null;
        }

        foreach (CanvasGroup cg in canvasGroups)
        {
            if (cg != null) cg.alpha = 1f;
        }
    }

    public IEnumerator FadeOut(GameObject root, string sceneName)
    {
        if (root != null)
        {
            CanvasGroup[] canvasGroups = root.GetComponentsInChildren<CanvasGroup>(true);
            float elapsedTime = 0f;

            while (elapsedTime < fadeDuration)
            {
                float alpha = Mathf.Lerp(1f, 0f, elapsedTime / fadeDuration);
                foreach (CanvasGroup cg in canvasGroups)
                {
                    if (cg != null) cg.alpha = alpha;
                }
                elapsedTime += Time.deltaTime;
                yield return null;
            }

            foreach (CanvasGroup cg in canvasGroups)
            {
                if (cg != null) cg.alpha = 0f;
            }
        }

        SceneManager.LoadScene(sceneName);
    }

    public void back_Btn()
    {
        StartCoroutine(FadeOut(fadeRoot, homeSceneName));
    }
}
