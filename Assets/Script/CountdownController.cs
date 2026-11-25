using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// ゲーム開始前のカウントダウン(デフォルト3秒)。
///
/// 動き方は2通り:
/// ・対戦中(MatchManager が動いている時): 自分では秒を数えず、MatchManager の数字をそのまま表示する。
///   操作のロックも MatchManager に任せる(このスクリプトは表示と効果音だけ)。
/// ・一人の時: 今までどおり自分で数え、カウント中は操作を無効化する。
///
/// 割り当てたテキストが表示できない時(親が非アクティブになっている端末など)は、
/// 画面を映しているカメラの前に予備のテキストを自動で作って、そこに数字を出す。
/// </summary>
public class CountdownController : MonoBehaviour
{
    [Header("カウントダウン設定")]
    [SerializeField] private int countFrom = 3;
    [SerializeField] private float interval = 1f;
    [Tooltip("一人の時だけ有効。対戦中は MatchManager の合図で始まるので無視される")]
    [SerializeField] private bool playOnStart = true;
    [Tooltip("Time.timeScale の影響を受けない(Time.timeScale=0 でも進む)")]
    [SerializeField] private bool useUnscaledTime = true;

    [Header("二人対戦")]
    [Tooltip("対戦中は MatchManager のカウントダウンに合わせて表示する")]
    [SerializeField] private bool followMatchManager = true;

    [Header("UI(どちらか、または両方)")]
    [Tooltip("Legacy UI Text")]
    [SerializeField] private Text countText;
    [Tooltip("TextMeshPro を使う場合は下のTMPスロットを使用(未使用なら空でOK)")]
    [SerializeField] private TMP_Text countTextTMP;
    [SerializeField] private GameObject countdownRoot;      // カウント中だけ表示するUIの親(任意)
    [SerializeField] private string goText = "GO!";
    [SerializeField] private float goDisplayTime = 0.7f;    // GO! を表示しておく時間
    [Tooltip("数字が変わるたびに拡大→縮小する演出")]
    [SerializeField] private bool punchScale = true;
    [SerializeField] private float punchStartScale = 1.6f;

    [Header("予備のテキスト(上のテキストが見えない時に自動で作る)")]
    [Tooltip("オン: 割り当てたテキストが非表示の時、カメラの前に予備のテキストを作って表示する")]
    [SerializeField] private bool autoTextWhenHidden = true;
    [Tooltip("オン: 割り当てたテキストに関係なく、いつも予備のテキストで表示する")]
    [SerializeField] private bool alwaysUseAutoText = false;
    [Tooltip("カメラからの距離(m)")]
    [SerializeField] private float autoTextDistance = 1.5f;
    [Tooltip("文字の高さ(m)の目安")]
    [SerializeField] private float autoTextHeight = 0.35f;
    [SerializeField] private Color autoTextColor = Color.white;

    [Header("効果音スロット")]
    [SerializeField] private AudioSource audioSource;       // 未設定なら自動追加
    [Tooltip("カウントダウン開始時に1回だけ流す音源")]
    [SerializeField] private AudioClip countdownClip;
    [Range(0f, 1f)] [SerializeField] private float volume = 1f;

    [Header("カウント中に無効化する操作(一人の時だけ使われる)")]
    [Tooltip("カウント中は無効、終了後に有効化するコンポーネント(PlayerController など)")]
    [SerializeField] private Behaviour[] disableDuringCountdown;

    [Tooltip("カウント中はその場に固定する Rigidbody。終了後に解除。対戦で同期しているボールは入れない")]
    [SerializeField] private Rigidbody[] freezeDuringCountdown;

    [Header("イベント")]
    public UnityEvent onCountdownStart;
    public UnityEvent<int> onCountChanged;   // 引数: 現在の数字(3,2,1)
    public UnityEvent onCountdownFinished;   // GO! の瞬間

    public bool IsFinished { get; private set; }

    private Coroutine running;

    // 対戦中の表示用
    private bool netCounting;   // いま MatchManager のカウントダウンを表示している
    private int netShown = -1;  // 最後に表示した数字

    // 予備のテキスト
    private GameObject autoRoot;
    private TextMeshProUGUI autoText;
    private bool usingAuto;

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

