using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// 試合終了の演出(ホイッスル → 少しの「間」 → 空中に大きな勝利の文字・ジングル・紙吹雪・振動)。
/// ゲームのシーンに1つ置く。NetworkObject は不要(各端末が自分で再生する)。
///
/// 仕組み: GoalEffect と同じ。MatchManager.State を毎フレーム見て、変わった瞬間に再生する。
///   ・Finished になった       → ホイッスル → Reveal Delay Seconds 後に勝敗を発表
///   ・延長のゴールで決着した  → ホイッスルと「間」は飛ばして、すぐ発表
///   ・引き分け                → ホイッスルだけ。文字・ジングル・紙吹雪・振動は出さない(NetHud の DRAW だけ)
///   ・OvertimeStart になった  → ホイッスル(延長戦の合図)
///   ・残り10秒から            → 1秒ごとに Tick Clip
///
/// 「間」のあいだ、NetHud は TIME UP! を出し、発表の瞬間に YOU WIN! / YOU LOSE... / DRAW に変える
/// (NetHud がこのスクリプトの ResultRevealed を見ている)。
///
/// どの枠も空のままでよい(空の演出は飛ばすだけ)。
/// </summary>
[DefaultExecutionOrder(-10)] // NetHud より先に動かす(発表の瞬間が1フレームずれないように)
public class MatchEndEffect : MonoBehaviour
{
    public static MatchEndEffect Instance { get; private set; }

    [Header("音")]
    [SerializeField] private AudioSource audioSource;
    [Tooltip("試合終了・延長戦に入る時のホイッスル")]
    [SerializeField] private AudioClip whistleClip;
    [Tooltip("勝った側に鳴らすジングル")]
    [SerializeField] private AudioClip winClip;
    [Tooltip("負けた側に鳴らす音(空なら鳴らさない)")]
    [SerializeField] private AudioClip loseClip;
    [Tooltip("残り10秒から1秒ごとに鳴らす音")]
    [SerializeField] private AudioClip tickClip;
    [Range(0f, 1f)]
    [SerializeField] private float volume = 1f;

    [Header("BGM(任意。試合終了で音量を下げる)")]
    [SerializeField] private AudioSource bgmSource;
    [Tooltip("試合終了後の BGM の音量(元の音量に対する割合)")]
    [Range(0f, 1f)]
    [SerializeField] private float bgmDuck = 0.2f;

    [Header("発表までの「間」")]
    [Tooltip("ホイッスルから勝敗の発表までの秒数")]
    [SerializeField] private float revealDelaySeconds = 1.5f;

    [Header("空中の大きな文字(World Space の TextMeshPro。NetHud とは別のテキスト)")]
    [SerializeField] private TMP_Text banner;
    [SerializeField] private string blueWinMessage = "BLUE\nVICTORY!";
    [SerializeField] private string redWinMessage = "RED\nVICTORY!";
    [SerializeField] private Color blueColor = new Color(0.25f, 0.6f, 1f);
    [SerializeField] private Color redColor = new Color(1f, 0.3f, 0.3f);
    [Tooltip("出た瞬間の大きさ(1 = そのまま)。ここから元の大きさへ縮む")]
    [SerializeField] private float popScale = 3f;
    [SerializeField] private float popSeconds = 0.4f;
    [Tooltip("文字をいつも自分のほうへ向ける(2人とも正面から読める)")]
    [SerializeField] private bool faceCamera = true;
    [Tooltip("オン: 文字を自分の目の前に出す(頭の動きについてくる)/ オフ: シーンに置いた場所に出す")]
    [SerializeField] private bool followCamera = true;
    [Tooltip("目の前に出す時の距離(m)")]
    [SerializeField] private float followDistance = 3f;
    [Tooltip("目の前に出す時の上下のずれ(m)。+ で上")]
    [SerializeField] private float followHeight = 0.3f;

