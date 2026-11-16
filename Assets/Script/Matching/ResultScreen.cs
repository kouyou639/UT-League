using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

/// <summary>
/// 「あそんでくれてありがとう!」を出すシーン用。
/// 勝敗はゲームのシーン(NetHud)で表示し、そのあと MatchManager が全員をこのシーンへ移動させる。
/// ホストが X(PC は R)を押すと、全員でゲームのシーンに戻って再戦。
///
/// 付ける場所: このシーンの Canvas。NetworkObject は不要。
/// </summary>
public class ResultScreen : MonoBehaviour
{
    [Header("表示")]
    [Tooltip("「あそんでくれてありがとう」を出すテキスト(日本語フォントを割り当てる)")]
    [SerializeField] private TMP_Text thanksText;
    [Tooltip("ホストにだけ「X: REMATCH」を出すテキスト(任意)")]
    [SerializeField] private TMP_Text hintText;

    [Header("文字")]
    [TextArea]
    [SerializeField] private string thanksMessage = "あそんでくれて\nありがとう!";
    [SerializeField] private string rematchHint = "X: REMATCH";

    [Header("再戦")]
    [Tooltip("ゲームのシーンの名前(Scene List の表示と完全に一致させる)")]
    [SerializeField] private string gameSceneName = "";

    [Header("演出")]
    [Tooltip("表示が出る瞬間に拡大→縮小する")]
    [SerializeField] private bool punchScale = true;
    [SerializeField] private float punchStartScale = 1.6f;
    [SerializeField] private float punchSeconds = 0.35f;

    [Header("効果音(任意)")]
    [SerializeField] private AudioSource audioSource; // 未設定なら自動追加
    [SerializeField] private AudioClip thanksClip;
    [Range(0f, 1f)] [SerializeField] private float volume = 1f;

    [Header("イベント(紙吹雪などを後から足す時に使う)")]
    public UnityEvent onThanksShown;

    private bool loading;

    private void Awake()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;
    }

    private void Start()
    {
        if (hintText != null)
        {
            NetworkManager nm = NetworkManager.Singleton;
            bool host = nm != null && nm.IsListening && nm.IsServer;
            hintText.text = host ? rematchHint : "";
        }

        if (thanksText != null)
        {
            thanksText.text = thanksMessage;
            if (punchScale) StartCoroutine(Punch(thanksText.rectTransform));
        }

        if (thanksClip != null) audioSource.PlayOneShot(thanksClip, volume);
        onThanksShown?.Invoke();
    }

    private void Update()
    {
        // 再戦(ホストのみ): 全員をゲームのシーンへ戻す
        if (loading || string.IsNullOrEmpty(gameSceneName)) return;

        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening || !nm.IsServer) return;

        if (NetInput.RematchPressed())
        {
            loading = true;
            nm.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
        }
    }

    private IEnumerator Punch(RectTransform rt)
    {
        float t = 0f;
        while (t < punchSeconds)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / punchSeconds);
            rt.localScale = Vector3.one * Mathf.Lerp(punchStartScale, 1f, k * k);
            yield return null;
        }
        rt.localScale = Vector3.one;
    }
}