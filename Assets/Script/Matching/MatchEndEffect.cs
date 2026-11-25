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
///   ・引き分け                → ホイッスル → 「間」 → 控えめな発表(灰色の DRAW・Draw Clip・弱い振動。
///                                紙吹雪は Draw Particles に入れた時だけ)。Draw Message を空にすると文字は出さない
///   ・OvertimeStart になった  → ホイッスル(延長戦の合図)
///   ・残り10秒から            → 1秒ごとに Tick Clip
///
/// 「間」のあいだ、NetHud は TIME UP! を出し、発表の瞬間に YOU WIN! / YOU LOSE... / DRAW に変える
/// (NetHud がこのスクリプトの ResultRevealed を見ている)。
///
/// どの枠も空のままでよい(空の演出は飛ばすだけ)。
///
/// 「ありがとう」のシーンへの持ち越し(Carry Music To Next Scene):
///   試合が終わった瞬間に、BGM とジングルを「シーンが変わっても消えない」専用のオブジェクトへ移す。
///   そのため「ありがとう」のシーンに移っても音楽が途切れずに流れ続ける。
///   ・「ありがとう」のシーンに入ったら、下げていた BGM の音量を元に戻す
///   ・再戦でゲームのシーンが読み込まれたら、持ち越した BGM はフェードアウトして消える(ゲームのシーンの BGM と重ならない)
///   ・その場で再戦した時(シーン移動なし)は、元の BGM に戻す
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
    [Tooltip("引き分けの時に2人とも鳴らす音(空なら鳴らさない)")]
    [SerializeField] private AudioClip drawClip;
    [Tooltip("残り10秒から1秒ごとに鳴らす音")]
    [SerializeField] private AudioClip tickClip;
    [Range(0f, 1f)]
    [SerializeField] private float volume = 1f;

    [Header("BGM(任意。試合終了で音量を下げる)")]
    [SerializeField] private AudioSource bgmSource;
    [Tooltip("試合終了後の BGM の音量(元の音量に対する割合)")]
    [Range(0f, 1f)]
    [SerializeField] private float bgmDuck = 0.2f;
    [Tooltip("オン: 試合終了後、「ありがとう」のシーンに移っても BGM・ジングルを止めずに流し続ける")]
    [SerializeField] private bool carryMusicToNextScene = true;
    [Tooltip("オン: 次のシーンに入ったら、下げていた BGM の音量を元に戻す")]
    [SerializeField] private bool restoreBgmVolumeInNextScene = true;

    [Header("発表までの「間」")]
    [Tooltip("ホイッスルから勝敗の発表までの秒数")]
    [SerializeField] private float revealDelaySeconds = 1.5f;

    [Header("空中の大きな文字(World Space の TextMeshPro。NetHud とは別のテキスト)")]
    [SerializeField] private TMP_Text banner;
    [SerializeField] private string blueWinMessage = "BLUE\nVICTORY!";
    [SerializeField] private string redWinMessage = "RED\nVICTORY!";
    [SerializeField] private Color blueColor = new Color(0.25f, 0.6f, 1f);
    [SerializeField] private Color redColor = new Color(1f, 0.3f, 0.3f);
    [Tooltip("引き分けの文字(空にすると引き分けでは文字を出さない)")]
    [SerializeField] private string drawMessage = "DRAW";
    [SerializeField] private Color drawColor = new Color(0.8f, 0.8f, 0.8f);
    [Tooltip("出た瞬間の大きさ(1 = そのまま)。ここから元の大きさへ縮む")]
    [SerializeField] private float popScale = 3f;
    [Tooltip("引き分けの時の出た瞬間の大きさ(勝ちより控えめに)")]
    [SerializeField] private float drawPopScale = 1.5f;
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
    [Tooltip("引き分けの時のパーティクル(空のままなら何も出さない)")]
    [SerializeField] private ParticleSystem[] drawParticles;

    [Header("コントローラーの振動(Quest)")]
    [SerializeField] private bool haptics = true;
    [Range(0f, 1f)]
    [SerializeField] private float whistleAmplitude = 0.4f;
    [Range(0f, 1f)]
    [SerializeField] private float winAmplitude = 1f;
    [Range(0f, 1f)]
    [SerializeField] private float loseAmplitude = 0.3f;
    [Range(0f, 1f)]
    [SerializeField] private float drawAmplitude = 0.2f;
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
    private float bannerPopScale = 1f; // 今出している文字の、出た瞬間の大きさ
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

        // 前の試合から持ち越した音楽が残っていたら(「ありがとう」→ ゲームのシーンに戻った)、消す
        MatchEndMusicCarrier carrier = MatchEndMusicCarrier.Instance;
        if (carrier != null && carrier.OriginScene != gameObject.scene) carrier.FadeOutAndDestroy();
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
            ReturnMusic();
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
                // その場で再戦した
                ReturnMusic();
                ResetAll();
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
        HandOffMusic(); // ホイッスルから先の音は、シーンが変わっても消えないようにする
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
        HandOffMusic(); // 延長のゴールで決着した時はここが最初

        if (winner < 0)
        {
            RevealDraw();
            return;
        }

        // 音
        PlayClip(mine ? winClip : loseClip);

        // 紙吹雪
        PlayParticles(winner == 0 ? blueWinParticles : redWinParticles);

        // 空中の大きな文字
        ShowBanner(winner == 0 ? blueWinMessage : redWinMessage,
                   winner == 0 ? blueColor : redColor,
                   popScale);

        // 振動
        if (haptics)
        {
            float amplitude = mine ? winAmplitude : loseAmplitude;
            float seconds = mine ? winHapticSeconds : 0.3f;
            Vibrate(XRNode.LeftHand, amplitude, seconds);
            Vibrate(XRNode.RightHand, amplitude, seconds);
        }
    }

    /// <summary>引き分けの発表。勝ち負けより控えめに(2人とも同じ演出)。</summary>
    private void RevealDraw()
    {
        PlayClip(drawClip);
        PlayParticles(drawParticles);

        if (!string.IsNullOrEmpty(drawMessage))
        {
            ShowBanner(drawMessage, drawColor, drawPopScale);
        }

        if (haptics)
        {
            Vibrate(XRNode.LeftHand, drawAmplitude, 0.3f);
            Vibrate(XRNode.RightHand, drawAmplitude, 0.3f);
        }
    }

    private void ShowBanner(string text, Color color, float startScale)
    {
        if (banner == null) return;
        banner.text = text;
        banner.color = color;
        bannerPopScale = startScale;
        banner.transform.localScale = bannerBaseScale * startScale;
        banner.enabled = true;
        bannerElapsed = 0f;
        UpdateBanner(); // 出た最初のフレームから正しい位置に置く
    }

    private static void PlayParticles(ParticleSystem[] particles)
    {
        if (particles == null) return;
        for (int i = 0; i < particles.Length; i++)
        {
            if (particles[i] != null) particles[i].Play(true);
        }
    }

    private void UpdateBanner()
    {
        if (banner == null || bannerElapsed < 0f) return;

        bannerElapsed += Time.deltaTime;

        // 大きく出て、すばやく元の大きさへ縮む(そのあとは出したまま)
        float t = popSeconds > 0f ? Mathf.Clamp01(bannerElapsed / popSeconds) : 1f;
        float eased = 1f - (1f - t) * (1f - t);
        banner.transform.localScale = bannerBaseScale * Mathf.Lerp(bannerPopScale, 1f, eased);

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
        AudioSource bgm = CurrentBgm();
        if (bgm == null) return;
        float target = ducking ? bgmBaseVolume * bgmDuck : bgmBaseVolume;
        bgm.volume = Mathf.MoveTowards(bgm.volume, target, Time.deltaTime * 2f);
    }

    /// <summary>いま鳴っている BGM(持ち越し済みなら持ち越し先、まだなら元の BGM)。</summary>
    private AudioSource CurrentBgm()
    {
        MatchEndMusicCarrier carrier = MatchEndMusicCarrier.Instance;
        if (carrier != null && carrier.OriginScene == gameObject.scene && carrier.Bgm != null) return carrier.Bgm;
        return bgmSource;
    }

    // ---------------- 次のシーンへの音楽の持ち越し ----------------

    /// <summary>BGM とジングル用の音を、シーンが変わっても消えないオブジェクトへ移す(何度呼んでもよい)。</summary>
    private void HandOffMusic()
    {
        if (!carryMusicToNextScene) return;
        if (audioSource == null && bgmSource == null) return;

        MatchEndMusicCarrier carrier = MatchEndMusicCarrier.Instance;
        if (carrier != null)
        {
            if (carrier.OriginScene == gameObject.scene) return; // もう移してある
            carrier.FadeOutAndDestroy(); // 前の試合の残り
        }

        MatchEndMusicCarrier.Create(bgmSource, audioSource, gameObject.scene,
                                    restoreBgmVolumeInNextScene ? bgmBaseVolume : -1f);
    }

    /// <summary>その場で再戦した時: 持ち越し用に移した BGM を元の AudioSource に戻す。</summary>
    private void ReturnMusic()
    {
        MatchEndMusicCarrier carrier = MatchEndMusicCarrier.Instance;
        if (carrier == null || carrier.OriginScene != gameObject.scene) return;

        AudioSource from = carrier.Bgm;
        if (bgmSource != null && from != null && from.isPlaying && from.clip == bgmSource.clip)
        {
            bgmSource.volume = from.volume;
            bgmSource.Play();
            bgmSource.timeSamples = from.timeSamples; // 続きから
        }
        carrier.DestroyNow();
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
        if (clip == null) return;

        // 持ち越し済みなら、そちらで鳴らす(シーンが変わってもジングルが途切れない)
        MatchEndMusicCarrier carrier = MatchEndMusicCarrier.Instance;
        AudioSource source = (carrier != null && carrier.OriginScene == gameObject.scene && carrier.Sfx != null)
            ? carrier.Sfx
            : audioSource;
        if (source != null) source.PlayOneShot(clip, volume);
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

    [ContextMenu("テスト: 引き分け")]
    private void TestDraw()
    {
        Reveal(-1, false);
    }

    [ContextMenu("テスト: ホイッスル")]
    private void TestWhistle()
    {
        Whistle();
    }

    [ContextMenu("テスト: 演出を消す")]
    private void TestReset()
    {
        ReturnMusic();
        ResetAll();
    }
}

