using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// ゲーム開始前のカウントダウン(デフォルト3秒)。
/// 1秒ごとに効果音を鳴らし、UIの数字を更新する。
/// カウント中は Player の操作を無効化し、終了時に有効化する。
/// </summary>
public class CountdownController : MonoBehaviour
{
    [Header("カウントダウン設定")]
    [SerializeField] private int countFrom = 3;
    [SerializeField] private float interval = 1f;
    [SerializeField] private bool playOnStart = true;
    [Tooltip("Time.timeScale の影響を受けない(Time.timeScale=0 でも進む)")]
    [SerializeField] private bool useUnscaledTime = true;

    [Header("UI(どちらか、または両方)")]
    [Tooltip("Legacy UI Text")]
    [SerializeField] private Text countText;
    [Tooltip("TextMeshPro を使う場合は下のTMPスロットを使用(未使用なら空でOK)")]
    [SerializeField] private TMPro.TMP_Text countTextTMP;
    [SerializeField] private GameObject countdownRoot;      // カウント中だけ表示するUIの親(任意)
    [SerializeField] private string goText = "GO!";
    [SerializeField] private float goDisplayTime = 0.7f;    // GO! を表示しておく時間
    [Tooltip("数字が変わるたびに拡大→縮小する演出")]
    [SerializeField] private bool punchScale = true;
    [SerializeField] private float punchStartScale = 1.6f;

    [Header("効果音スロット")]
    [SerializeField] private AudioSource audioSource;       // 未設定なら自動追加
    [Tooltip("カウントダウン開始時に1回だけ流す音源")]
    [SerializeField] private AudioClip countdownClip;
    [Range(0f, 1f)] [SerializeField] private float volume = 1f;

    [Header("カウント中に無効化する操作")]
    [Tooltip("カウント中は無効、終了後に有効化するコンポーネント(PlayerController など)")]
    [SerializeField] private Behaviour[] disableDuringCountdown;

    [Tooltip("カウント中はその場に固定する Rigidbody(Player、Ball など)。終了後に解除")]
    [SerializeField] private Rigidbody[] freezeDuringCountdown;

    [Header("イベント")]
    public UnityEvent onCountdownStart;
    public UnityEvent<int> onCountChanged;   // 引数: 現在の数字(3,2,1)
    public UnityEvent onCountdownFinished;   // GO! の瞬間

    public bool IsFinished { get; private set; }

    private Coroutine running;

    private void Reset()
    {
        audioSource = GetComponent<AudioSource>();
    }

    private void Awake()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;

        // 1フレーム目から動かないように、Awakeの時点で固定する
        if (playOnStart) SetControlsEnabled(false);
    }

    private void Start()
    {
        if (playOnStart) StartCountdown();
    }

    public void StartCountdown()
    {
        if (running != null) StopCoroutine(running);
        running = StartCoroutine(CountdownRoutine());
    }

    private IEnumerator CountdownRoutine()
    {
        IsFinished = false;
        SetControlsEnabled(false);
        if (countdownRoot != null) countdownRoot.SetActive(true);
        onCountdownStart?.Invoke();
        Play(countdownClip);

        for (int n = countFrom; n >= 1; n--)
        {
            ShowText(n.ToString());
            onCountChanged?.Invoke(n);
            yield return Wait(interval);
        }

        // GO!
        ShowText(goText);
        IsFinished = true;
        SetControlsEnabled(true);
        onCountdownFinished?.Invoke();

        yield return Wait(goDisplayTime);
        HideUI();
        running = null;
    }

    // カウントダウンUIを消す(Rootが未設定なら数字のテキスト自体を消す)
    private void HideUI()
    {
        if (countdownRoot != null) countdownRoot.SetActive(false);
        else
        {
            if (countText != null) countText.gameObject.SetActive(false);
            if (countTextTMP != null) countTextTMP.gameObject.SetActive(false);
        }
    }

    private IEnumerator Wait(float seconds)
    {
        if (useUnscaledTime) yield return new WaitForSecondsRealtime(seconds);
        else yield return new WaitForSeconds(seconds);
    }

    private void ShowText(string s)
    {
        if (countText != null) countText.text = s;
        if (countTextTMP != null) countTextTMP.text = s;

        if (punchScale)
        {
            if (countText != null) StartCoroutine(Punch(countText.rectTransform));
            if (countTextTMP != null) StartCoroutine(Punch(countTextTMP.rectTransform));
        }
    }

    private IEnumerator Punch(RectTransform rt)
    {
        float t = 0f, dur = Mathf.Min(0.35f, interval);
        while (t < dur)
        {
            t += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            rt.localScale = Vector3.one * Mathf.Lerp(punchStartScale, 1f, k * k);
            yield return null;
        }
        rt.localScale = Vector3.one;
    }

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null)
            audioSource.PlayOneShot(clip, volume);
    }

    private void SetControlsEnabled(bool enabled)
    {
        if (disableDuringCountdown != null)
        {
            foreach (var b in disableDuringCountdown)
                if (b != null) b.enabled = enabled;
        }

        if (freezeDuringCountdown != null)
        {
            foreach (var rb in freezeDuringCountdown)
            {
                if (rb == null) continue;
                if (!enabled)
                {
                    // 固定: 動きを止めて物理演算の影響を受けないようにする
                    rb.isKinematic = true;
                }
                else
                {
                    // 解除: 速度ゼロの状態から物理演算を再開
                    rb.isKinematic = false;
                    rb.angularVelocity = Vector3.zero;
                    rb.Sleep();
                    rb.WakeUp();
                }
            }
        }
    }
}