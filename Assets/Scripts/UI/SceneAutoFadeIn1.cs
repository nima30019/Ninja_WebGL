using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneAutoFadeIn1 : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private GameObject fadeRoot_Full_Panel;
    [SerializeField] private GameObject Task_Panel;
    [SerializeField] private GameObject Info_Panel;
    [SerializeField] private GameObject Buy_Panel;
    [SerializeField] private GameObject Boost_Panel;
    [SerializeField] private GameObject Friends_Panel;
    [SerializeField] private GameObject fadeRoot;
    [SerializeField] private float fadeDuration = 0.35f;

    [Header("Friends Bonus")]
    [SerializeField] private TextMeshProUGUI friendsStatusText;
    [SerializeField] private int inviteBonusCoins = 1000;

    [Header("Launch Countdown")]
    public GameObject countdownTextObject;
    public string sceneToLoad = "GameScene";

    private Coroutine activeCountdownCoroutine;
    private bool isCancelled;

    public void Earning_Start_Btn()
    {
        if (fadeRoot == null)
        {
            PlayNow_Btn();
            return;
        }

        SetAllAlpha(fadeRoot, 0f);
        fadeRoot.SetActive(true);
        AddCanvasGroups(fadeRoot);
        StartCoroutine(FadeIn(fadeRoot));
        StartCountdown(countdownTextObject, sceneToLoad);
    }

    public void Earning_Stop_Btn()
    {
        CancelCountdown();
        if (fadeRoot == null) return;
        AddCanvasGroups(fadeRoot);
        StartCoroutine(FadeOut(fadeRoot));
    }

    public void PlayNow_Btn()
    {
        CancelCountdown();
        SceneManager.LoadScene(sceneToLoad);
    }

    public void ClaimInviteBonus_Btn()
    {
        const string key = "InviteBonusClaimed";
        if (PlayerPrefs.GetInt(key, 0) == 1)
        {
            if (friendsStatusText != null)
                friendsStatusText.text = "Share link copied! Bonus already claimed.";
            return;
        }

        if (CoinManager.Instance != null)
            CoinManager.Instance.AddCoin(inviteBonusCoins);

        PlayerPrefs.SetInt(key, 1);
        PlayerPrefs.Save();

        if (friendsStatusText != null)
            friendsStatusText.text = $"Share bonus +{inviteBonusCoins} coins claimed!";
    }

    public void onclick_Task_Btn() => StartCoroutine(OpenPanel(Task_Panel));
    public void onclick_Task_Back_Btn() => StartCoroutine(ClosePanel(Task_Panel));

    public void onclick_Boost_Btn() => StartCoroutine(OpenPanel(Boost_Panel));
    public void onclick_Boost_Back_Btn() => StartCoroutine(ClosePanel(Boost_Panel));

    public void onclick_Info_Btn() => StartCoroutine(OpenPanel(Info_Panel));
    public void onclick_Info_Back_Btn() => StartCoroutine(ClosePanel(Info_Panel));

    public void onclick_Friends_Btn() => StartCoroutine(OpenPanel(Friends_Panel));
    public void onclick_Friends_Back_Btn() => StartCoroutine(ClosePanel(Friends_Panel));

    public void Buy_Start_Btn()
    {
        if (Buy_Panel == null) return;
        SetAllAlpha(Buy_Panel, 0f);
        Buy_Panel.SetActive(true);
        AddCanvasGroups(Buy_Panel);
        StartCoroutine(FadeIn(Buy_Panel));
    }

    public void yes_Btn() => CloseBuyPanel();
    public void Buy_Stop_Btn() => CloseBuyPanel();

    private void CloseBuyPanel()
    {
        if (Buy_Panel == null) return;
        AddCanvasGroups(Buy_Panel);
        StartCoroutine(FadeOut(Buy_Panel));
    }

    private IEnumerator OpenPanel(GameObject targetPanel)
    {
        if (targetPanel == null) yield break;
        if (fadeRoot_Full_Panel != null)
        {
            yield return StartCoroutine(FadeOut(fadeRoot_Full_Panel));
        }

        SetAllAlpha(targetPanel, 0f);
        targetPanel.SetActive(true);
        AddCanvasGroups(targetPanel);
        yield return StartCoroutine(FadeIn(targetPanel));
    }

    private IEnumerator ClosePanel(GameObject sourcePanel)
    {
        if (sourcePanel != null)
        {
            yield return StartCoroutine(FadeOut(sourcePanel));
        }

        if (fadeRoot_Full_Panel != null)
        {
            SetAllAlpha(fadeRoot_Full_Panel, 0f);
            fadeRoot_Full_Panel.SetActive(true);
            AddCanvasGroups(fadeRoot_Full_Panel);
            yield return StartCoroutine(FadeIn(fadeRoot_Full_Panel));
        }
    }

    private void AddCanvasGroups(GameObject root)
    {
        if (root == null) return;
        if (root.GetComponent<CanvasGroup>() == null)
        {
            root.AddComponent<CanvasGroup>();
        }
    }

    private void SetAllAlpha(GameObject root, float alpha)
    {
        if (root == null) return;
        AddCanvasGroups(root);
        foreach (CanvasGroup cg in root.GetComponentsInChildren<CanvasGroup>(true))
        {
            if (cg != null) cg.alpha = alpha;
        }
    }

    private IEnumerator FadeIn(GameObject root)
    {
        if (root == null) yield break;
        CanvasGroup cg = root.GetComponent<CanvasGroup>();
        if (cg == null) cg = root.AddComponent<CanvasGroup>();

        foreach (CanvasGroup childCg in root.GetComponentsInChildren<CanvasGroup>(true))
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

    public IEnumerator FadeOut(GameObject root)
    {
        if (root == null) yield break;
        CanvasGroup cg = root.GetComponent<CanvasGroup>();
        if (cg == null) cg = root.AddComponent<CanvasGroup>();

        float elapsedTime = 0f;
        while (elapsedTime < fadeDuration)
        {
            cg.alpha = Mathf.Lerp(1f, 0f, elapsedTime / fadeDuration);
            elapsedTime += Time.deltaTime;
            yield return null;
        }

        cg.alpha = 0f;
        root.SetActive(false);
    }

    public void StartCountdown(GameObject textObject, string sceneName)
    {
        if (activeCountdownCoroutine != null)
        {
            StopCoroutine(activeCountdownCoroutine);
        }

        isCancelled = false;
        activeCountdownCoroutine = StartCoroutine(CountdownAndLoad(textObject, sceneName));
    }

    private IEnumerator CountdownAndLoad(GameObject textObject, string sceneName)
    {
        if (textObject == null)
        {
            SceneManager.LoadScene(sceneName);
            yield break;
        }

        TextMeshProUGUI countdownText = textObject.GetComponent<TextMeshProUGUI>();
        if (countdownText == null)
        {
            Debug.LogError("Countdown GameObject does not have a TextMeshProUGUI component.");
            yield break;
        }

        textObject.SetActive(true);

        for (int i = 10; i >= 1; i--)
        {
            if (isCancelled)
                yield break;

            countdownText.text = i.ToString();
            yield return new WaitForSeconds(1f);
        }

        if (!isCancelled)
        {
            if (fadeRoot_Full_Panel != null)
            {
                yield return StartCoroutine(FadeOut(fadeRoot_Full_Panel));
            }
            SceneManager.LoadScene(sceneName);
        }
    }

    public void CancelCountdown()
    {
        if (activeCountdownCoroutine != null)
        {
            StopCoroutine(activeCountdownCoroutine);
            activeCountdownCoroutine = null;
        }

        isCancelled = true;
        if (countdownTextObject != null)
        {
            countdownTextObject.SetActive(false);
        }
    }
}
