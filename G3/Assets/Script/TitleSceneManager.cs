using UnityEngine;
using UnityEngine.SceneManagement;

public class TitleSceneManager : MonoBehaviour
{
    [Header("移行先シーン名")]
    [SerializeField] private string NextSceneName = "Racing_2D";

    [Header("終了確認パネル")]
    [SerializeField] private GameObject quitConfirmPanel;

    private void Start()
    {
        // 最初は確認パネルを隠しておく
        quitConfirmPanel.SetActive(false);
    }

    /// <summary>
    /// ゲームシーンに移行する（ボタンのOnClickに設定可能）
    /// </summary>
    public void StartGame()
    {
        SceneManager.LoadScene(NextSceneName);
    }

    /// <summary>
    /// 指定したシーン名へ移行する（別シーンへ遷移したい場合などに設定可能）
    /// </summary>
    /// <param name="sceneName">シーン名</param>
    public void LoadCustomScene(string sceneName)
    {
        SceneManager.LoadScene(sceneName);
    }

    /// <summary>
    /// 終了確認パネルを出す（EXITボタンのOnClickに設定）
    /// </summary>
    public void OpenQuitConfirm()
    {
        quitConfirmPanel.SetActive(true);
    }

    /// <summary>
    /// 終了確認パネルを閉じてタイトル画面に戻る（「いいえ」ボタンのOnClickに設定）
    /// </summary>
    public void CloseQuitConfirm()
    {
        quitConfirmPanel.SetActive(false);
    }

    /// <summary>
    /// ゲームを終了する（「はい」ボタンのOnClickに設定）
    /// </summary>
    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
