using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

public class StartSceneLoader : MonoBehaviour
{
    [SerializeField] private string nextSceneName = "GameScene"; // 遷移先のシーン名
    [SerializeField] private float inputDelay = 0.5f;            // 起動直後の誤爆防止(秒)

    private bool isLoading = false;

    void Update()
    {
        if (isLoading) return;
        if (Time.timeSinceLevelLoad < inputDelay) return;

        if (IsAnyButtonPressed())
        {
            isLoading = true;
            SceneManager.LoadScene(nextSceneName);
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