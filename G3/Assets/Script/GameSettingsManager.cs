using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 明るさと音量を保存し、すべてのシーンへ反映する管理役です。
/// 最初のシーンが開く前に自動で作られるため、Titleシーンへ置く必要はありません。
/// </summary>
public class GameSettingsManager : MonoBehaviour
{
    private const string BrightnessKey = "G-Race.Brightness";
    private const string VolumeKey = "G-Race.Volume";

    public const float MinBrightness = 0.5f;
    public const float MaxBrightness = 1.5f;
    public const float DefaultBrightness = 1f;
    public const float DefaultVolume = 1f;

    public static GameSettingsManager Instance { get; private set; }

    public float Brightness { get; private set; } = DefaultBrightness;
    public float Volume { get; private set; } = DefaultVolume;

    private Image brightnessOverlay;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void CreateBeforeFirstScene()
    {
        EnsureInstance();
    }

    public static GameSettingsManager EnsureInstance()
    {
        if (Instance != null)
        {
            return Instance;
        }

        GameObject managerObject = new GameObject("GameSettingsManager");
        return managerObject.AddComponent<GameSettingsManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        Brightness = Mathf.Clamp(
            PlayerPrefs.GetFloat(BrightnessKey, DefaultBrightness),
            MinBrightness,
            MaxBrightness);
        Volume = Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, DefaultVolume));

        CreateBrightnessOverlay();
        ApplySettings();
    }

    public void SetBrightness(float value)
    {
        Brightness = Mathf.Clamp(value, MinBrightness, MaxBrightness);
        ApplyBrightness();
        SaveSettings();
    }

    public void SetVolume(float value)
    {
        Volume = Mathf.Clamp01(value);
        ApplyVolume();
        SaveSettings();
    }

    public void ResetSettings()
    {
        Brightness = DefaultBrightness;
        Volume = DefaultVolume;
        ApplySettings();
        SaveSettings();
    }

    public void SaveSettings()
    {
        PlayerPrefs.SetFloat(BrightnessKey, Brightness);
        PlayerPrefs.SetFloat(VolumeKey, Volume);
        PlayerPrefs.Save();
    }

    private void ApplySettings()
    {
        ApplyBrightness();
        ApplyVolume();
    }

    private void ApplyBrightness()
    {
        if (brightnessOverlay == null)
        {
            return;
        }

        if (Brightness < 1f)
        {
            // 暗くするときは、黒い幕を少しだけ重ねます。
            float alpha = (1f - Brightness) * 0.75f;
            brightnessOverlay.color = new Color(0f, 0f, 0f, alpha);
            brightnessOverlay.gameObject.SetActive(alpha > 0.001f);
        }
        else if (Brightness > 1f)
        {
            // 明るくするときは、白い幕を少しだけ重ねます。
            float alpha = (Brightness - 1f) * 0.45f;
            brightnessOverlay.color = new Color(1f, 1f, 1f, alpha);
            brightnessOverlay.gameObject.SetActive(alpha > 0.001f);
        }
        else
        {
            brightnessOverlay.color = new Color(0f, 0f, 0f, 0f);
            brightnessOverlay.gameObject.SetActive(false);
        }
    }

    private void ApplyVolume()
    {
        // ゲーム全体の音量です。BGMもSEもまとめて変わります。
        AudioListener.volume = Volume;
    }

    private void CreateBrightnessOverlay()
    {
        GameObject canvasObject = new GameObject(
            "BrightnessOverlayCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32767;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject imageObject = new GameObject(
            "BrightnessOverlay",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        imageObject.transform.SetParent(canvasObject.transform, false);

        RectTransform rectTransform = imageObject.GetComponent<RectTransform>();
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;

        brightnessOverlay = imageObject.GetComponent<Image>();
        brightnessOverlay.raycastTarget = false;
        brightnessOverlay.color = new Color(0f, 0f, 0f, 0f);
    }

    private void OnApplicationQuit()
    {
        SaveSettings();
    }
}
