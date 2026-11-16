using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 試合終了の演出。
///   1. 試合が終わった瞬間: 自分のチームに合わせて YOU WIN! / YOU LOSE... と最終スコアを大きく表示
///   2. 数秒後: 「あそんでくれてありがとう!」に切り替え(再戦するか切断されるまで出したまま)
///
/// 自分では勝敗を決めず、MatchManager の State が Finished になったのを見て表示するだけ。
/// (カウントダウンと同じ方式。MatchManager.cs は変更しない)
///
/// 付ける場所: Canvas など、ずっとアクティブなオブジェクト。
/// </summary>
public class MatchEndController : MonoBehaviour
{
    [Header("表示")]
    [Tooltip("勝敗とスコアを出すテキスト(英数字なので標準フォントでよい)")]
    [SerializeField] private TMP_Text resultText;
    [Tooltip("「あそんでくれてありがとう」を出すテキスト(日本語フォントを割り当てる)。空なら Result Text を使う")]
    [SerializeField] private TMP_Text thanksText;
    [Tooltip("演出中だけ表示する背景など(任意)。このスクリプトが付いているオブジェクト自身は入れない")]
    [SerializeField] private GameObject root;

    [Header("文字")]
    [SerializeField] private string winText = "YOU WIN!";
    [SerializeField] private string loseText = "YOU LOSE...";
    [SerializeField] private string drawText = "DRAW";
    [TextArea]
    [SerializeField] private string thanksMessage = "あそんでくれて\nありがとう!";
    [SerializeField] private Color winColor = new Color(1f, 0.85f, 0.2f);
    [SerializeField] private Color loseColor = new Color(0.6f, 0.75f, 1f);
    [SerializeField] private Color drawColor = Color.white;

    [Header("時間")]
    [Tooltip("勝敗を表示しておく秒数。このあと「ありがとう」に切り替わる")]
    [SerializeField] private float resultSeconds = 4f;

    [Header("演出")]
    [Tooltip("表示が出る瞬間に拡大→縮小する")]
    [SerializeField] private bool punchScale = true;
    [SerializeField] private float punchStartScale = 1.6f;
    [SerializeField] private float punchSeconds = 0.35f;

    [Header("効果音(任意)")]
    [SerializeField] private AudioSource audioSource; // 未設定なら自動追加
    [SerializeField] private AudioClip winClip;
    [SerializeField] private AudioClip loseClip;
    [SerializeField] private AudioClip thanksClip;
    [Range(0f, 1f)] [SerializeField] private float volume = 1f;

    [Header("イベント(紙吹雪などを後から足す時に使う)")]
    public UnityEvent onWin;
    public UnityEvent onLose;
    public UnityEvent onThanksShown;

    private bool showing;
    private Coroutine running;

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
        HideAll();
    }

    private void Update()
    {
        MatchManager m = MatchManager.Instance;
        bool finished = m != null && m.IsSpawned && m.State.Value == MatchState.Finished;

        if (finished && !showing)
        {
            // 試合が終わった瞬間
            showing = true;
            running = StartCoroutine(EndRoutine(m));
        }
        else if (!finished && showing)
        {
            // 再戦が始まった、または切断された
            showing = false;
            if (running != null) StopCoroutine(running);
            running = null;
            HideAll();
        }
    }

    private IEnumerator EndRoutine(MatchManager m)
    {
        // ---- 1. 勝敗 ----
        int blue = m.BlueScore.Value;
        int red = m.RedScore.Value;
        int mine = m.LocalTeam == 0 ? blue : red;
        int theirs = m.LocalTeam == 0 ? red : blue;

        string headline;
        Color color;
        if (mine > theirs)
        {
            headline = winText; color = winColor;
            Play(winClip);
            onWin?.Invoke();
        }
        else if (mine < theirs)
        {
            headline = loseText; color = loseColor;
            Play(loseClip);
            onLose?.Invoke();
        }
        else
        {
            headline = drawText; color = drawColor;
        }

        if (root != null && root != gameObject) root.SetActive(true);
        SetVisible(thanksText, false);
        if (resultText != null)
        {
            resultText.color = color;
            resultText.text = headline + "\n<size=40%>BLUE " + blue + " - " + red + " RED</size>";
            SetVisible(resultText, true);
            if (punchScale) StartCoroutine(Punch(resultText.rectTransform));
        }

        yield return new WaitForSeconds(resultSeconds);

        // ---- 2. あそんでくれてありがとう ----
        TMP_Text t = thanksText != null ? thanksText : resultText;
        if (t != null)
        {
            if (t != resultText) SetVisible(resultText, false);
            else t.color = Color.white;
            t.text = thanksMessage;
            SetVisible(t, true);
            if (punchScale) StartCoroutine(Punch(t.rectTransform));
        }
        Play(thanksClip);
        onThanksShown?.Invoke();

        running = null; // このあとは再戦か切断まで出したまま
    }

    private void HideAll()
    {
        StopAllCoroutines();
        SetVisible(resultText, false);
        SetVisible(thanksText, false);
        if (resultText != null) resultText.rectTransform.localScale = Vector3.one;
        if (thanksText != null) thanksText.rectTransform.localScale = Vector3.one;
        if (root != null && root != gameObject) root.SetActive(false);
    }

    // オブジェクトごと消すとこのスクリプトまで止まることがあるので、文字の描画だけ切り替える
    private static void SetVisible(TMP_Text t, bool visible)
    {
        if (t != null) t.enabled = visible;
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

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, volume);
    }
}