using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// TitleとConfigの間では同じBGMを途切れさせずに流し続けます。
/// Titleへ戻ったときにBGMが二重に鳴らないよう、2つ目は消します。
/// </summary>
public class TitleBgm : MonoBehaviour
{
    private static TitleBgm instance;
    private AudioSource audioSource;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            Debug.LogWarning("TitleBgm: AudioSourceがありません。");
            return;
        }

        audioSource.loop = true;
        if (!audioSource.isPlaying)
        {
            audioSource.Play();
        }

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name == "Title" || scene.name == "Config")
        {
            if (audioSource != null && !audioSource.isPlaying)
            {
                audioSource.Play();
            }
            return;
        }

        // レースなど別のシーンではTitleのBGMを止めます。
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            instance = null;
        }
    }
}