/// <summary>
/// 試合終了後の BGM・ジングルを、シーンが変わっても流し続けるためのオブジェクト。
/// MatchEndEffect が試合終了の瞬間に自動で作る(シーンに置く必要はない)。
/// ・作られたシーン(ゲームのシーン)が無くなったら、BGM の音量を元に戻す
/// ・次にゲームのシーンが読み込まれたら、MatchEndEffect がフェードアウトさせて消す
/// </summary>
public class MatchEndMusicCarrier : MonoBehaviour
{
    public static MatchEndMusicCarrier Instance { get; private set; }

    public AudioSource Bgm { get; private set; }
    public AudioSource Sfx { get; private set; }
    /// <summary>このオブジェクトを作ったシーン(ゲームのシーン)。</summary>
    public UnityEngine.SceneManagement.Scene OriginScene { get; private set; }

    private float restoreVolume = -1f; // 0 以上 = 次のシーンでこの音量に戻す
    private bool restored;
    private bool fadingOut;

    public static MatchEndMusicCarrier Create(AudioSource bgmFrom, AudioSource sfxFrom,
                                              UnityEngine.SceneManagement.Scene originScene, float restoreVolume)
    {
        GameObject go = new GameObject("MatchEndMusic (持ち越し)");
        DontDestroyOnLoad(go);
        MatchEndMusicCarrier c = go.AddComponent<MatchEndMusicCarrier>();
        c.OriginScene = originScene;
        c.restoreVolume = restoreVolume;

        // 効果音・ジングル用
        c.Sfx = go.AddComponent<AudioSource>();
        c.Sfx.playOnAwake = false;
        c.Sfx.spatialBlend = 0f;
        if (sfxFrom != null)
        {
            c.Sfx.outputAudioMixerGroup = sfxFrom.outputAudioMixerGroup;
            c.Sfx.priority = sfxFrom.priority;
        }

        // BGM: 同じ曲を同じ位置から鳴らし直し、元の BGM は止める(途切れずに続く)
        if (bgmFrom != null && bgmFrom.clip != null)
        {
            AudioSource b = go.AddComponent<AudioSource>();
            b.playOnAwake = false;
            b.clip = bgmFrom.clip;
            b.loop = bgmFrom.loop;
            b.volume = bgmFrom.volume;
            b.pitch = bgmFrom.pitch;
            b.priority = bgmFrom.priority;
            b.outputAudioMixerGroup = bgmFrom.outputAudioMixerGroup;
            b.spatialBlend = 0f;
            if (bgmFrom.isPlaying)
            {
                b.Play();
                b.timeSamples = bgmFrom.timeSamples;
                bgmFrom.Stop();
            }
            c.Bgm = b;
        }
        return c;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) Instance.DestroyNow();
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (Bgm == null) return;

        if (fadingOut)
        {
            Bgm.volume = Mathf.MoveTowards(Bgm.volume, 0f, Time.deltaTime * 1f);
            if (Bgm.volume <= 0f) Destroy(gameObject);
            return;
        }

        // ゲームのシーンが無くなった(「ありがとう」のシーンへ移った)ら、音量を元に戻す
        if (!restored && restoreVolume >= 0f && !OriginScene.isLoaded) restored = true;
        if (restored) Bgm.volume = Mathf.MoveTowards(Bgm.volume, restoreVolume, Time.deltaTime * 0.5f);
    }

    /// <summary>BGM をフェードアウトさせてから消す(ジングルなどは止める)。</summary>
    public void FadeOutAndDestroy()
    {
        if (Instance == this) Instance = null; // 新しい試合の邪魔をしない
        if (Sfx != null) Sfx.Stop();
        if (Bgm == null || !Bgm.isPlaying) { Destroy(gameObject); return; }
        fadingOut = true;
    }

    /// <summary>すぐに消す。</summary>
    public void DestroyNow()
    {
        if (Instance == this) Instance = null;
        Destroy(gameObject);
    }
}