        // 1フレーム目から動かないように、Awakeの時点で固定する(一人の時だけ)
        if (playOnStart && !InNetSession()) SetControlsEnabled(false);
    }

    private void Start()
    {
        Debug.Log("[Countdown] Start net=" + InNetSession() + " follow=" + followMatchManager
            + " playOnStart=" + playOnStart
            + " textInScene=" + (countTextTMP != null ? countTextTMP.gameObject.scene.IsValid().ToString() : "none"));

        // 割り当てたテキストのフォントに数字が入っているか確認(入っていないと□などになる)
        if (countTextTMP != null && countTextTMP.font != null
            && !countTextTMP.font.HasCharacters("0123456789" + goText, out uint[] missing, true, true))
        {
            Debug.LogWarning("[Countdown] 割り当てたテキストのフォント「" + countTextTMP.font.name
                + "」に無い文字: " + CharsToString(missing));
        }

        if (InNetSession())
        {
            // 対戦中: MatchManager の合図が来るまで数字は隠しておく
            if (followMatchManager) HideUI();
            return;
        }

        if (playOnStart) StartCountdown();
    }

    private void Update()
    {
        if (followMatchManager) FollowMatch();
    }

    private void OnDestroy()
    {
        if (autoRoot != null) Destroy(autoRoot);
    }

    // ---------------- 対戦中: MatchManager の数字を映す ----------------

    private void FollowMatch()
    {
        MatchManager m = MatchManager.Instance;
        bool counting = m != null && m.IsSpawned && m.State.Value == MatchState.Countdown;

        if (counting)
        {
            if (!netCounting)
            {
                // カウントダウンに入った瞬間
                netCounting = true;
                netShown = -1;
                StopRunning();
                IsFinished = false;
                ShowUI();
                onCountdownStart?.Invoke();
                Play(countdownClip);
            }

            int n = Mathf.Max(1, m.CountdownLeft.Value);
            if (n != netShown)
            {
                netShown = n;
                ShowText(n.ToString());
                Debug.Log("[Countdown] show " + n
                    + " textActive=" + (countTextTMP != null ? countTextTMP.gameObject.activeInHierarchy.ToString() : "none")
                    + " 予備テキスト=" + usingAuto
                    + (countTextTMP != null && !countTextTMP.gameObject.activeInHierarchy
                        ? " 非アクティブな親=" + InactiveParents(countTextTMP.transform) : ""));
                onCountChanged?.Invoke(n);
            }
        }
        else if (netCounting)
        {
            // カウントダウンが終わった瞬間
            netCounting = false;
            bool started = m != null && m.IsSpawned && m.State.Value == MatchState.Playing;
            Debug.Log("[Countdown] end started=" + started);
            if (started)
            {
                running = StartCoroutine(GoRoutine());
            }
            else
            {
                // 相手が抜けたなどで中断された
                if (audioSource != null) audioSource.Stop();
                HideUI();
            }
        }
    }

    // ---------------- 一人の時: 自分で数える ----------------

    public void StartCountdown()
    {
        StopRunning();
        running = StartCoroutine(CountdownRoutine());
    }

    private IEnumerator CountdownRoutine()
    {
        IsFinished = false;
        SetControlsEnabled(false);
        ShowUI();
        onCountdownStart?.Invoke();
        Play(countdownClip);

        for (int n = countFrom; n >= 1; n--)
        {
            ShowText(n.ToString());
            onCountChanged?.Invoke(n);
            yield return Wait(interval);
        }

        SetControlsEnabled(true);
        yield return GoRoutine();
    }

    // ---------------- 共通 ----------------

    // GO! を出して、少し待ってから消す
    private IEnumerator GoRoutine()
    {
        ShowText(goText);
        IsFinished = true;
        onCountdownFinished?.Invoke();

        yield return Wait(goDisplayTime);
        HideUI();
        running = null;
    }

    private void StopRunning()
    {
        if (running != null) StopCoroutine(running);
        running = null;
    }

    private static bool InNetSession()
    {
        NetworkManager nm = NetworkManager.Singleton;
        return nm != null && nm.IsListening;
    }

    // カウントダウンUIを出す(再戦やゴール後の2回目以降でも必ず表示されるように)
    private void ShowUI()
    {
        if (countdownRoot != null) countdownRoot.SetActive(true);
        if (countText != null) countText.gameObject.SetActive(true);
        if (countTextTMP != null) countTextTMP.gameObject.SetActive(true);

        // 割り当てたテキストが1つも見えない(親が非アクティブ / 未設定)なら予備のテキストを使う
        bool assignedVisible =
            (countTextTMP != null && countTextTMP.gameObject.activeInHierarchy) ||
            (countText != null && countText.gameObject.activeInHierarchy);

        usingAuto = alwaysUseAutoText || (autoTextWhenHidden && !assignedVisible);
        if (usingAuto)
        {
            if (!assignedVisible && !alwaysUseAutoText)
                Debug.Log("[Countdown] 割り当てたテキストが見えないので、カメラの前に予備のテキストを出す");
            ShowAutoText();
        }
        else if (autoRoot != null)
        {
            autoRoot.SetActive(false);
        }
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
        if (autoRoot != null) autoRoot.SetActive(false);
        usingAuto = false;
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
        if (usingAuto && autoText != null) autoText.text = s;

        if (punchScale)
        {
            if (countText != null && countText.gameObject.activeInHierarchy)
                StartCoroutine(Punch(countText.rectTransform));
            if (countTextTMP != null && countTextTMP.gameObject.activeInHierarchy)
                StartCoroutine(Punch(countTextTMP.rectTransform));
            if (usingAuto && autoText != null)
                StartCoroutine(Punch(autoText.rectTransform));
        }
    }

    private IEnumerator Punch(RectTransform rt)
    {
        float t = 0f, dur = Mathf.Min(0.35f, interval);
        while (t < dur && rt != null)
        {
            t += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            rt.localScale = Vector3.one * Mathf.Lerp(punchStartScale, 1f, k * k);
            yield return null;
        }
        if (rt != null) rt.localScale = Vector3.one;
    }

    // ---------------- 予備のテキスト ----------------

    // 画面を映しているカメラの前(子)に、World Space の Canvas とテキストを置く
    private void ShowAutoText()
    {
        Camera cam = LocalRig.ViewCamera;
        if (cam == null)
        {
            Debug.LogWarning("[Countdown] 予備のテキストを出すカメラが見つからない");
            return;
        }

        if (autoRoot == null) CreateAutoText();

        // 映すカメラが変わっていることがあるので、毎回付け直す
        Transform rt = autoRoot.transform;
        rt.SetParent(cam.transform, false);
        rt.localPosition = new Vector3(0f, 0f, autoTextDistance);
        rt.localRotation = Quaternion.identity;

        Canvas canvas = autoRoot.GetComponent<Canvas>();
        canvas.worldCamera = cam;

        autoText.color = autoTextColor;
        autoRoot.SetActive(true);
    }

    private void CreateAutoText()
    {
        const float pixelsHigh = 200f; // Canvas 内の文字の大きさ(この値 × scale = 実際の高さ)
        float scale = autoTextHeight / pixelsHigh;

        autoRoot = new GameObject("Countdown (auto)");
        autoRoot.layer = 5; // UI レイヤー
        Canvas canvas = autoRoot.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 1000; // 手前に出す

        RectTransform rootRt = autoRoot.GetComponent<RectTransform>();
        rootRt.sizeDelta = new Vector2(800f, 300f);
        rootRt.localScale = Vector3.one * scale;

        GameObject textGo = new GameObject("Text");
        textGo.layer = 5;
        textGo.transform.SetParent(autoRoot.transform, false);
        autoText = textGo.AddComponent<TextMeshProUGUI>();

        // フォントは一番最初に決める(後から変えるとマテリアルと文字の画像が食い違って文字化けする)
        TMP_FontAsset font = PickFont();
        if (font != null)
        {
            autoText.font = font;
            autoText.fontSharedMaterial = font.material;
        }
        Debug.Log("[Countdown] 予備のテキストのフォント=" + (font != null ? font.name : "なし"));

        autoText.alignment = TextAlignmentOptions.Center;
        autoText.fontSize = pixelsHigh;
        autoText.fontStyle = FontStyles.Bold;
        autoText.raycastTarget = false;
        autoText.richText = false;
        // 縁取りはマテリアルを書き換えるので使わない(文字化けの原因になるため)

        RectTransform textRt = autoText.rectTransform;
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = Vector2.zero;
        textRt.offsetMax = Vector2.zero;
    }

    // 数字と GO! が全部入っているフォントを選ぶ。
    // 割り当てたテキストのフォント(日本語用など)に数字が無ければ、TextMeshPro 標準のフォントを使う
    private TMP_FontAsset PickFont()
    {
        string needed = "0123456789" + goText;

        TMP_FontAsset assigned = countTextTMP != null ? countTextTMP.font : null;
        if (assigned != null)
        {
            if (assigned.HasCharacters(needed, out uint[] missing, true, true)) return assigned;
            Debug.LogWarning("[Countdown] フォント「" + assigned.name + "」に無い文字: "
                + CharsToString(missing) + " → 標準フォントを使う");
        }

        return TMP_Settings.defaultFontAsset;
    }

    // 足りない文字の番号を、読める文字列にする(確認用)
    private static string CharsToString(uint[] codes)
    {
        if (codes == null || codes.Length == 0) return "";
        var sb = new System.Text.StringBuilder();
        foreach (uint c in codes) sb.Append((char)c);
        return sb.ToString();
    }

    // オフになっている自分と親の名前を並べる(確認用)
    private static string InactiveParents(Transform t)
    {
        string s = "";
        for (Transform p = t; p != null; p = p.parent)
            if (!p.gameObject.activeSelf) s += (s.Length > 0 ? " / " : "") + p.name;
        return s.Length > 0 ? s : "なし";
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