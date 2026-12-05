using System.Collections;
using UnityEngine;

[RequireComponent(typeof(CanvasGroup), typeof(AudioSource))]
public class FadeRewardUI : MonoBehaviour
{
    [Header("Fade Durations")]
    public float fadeInDuration = 0.3f;
    public float fadeOutDuration = 0.3f;

    [Header("Delay before Destroy")]
    public float destroyDelayAfterFadeOut = 2.2f;

    private float visibleDuration;
    private CanvasGroup canvasGroup;
    private AudioSource audioSource;

    private void Awake()
    {
        canvasGroup = GetComponent<CanvasGroup>();
        audioSource = GetComponent<AudioSource>();
    }

    private void OnEnable()
    {
        canvasGroup.alpha = 0f;

        if (audioSource.clip == null)
        {
            Debug.LogWarning("⚠️ AudioSource clip is null");
            visibleDuration = 0f;
        }
        else
        {
            float totalTime = audioSource.clip.length;
            visibleDuration = Mathf.Max(0f, totalTime - fadeInDuration - fadeOutDuration);
        }

        audioSource.Play();
        StartCoroutine(FadeSequence());
    }

    private IEnumerator FadeSequence()
    {
        float t = 0f;

        // Fade In
        while (t < fadeInDuration)
        {
            canvasGroup.alpha = Mathf.Lerp(0f, 1f, t / fadeInDuration);
            t += Time.deltaTime;
            yield return null;
        }
        canvasGroup.alpha = 1f;
        Debug.Log("Fade In complete");

        // Stay visible for visibleDuration
        yield return new WaitForSeconds(visibleDuration);

        // Fade Out
        t = 0f;
        while (t < fadeOutDuration)
        {
            canvasGroup.alpha = Mathf.Lerp(1f, 0f, t / fadeOutDuration);
            t += Time.deltaTime;
            yield return null;
        }
        canvasGroup.alpha = 0f;
        Debug.Log("Fade Out complete");

        // حالا تصویر کاملاً ناپیداست ولی گیم‌ابجکت هنوز فعاله

        // منتظر بمون قبل نابودی یا غیر فعال شدن
        if (destroyDelayAfterFadeOut > 0f)
        {
            Debug.Log($"Waiting {destroyDelayAfterFadeOut} seconds before destroying...");
            yield return new WaitForSeconds(destroyDelayAfterFadeOut);
        }

        // الان نابود یا غیر فعالش کن
        Debug.Log("Destroying GameObject now.");
        Destroy(gameObject);
        // یا اگر می‌خوای فقط غیرفعالش کنی به جای Destroy:
        // gameObject.SetActive(false);
    }
}