    [Header("紙吹雪など(Play On Awake はオフにしておく)")]
    [SerializeField] private ParticleSystem[] blueWinParticles;
    [SerializeField] private ParticleSystem[] redWinParticles;

    [Header("コントローラーの振動(Quest)")]
    [SerializeField] private bool haptics = true;
    [Range(0f, 1f)]
    [SerializeField] private float whistleAmplitude = 0.4f;
    [Range(0f, 1f)]
    [SerializeField] private float winAmplitude = 1f;
    [Range(0f, 1f)]
    [SerializeField] private float loseAmplitude = 0.3f;
    [SerializeField] private float winHapticSeconds = 0.8f;

    /// <summary>勝敗を発表してよいか(NetHud が見る)。「間」の最中だけ false。</summary>
    public bool ResultRevealed { get { return !waitingReveal; } }

    private MatchManager manager;
    private MatchState prevState;
    private int prevSeconds = -1;
    private bool waitingReveal;      // ホイッスルのあと、発表を待っている
    private float revealTimer;
    private Vector3 bannerBaseScale = Vector3.one;
    private float bannerElapsed = -1f; // 0 以上 = 文字を表示中
    private float bgmBaseVolume = 1f;
    private bool ducking;

    private void Awake()
    {
        Instance = this;
        if (banner != null)
        {
            bannerBaseScale = banner.transform.localScale;
            // GameObject ごと消すと、同じオブジェクトに付いたこのスクリプトも止まるので enabled を使う
            banner.enabled = false;
        }
        if (bgmSource != null) bgmBaseVolume = bgmSource.volume;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        UpdateBanner();
        UpdateBgm();

        MatchManager m = MatchManager.Instance;
        if (m == null || !m.IsSpawned)
        {
            if (manager != null)
            {
                // 試合から抜けた
                manager = null;
                ResetAll();
            }
            return;
        }

        MatchState s = m.State.Value;
        if (m != manager)
        {
            // 初めて見た(シーンに入った直後・再戦後)。この時点の状態では再生しない
            manager = m;
            prevState = s;
            prevSeconds = m.SecondsLeft.Value;
            ResetAll();
        }
        else if (s != prevState)
        {
            if (s == MatchState.Finished)
            {
                // 延長のゴールで決着した時は、ホイッスルと「間」を飛ばしてすぐ発表
                if (prevState == MatchState.Goal) RevealFrom(m);
                else BeginTimeUp();
            }
            else if (s == MatchState.OvertimeStart)
            {
                Whistle();
            }
            else if (prevState == MatchState.Finished)
            {
                ResetAll(); // その場で再戦した
            }
            prevState = s;
        }

        // 発表までの「間」
        if (waitingReveal)
        {
            revealTimer -= Time.deltaTime;
            if (revealTimer <= 0f) RevealFrom(m);
        }

        // 残り10秒から、1秒ごとに音
        int sec = m.SecondsLeft.Value;
        if (sec != prevSeconds)
        {
            if (s == MatchState.Playing && sec >= 1 && sec <= 10 && sec < prevSeconds) PlayClip(tickClip);
            prevSeconds = sec;
        }
    }

    // ---------------- 演出 ----------------

    private void BeginTimeUp()
    {
        Whistle();
        ducking = true;
        waitingReveal = true;
        revealTimer = revealDelaySeconds;
    }

    private void Whistle()
    {
        PlayClip(whistleClip);
        if (haptics)
        {
            Vibrate(XRNode.LeftHand, whistleAmplitude, 0.3f);
            Vibrate(XRNode.RightHand, whistleAmplitude, 0.3f);
        }
    }

    private void RevealFrom(MatchManager m)
    {
        int blue = m.BlueScore.Value;
        int red = m.RedScore.Value;
        int winner = blue > red ? 0 : (red > blue ? 1 : -1);
        Reveal(winner, winner == m.LocalTeam);
    }

