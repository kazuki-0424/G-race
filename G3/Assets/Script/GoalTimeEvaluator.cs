using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// ゴールまでの時間を計測し、S・A・B・Cランクで評価するコンポーネント
/// </summary>
public class GoalTimeEvaluator : MonoBehaviour
{
    [Header("計測設定")]
    [Tooltip("開始時に自動でタイマーをスタートするか")]
    [SerializeField] private bool autoStart = true;

    [Header("ランク基準タイム（秒以内）")]
    [SerializeField] private float sRankTime = 30f;
    [SerializeField] private float aRankTime = 40f;
    [SerializeField] private float bRankTime = 50f;

    [Header("ランク文字色")]
    [SerializeField] private Color sRankColor = new Color(1f, 0.84f, 0f, 1f);
    [SerializeField] private Color aRankColor = new Color(1f, 0.35f, 0.35f, 1f);
    [SerializeField] private Color bRankColor = new Color(0.35f, 0.7f, 1f, 1f);
    [SerializeField] private Color cRankColor = Color.white;

    [Header("UI表示 - TextMeshPro（必要なものだけ設定）")]
    [SerializeField] private TMP_Text timerTextTMP;
    [SerializeField] private TMP_Text resultTimeTextTMP;
    [SerializeField] private TMP_Text rankTextTMP;

    [Header("UI表示 - Legacy Text（必要なものだけ設定）")]
    [SerializeField] private Text timerTextLegacy;
    [SerializeField] private Text resultTimeTextLegacy;
    [SerializeField] private Text rankTextLegacy;

    [Header("ゴール評価時イベント（任意）")]
    [SerializeField] private UnityEvent<string, float> onGoalEvaluated;

    private float elapsedTime = 0f;
    private bool isRunning = false;
    private bool hasEvaluated = false;
    private bool initialized = false;

    /// <summary>現在の経過時間（秒）</summary>
    public float ElapsedTime => elapsedTime;

    /// <summary>評価されたランク（未評価時は "-"）</summary>
    public string CurrentRank { get; private set; } = "-";

    /// <summary>計測中かどうか</summary>
    public bool IsRunning => isRunning;

    void Start()
    {
        if (!initialized)
        {
            ResetTimer();
        }
    }

    void Update()
    {
        if (!isRunning) return;

        elapsedTime += Time.deltaTime;
        UpdateTimerDisplay();
    }

    /// <summary>
    /// タイマーの計測を開始する
    /// </summary>
    public void StartTimer()
    {
        if (hasEvaluated) return;
        isRunning = true;
    }

    /// <summary>
    /// タイマーを停止し、ゴールタイムからランクを評価する
    /// </summary>
    /// <returns>評価ランク（"S", "A", "B", "C"）</returns>
    public string StopAndEvaluate()
    {
        if (hasEvaluated) return CurrentRank;

        isRunning = false;
        hasEvaluated = true;
        CurrentRank = EvaluateRank(elapsedTime);

        string formattedTime = FormatTime(elapsedTime);
        Color rankColor = GetRankColor(CurrentRank);

        UpdateTimerDisplay();
        SetText(resultTimeTextTMP, resultTimeTextLegacy, formattedTime);
        SetText(rankTextTMP, rankTextLegacy, CurrentRank, rankColor);

        Debug.Log($"ゴール！ タイム: {elapsedTime:F2}秒 ({formattedTime}) / ランク: {CurrentRank}");
        onGoalEvaluated?.Invoke(CurrentRank, elapsedTime);

        return CurrentRank;
    }

    /// <summary>
    /// タイマーと評価結果をリセットする
    /// </summary>
    public void ResetTimer()
    {
        initialized = true;
        elapsedTime = 0f;
        hasEvaluated = false;
        CurrentRank = "-";
        isRunning = autoStart;

        UpdateTimerDisplay();
        SetText(resultTimeTextTMP, resultTimeTextLegacy, string.Empty);
        SetText(rankTextTMP, rankTextLegacy, string.Empty);
    }

    /// <summary>
    /// 指定されたタイム（秒）からランクを判定する
    /// </summary>
    public string EvaluateRank(float time)
    {
        if (time <= sRankTime) return "S";
        if (time <= aRankTime) return "A";
        if (time <= bRankTime) return "B";
        return "C";
    }

    /// <summary>
    /// 秒数を "00:00.00" 形式の文字列に変換する
    /// </summary>
    public static string FormatTime(float time)
    {
        float clamped = Mathf.Max(0f, time);
        int minutes = Mathf.FloorToInt(clamped / 60f);
        float seconds = clamped % 60f;
        return $"{minutes:00}:{seconds:00.00}";
    }

    private void UpdateTimerDisplay()
    {
        SetText(timerTextTMP, timerTextLegacy, FormatTime(elapsedTime));
    }

    private Color GetRankColor(string rank)
    {
        switch (rank)
        {
            case "S": return sRankColor;
            case "A": return aRankColor;
            case "B": return bRankColor;
            default:  return cRankColor;
        }
    }

    private static void SetText(TMP_Text tmp, Text legacy, string value, Color? color = null)
    {
        if (tmp != null)
        {
            tmp.text = value;
            if (color.HasValue) tmp.color = color.Value;
        }

        if (legacy != null)
        {
            legacy.text = value;
            if (color.HasValue) legacy.color = color.Value;
        }
    }
}
