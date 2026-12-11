using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameSceneManager : MonoBehaviour
{
    [SerializeField] private string NextSceneName = "Title";

    [Header("リザルト遷移・暗転設定")]
    [SerializeField] private string resultSceneName = "Result";
    [Tooltip("GoalUI表示後、暗転を開始するまでの待機時間（秒）")]
    [SerializeField] private float delayBeforeFade = 1.5f;
    [Tooltip("暗転（フェードアウト）にかける時間（秒）")]
    [SerializeField] private float fadeDuration = 1.5f;
    [SerializeField] private Color fadeColor = Color.black;
    [Tooltip("暗転用のUI Image（未設定時は実行時に自動生成）")]
    [SerializeField] private Image fadeImage;

    private bool isTransitioning = false;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    public void BackTitle()
    {
        SceneManager.LoadScene(NextSceneName);
    }

    /// <summary>
    /// 少し待機したあとゆっくり暗転し、Resultシーンへ移行する
    /// </summary>
    public void TransitionToResult()
    {
        if (isTransitioning) return;
        isTransitioning = true;
        StartCoroutine(FadeAndLoadResultRoutine());
    }

    private IEnumerator FadeAndLoadResultRoutine()
    {
        if (delayBeforeFade > 0f)
        {
            yield return new WaitForSecondsRealtime(delayBeforeFade);
        }

        if (fadeImage == null)
        {
            fadeImage = CreateFallbackFadeImage();
        }

        fadeImage.gameObject.SetActive(true);
        Color color = fadeColor;
        color.a = 0f;
        fadeImage.color = color;
        fadeImage.raycastTarget = true;

        if (fadeDuration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / fadeDuration);
                color.a = t;
                fadeImage.color = color;
                yield return null;
            }
        }

        color.a = 1f;
        fadeImage.color = color;

        SceneManager.LoadScene(resultSceneName);
    }

    private Image CreateFallbackFadeImage()
    {
        GameObject canvasObj = new GameObject("FadeCanvas");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;
        canvasObj.AddComponent<CanvasScaler>();
        canvasObj.AddComponent<GraphicRaycaster>();

        GameObject imageObj = new GameObject("FadeImage");
        imageObj.transform.SetParent(canvasObj.transform, false);

        Image image = imageObj.AddComponent<Image>();
        RectTransform rect = image.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        return image;
    }
}