    /// <summary>勝敗を発表する。winner: 0 = BLUE / 1 = RED / -1 = 引き分け、mine: 自分のチームが勝ったか。</summary>
    private void Reveal(int winner, bool mine)
    {
        waitingReveal = false;
        ducking = true;

        // 引き分けは淡々と。NetHud の DRAW とスコアだけ
        if (winner < 0) return;

        // 音
        PlayClip(mine ? winClip : loseClip);

        // 紙吹雪
        ParticleSystem[] particles = winner == 0 ? blueWinParticles : redWinParticles;
        if (particles != null)
        {
            for (int i = 0; i < particles.Length; i++)
            {
                if (particles[i] != null) particles[i].Play(true);
            }
        }

        // 空中の大きな文字
        if (banner != null)
        {
            banner.text = winner == 0 ? blueWinMessage : redWinMessage;
            banner.color = winner == 0 ? blueColor : redColor;
            banner.transform.localScale = bannerBaseScale * popScale;
            banner.enabled = true;
            bannerElapsed = 0f;
        }

        // 振動
        if (haptics)
        {
            float amplitude = mine ? winAmplitude : loseAmplitude;
            float seconds = mine ? winHapticSeconds : 0.3f;
            Vibrate(XRNode.LeftHand, amplitude, seconds);
            Vibrate(XRNode.RightHand, amplitude, seconds);
        }
    }

    private void UpdateBanner()
    {
        if (banner == null || bannerElapsed < 0f) return;

        bannerElapsed += Time.deltaTime;

        // 大きく出て、すばやく元の大きさへ縮む(そのあとは出したまま)
        float t = popSeconds > 0f ? Mathf.Clamp01(bannerElapsed / popSeconds) : 1f;
        float eased = 1f - (1f - t) * (1f - t);
        banner.transform.localScale = bannerBaseScale * Mathf.Lerp(popScale, 1f, eased);

        Camera cam = (followCamera || faceCamera) ? Camera.main : null;
        if (cam != null && followCamera)
        {
            // 自分の目の前に出す
            Transform c = cam.transform;
            banner.transform.position = c.position + c.forward * followDistance + c.up * followHeight;
            banner.transform.rotation = c.rotation;
        }
        else if (cam != null)
        {
            // 置いた場所のまま、自分のほうへ向ける(上下には傾けない)
            Vector3 dir = banner.transform.position - cam.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f) banner.transform.rotation = Quaternion.LookRotation(dir);
        }
    }

    private void UpdateBgm()
    {
        if (bgmSource == null) return;
        float target = ducking ? bgmBaseVolume * bgmDuck : bgmBaseVolume;
        bgmSource.volume = Mathf.MoveTowards(bgmSource.volume, target, Time.deltaTime * 2f);
    }

    private void ResetAll()
    {
        waitingReveal = false;
        ducking = false;
        bannerElapsed = -1f;
        if (banner != null)
        {
            banner.enabled = false;
            banner.transform.localScale = bannerBaseScale;
        }
    }

    private void PlayClip(AudioClip clip)
    {
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, volume);
    }

    private static void Vibrate(XRNode node, float amplitude, float seconds)
    {
        if (amplitude <= 0f || seconds <= 0f) return;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (device.isValid) device.SendHapticImpulse(0, amplitude, seconds);
    }

    // ---------------- 1人での確認用 ----------------
    // 再生中に、Inspector のコンポーネント名を右クリック → 下の項目を選ぶと、対戦しなくても演出だけ試せる

    [ContextMenu("テスト: BLUE の勝ち(自分が勝った)")]
    private void TestBlueWin()
    {
        Reveal(0, true);
    }

    [ContextMenu("テスト: RED の勝ち(自分が負けた)")]
    private void TestRedWin()
    {
        Reveal(1, false);
    }

    [ContextMenu("テスト: ホイッスル")]
    private void TestWhistle()
    {
        Whistle();
    }

    [ContextMenu("テスト: 演出を消す")]
    private void TestReset()
    {
        ResetAll();
    }
}