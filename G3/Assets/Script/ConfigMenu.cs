using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Configシーンのスライダーとボタンを動かします。
/// </summary>
public class ConfigMenu : MonoBehaviour
{
    [Header("明るさ")]
    [SerializeField] private Slider brightnessSlider;
    [SerializeField] private TMP_Text brightnessValueText;

    [Header("音量")]
    [SerializeField] private Slider volumeSlider;
    [SerializeField] private TMP_Text volumeValueText;

    [Header("戻るシーン")]
    [SerializeField] private string returnSceneName = "Title";

    private GameSettingsManager settings;

    private void Start()
    {
        settings = GameSettingsManager.EnsureInstance();

        if (brightnessSlider != null)
        {
            brightnessSlider.minValue = GameSettingsManager.MinBrightness;
            brightnessSlider.maxValue = GameSettingsManager.MaxBrightness;
            brightnessSlider.SetValueWithoutNotify(settings.Brightness);
            brightnessSlider.onValueChanged.AddListener(OnBrightnessChanged);
        }

        if (volumeSlider != null)
        {
            volumeSlider.minValue = 0f;
            volumeSlider.maxValue = 1f;
            volumeSlider.SetValueWithoutNotify(settings.Volume);
            volumeSlider.onValueChanged.AddListener(OnVolumeChanged);
        }

        UpdateValueTexts();
    }

    public void OnBrightnessChanged(float value)
    {
        settings.SetBrightness(value);
        UpdateValueTexts();
    }

    public void OnVolumeChanged(float value)
    {
        settings.SetVolume(value);
        UpdateValueTexts();
    }

    public void ResetSettings()
    {
        settings.ResetSettings();

        if (brightnessSlider != null)
        {
            brightnessSlider.SetValueWithoutNotify(settings.Brightness);
        }

        if (volumeSlider != null)
        {
            volumeSlider.SetValueWithoutNotify(settings.Volume);
        }

        UpdateValueTexts();
    }

    public void BackToTitle()
    {
        settings.SaveSettings();
        SceneManager.LoadScene(returnSceneName);
    }

    private void UpdateValueTexts()
    {
        if (brightnessValueText != null)
        {
            brightnessValueText.text = Mathf.RoundToInt(settings.Brightness * 100f) + "%";
        }

        if (volumeValueText != null)
        {
            volumeValueText.text = Mathf.RoundToInt(settings.Volume * 100f) + "%";
        }
    }
}
