using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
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

    [Header("リザルトシーン表示設定")]
    [Tooltip("リザルトタイム・ランクを表示するシーン名")]
    [SerializeField] private string resultSceneName = "Result";
    [Tooltip("Resultシーンで参照が未設定のときに自動検索するタイム表示オブジェクト名")]
    [SerializeField] private string resultTimeObjectName = "ResultTimeText";
    [Tooltip("Resultシーンで参照が未設定のときに自動検索するランク表示オブジェクト名")]
    [SerializeField] private string rankObjectName = "RankText";

    [Header("ゴール評価時イベント（任意）")]
    [SerializeField] private UnityEvent<string, float> onGoalEvaluated;

    private float elapsedTime = 0f;
    private bool isRunning = false;
    private bool hasEvaluated = false;
    private bool initialized = false;

    public static GoalTimeEvaluator Instance { get; private set; }

    /// <summary>現在の経過時間（秒）</summary>
    public float ElapsedTime => elapsedTime;

    /// <summary>評価されたランク（未評価時は "-"）</summary>
    public string CurrentRank { get; private set; } = "-";

    /// <summary>計測中かどうか</summary>
    public bool IsRunning => isRunning;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Instance.AdoptResultUIReferences(this);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(this.gameObject);

        if (!initialized)
        {
            ResetTimer();
        }
    }

    void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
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

        UpdateTimerDisplay();

        if (IsResultScene())
        {
            DisplayResultUI();
        }
        else
        {
            ClearResultUI();
        }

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
        ClearResultUI();
    }

    /// <summary>
    /// リザルト画面用のUI参照を外部から登録し、Resultシーン中であれば即時反映する
    /// </summary>
    public void BindResultUI(TMP_Text timeTMP, TMP_Text rankTMP, Text timeLegacy = null, Text rankLegacy = null)
    {
        if (timeTMP != null) resultTimeTextTMP = timeTMP;
        if (rankTMP != null) rankTextTMP = rankTMP;
        if (timeLegacy != null) resultTimeTextLegacy = timeLegacy;
        if (rankLegacy != null) rankTextLegacy = rankLegacy;

        if (IsResultScene() && hasEvaluated)
        {
            DisplayResultUI();
        }
        else
        {
            ClearResultUI();
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == resultSceneName)
        {
            TryBindResultUIFromScene();
            if (hasEvaluated)
            {
                DisplayResultUI();
            }
        }
        else
        {
            ClearResultUI();
        }
    }

    private bool IsResultScene()
    {
        return SceneManager.GetActiveScene().name == resultSceneName;
    }

    private void AdoptResultUIReferences(GoalTimeEvaluator other)
    {
        if (other == null) return;

        if (other.resultTimeTextTMP != null) resultTimeTextTMP = other.resultTimeTextTMP;
        if (other.rankTextTMP != null) rankTextTMP = other.rankTextTMP;
        if (other.resultTimeTextLegacy != null) resultTimeTextLegacy = other.resultTimeTextLegacy;
        if (other.rankTextLegacy != null) rankTextLegacy = other.rankTextLegacy;

        if (IsResultScene() && hasEvaluated)
        {
            DisplayResultUI();
        }
    }

    private void TryBindResultUIFromScene()
    {
        if (resultTimeTextTMP == null && resultTimeTextLegacy == null && !string.IsNullOrEmpty(resultTimeObjectName))
        {
            GameObject timeObj = GameObject.Find(resultTimeObjectName);
            if (timeObj != null)
            {
                resultTimeTextTMP = timeObj.GetComponent<TMP_Text>();
                resultTimeTextLegacy = timeObj.GetComponent<Text>();
            }
        }

        if (rankTextTMP == null && rankTextLegacy == null && !string.IsNullOrEmpty(rankObjectName))
        {
            GameObject rankObj = GameObject.Find(rankObjectName);
            if (rankObj != null)
            {
                rankTextTMP = rankObj.GetComponent<TMP_Text>();
                rankTextLegacy = rankObj.GetComponent<Text>();
            }
        }
    }

    private void DisplayResultUI()
    {
        string formattedTime = FormatTime(elapsedTime);
        Color rankColor = GetRankColor(CurrentRank);

        SetText(resultTimeTextTMP, resultTimeTextLegacy, formattedTime);
        SetText(rankTextTMP, rankTextLegacy, CurrentRank, rankColor);
    }

    private void ClearResultUI()
    {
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
