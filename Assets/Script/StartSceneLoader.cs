using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class StartSceneLoader : MonoBehaviour
{
    [SerializeField] private string nextSceneName = "GameScene"; // 遷移先のシーン名
    [SerializeField] private float inputDelay = 0.5f;            // 起動直後の誤爆防止(秒)
    [SerializeField] private AudioSource bgmSource;              // 止めたいBGM(空なら再生中の音を全部止める)

    private bool isLoading = false;

    void Update()
    {
        if (isLoading) return;
        if (Time.timeSinceLevelLoad < inputDelay) return;

        if (IsAnyButtonPressed())
        {
            isLoading = true;
            StopBgm();
            SceneManager.LoadScene(nextSceneName);
        }
    }

    private void StopBgm()
    {
        if (bgmSource != null)
        {
            bgmSource.Stop();
            return;
        }

        // 未割り当ての場合: DontDestroyOnLoad のものも含め、再生中の AudioSource を全部止める
        foreach (var source in FindObjectsByType<AudioSource>(FindObjectsSortMode.None))
        {
            if (source.isPlaying) source.Stop();
        }
    }

    private bool IsAnyButtonPressed()
    {
        // VR: Questコントローラーのどれかのボタン
        if (OVRInput.GetDown(OVRInput.Button.Any)) return true;

        // PC: キーボードのどれかのキー or マウスクリック
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) return true;
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) return true;
#else
        if (Input.anyKeyDown) return true; // マウスボタンも含まれます
#endif

        return false;
    }
}