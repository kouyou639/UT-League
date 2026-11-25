using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum MatchState : byte
{
    Waiting,   // 2人そろうのを待っている(自由に動ける)
    Countdown, // 3,2,1(動けない)
    Playing,   // 試合中
    Goal,      // ゴール直後の間
    Finished,  // 試合終了
    OvertimeStart, // 時間切れで同点。OVERTIME! を見せている間(動けない)。このあと Countdown → 延長戦
    Practice      // 試合前の練習時間(自由に動ける。ゴールしても点は入らずボールが中央に戻る)
}

/// <summary>
/// 試合の進行(スコア・残り時間・状態)。ホストが管理し、NetworkVariable で全員に同期する。
/// シーンに1つ置く: NetworkObject + MatchManager。
///
/// 流れ: 2人そろう → 練習時間(Practice Seconds が 0 なら飛ばす)→ カウントダウン → 試合 → (ゴール → カウントダウン → 試合)… → 時間切れで終了
/// 時間切れで同点なら延長戦(1回だけ)。延長でも同点なら引き分けで終了。
/// 延長中は、Overtime Golden Goal がオンなら先に1点取ったほうの勝ちで即終了。
/// 終了後は、勝敗を数秒見せてから、ホストが全員を「ありがとう」画面のシーンへ移動させる。
/// </summary>
public class MatchManager : NetworkBehaviour
{
    public static MatchManager Instance { get; private set; }

    [Header("ルール")]
    [SerializeField] private int matchSeconds = 180;
    [SerializeField] private float countdownSeconds = 3f;
    [SerializeField] private float goalPauseSeconds = 3f;
    [Tooltip("2人そろってから最初のカウントダウンまでの待ち(相手のシーン読み込み待ち)")]
    [SerializeField] private float startDelaySeconds = 1.5f;

    [Header("練習時間(試合の前)")]
    [Tooltip("試合の前の練習時間(秒)。0 なら練習なしで、今までどおりすぐ試合")]
    [SerializeField] private int practiceSeconds = 60;
    [Tooltip("オン: 練習中にホストが X(PC は R)を押すと、練習を終わらせて試合へ進む")]
    [SerializeField] private bool allowSkipPractice = true;

    [Header("延長戦(時間切れで同点の時)")]
    [Tooltip("延長戦の秒数。0 なら延長なし(同点ならそのまま引き分けで終了)")]
    [SerializeField] private int overtimeSeconds = 60;
    [Tooltip("オン: 延長中は先に1点取ったほうの勝ちで即終了 / オフ: 延長の時間いっぱいまで続ける")]
    [SerializeField] private bool overtimeGoldenGoal = true;
    [Tooltip("OVERTIME! を見せてから延長のカウントダウンに入るまでの秒数")]
    [SerializeField] private float overtimeNoticeSeconds = 2.5f;

    [Header("ありがとう画面")]
    [Tooltip("試合終了後に移動するシーンの名前(Scene List の表示と完全に一致させる)。空なら移動せず、その場で X / R で再戦")]
    [SerializeField] private string resultSceneName = "";
    [Tooltip("試合終了からシーンを移動するまでの秒数(勝敗を見せる時間)")]
    [SerializeField] private float resultDelaySeconds = 4f;

    [Header("スタート位置(向きも使う)")]
    [SerializeField] private Transform blueSpawn; // ホスト
    [SerializeField] private Transform redSpawn;  // 参加した側

    public NetworkVariable<MatchState> State = new NetworkVariable<MatchState>(MatchState.Waiting);
    public NetworkVariable<int> BlueScore = new NetworkVariable<int>(0);
    public NetworkVariable<int> RedScore = new NetworkVariable<int>(0);
    public NetworkVariable<int> SecondsLeft = new NetworkVariable<int>(0);
    public NetworkVariable<int> CountdownLeft = new NetworkVariable<int>(0);
    public NetworkVariable<int> LastScorer = new NetworkVariable<int>(0);
    /// <summary>延長戦に入ったか(OVERTIME! の表示中も true)</summary>
    public NetworkVariable<bool> Overtime = new NetworkVariable<bool>(false);

    /// <summary>延長中は先に1点で即終了か(表示用。全端末で同じ値)</summary>
    public bool OvertimeGoldenGoal { get { return overtimeGoldenGoal; } }

    private float timeLeft;
    private float stateTimer;
    private bool controlLocked;
    private float waitTimer;
    private bool leaving; // ありがとう画面への移動を始めた

    /// <summary>自分のチーム。0 = BLUE(ホスト) / 1 = RED</summary>
    public int LocalTeam { get { return IsServer ? 0 : 1; } }

    private void Awake()
    {
        Instance = this;
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    public override void OnNetworkSpawn()
    {
        // ゲームのシーンに入った直後、自分のプレイヤーをスタート位置へ
        LocalRig.Refresh();
        TeleportToSpawn();
        waitTimer = 0f;
    }

    public override void OnNetworkDespawn()
    {
        // 切断されたら必ず動けるように戻す
        SetControlLocked(false);
    }

    private void Update()
    {
        if (!IsSpawned)
        {
            SetControlLocked(false);
            return;
        }

        if (IsServer) ServerUpdate();

        // カウントダウン中・ゴール直後・OVERTIME! の表示中は動けない(全員共通)
        MatchState s = State.Value;
        SetControlLocked(s == MatchState.Countdown || s == MatchState.Goal || s == MatchState.OvertimeStart);

        // 動いてよい時は、止めたままになっているプレイヤーがいないか毎フレーム確認する(保険)
        if (!controlLocked) LocalRig.EnsureControl();
    }

    private void SetControlLocked(bool locked)
    {
        if (controlLocked == locked) return;
        controlLocked = locked;
        LocalRig.SetControl(!locked);
    }

    // ---------------- ホスト側の進行 ----------------

    private void ServerUpdate()
    {
        int players = NetworkManager.ConnectedClientsIds.Count;
        if (players < 2)
        {
            if (State.Value != MatchState.Waiting)
            {
                State.Value = MatchState.Waiting;
                if (NetBall.Instance != null) NetBall.Instance.SetFrozen(false);
            }
            waitTimer = 0f;
            return;
        }

        switch (State.Value)
        {
            case MatchState.Waiting:
                waitTimer += Time.deltaTime;
                if (waitTimer >= startDelaySeconds)
                {
                    if (practiceSeconds > 0) StartPractice();
                    else StartMatch();
                }
                break;

            case MatchState.Practice:
                timeLeft -= Time.deltaTime;
                SetIfChanged(SecondsLeft, Mathf.Max(0, Mathf.CeilToInt(timeLeft)));
                // 時間切れ、またはホストがスキップ → 点を 0 に戻して、スタート位置から 3・2・1 → 試合
                if (timeLeft <= 0f || (allowSkipPractice && NetInput.RematchPressed()))
                {
                    Debug.Log("[Match] 練習終了 → 試合へ");
                    StartMatch();
                }
                break;

            case MatchState.Countdown:
                stateTimer -= Time.deltaTime;
                SetIfChanged(CountdownLeft, Mathf.Max(0, Mathf.CeilToInt(stateTimer)));
                if (stateTimer <= 0f)
                {
                    if (NetBall.Instance != null) NetBall.Instance.SetFrozen(false);
                    State.Value = MatchState.Playing;
                }
                break;

            case MatchState.Playing:
                if (timeLeft > 0f)
                {
                    timeLeft -= Time.deltaTime;
                    SetIfChanged(SecondsLeft, Mathf.Max(0, Mathf.CeilToInt(timeLeft)));
                    if (timeLeft <= 0f)
                    {
                        // 時間切れ
                        if (BlueScore.Value != RedScore.Value) Finish();
                        else if (!Overtime.Value && overtimeSeconds > 0) StartOvertime(); // 同点 → 延長戦へ
                        else Finish(); // 延長でも同点(または延長なし) = 引き分け
                    }
                }
                break;

            case MatchState.Goal:
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f)
                {
                    // 延長中のゴール(ゴールデンゴール)= 決着
                    if (timeLeft <= 0f || (Overtime.Value && overtimeGoldenGoal)) Finish();
                    else Kickoff();
                }
                break;

            case MatchState.OvertimeStart:
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f) Kickoff(); // スタート位置に戻して 3・2・1 → 延長戦
                break;

            case MatchState.Finished:
                if (string.IsNullOrEmpty(resultSceneName))
                {
                    // シーン名が空: 移動せず、その場で再戦
                    if (NetInput.RematchPressed()) StartMatch();
                }
                else if (!leaving)
                {
                    stateTimer -= Time.deltaTime;
                    if (stateTimer <= 0f)
                    {
                        leaving = true;
                        NetworkManager.SceneManager.LoadScene(resultSceneName, LoadSceneMode.Single);
                    }
                }
                break;
        }
    }

    /// <summary>試合の前の練習時間。動ける・ボールも触れる。点は数えない。</summary>
    private void StartPractice()
    {
        Debug.Log("[Match] 練習開始 " + practiceSeconds + "秒");
        BlueScore.Value = 0;
        RedScore.Value = 0;
        Overtime.Value = false;
        timeLeft = practiceSeconds;
        SecondsLeft.Value = practiceSeconds;
        if (NetBall.Instance != null)
        {
            NetBall.Instance.ResetBall();
            NetBall.Instance.SetFrozen(false);
        }
        State.Value = MatchState.Practice;
    }

    private void StartMatch()
    {
        BlueScore.Value = 0;
        RedScore.Value = 0;
        Overtime.Value = false;
        timeLeft = matchSeconds;
        SecondsLeft.Value = matchSeconds;
        Kickoff();
    }

    /// <summary>時間切れで同点。OVERTIME! を少し見せてから、延長戦のキックオフへ。</summary>
    private void StartOvertime()
    {
        Debug.Log("[Match] 同点で時間切れ → 延長戦 " + overtimeSeconds + "秒");
        if (NetBall.Instance != null) NetBall.Instance.SetFrozen(true);
        Overtime.Value = true;
        timeLeft = overtimeSeconds;
        SecondsLeft.Value = overtimeSeconds;
        stateTimer = overtimeNoticeSeconds;
        State.Value = MatchState.OvertimeStart;
    }

    private void Kickoff()
    {
        Debug.Log("[Match] Kickoff(ボールと全員をスタート位置へ)");
        if (NetBall.Instance != null)
        {
            NetBall.Instance.ResetBall();
            NetBall.Instance.SetFrozen(true);
        }
        ResetPositionsRpc();
        stateTimer = countdownSeconds;
        CountdownLeft.Value = Mathf.CeilToInt(countdownSeconds);
        State.Value = MatchState.Countdown;
    }

    private void Finish()
    {
        if (NetBall.Instance != null) NetBall.Instance.SetFrozen(true);
        stateTimer = resultDelaySeconds;
        leaving = false;
        State.Value = MatchState.Finished;
    }

    /// <summary>ゴールが決まった(NetGoal から呼ばれる。ホストのみ)。</summary>
    public void ServerGoal(int scoringTeam)
    {
        if (!IsSpawned || !IsServer) return;

        // 練習中のゴール: 点は入れず、ボールを中央に戻すだけ
        if (State.Value == MatchState.Practice)
        {
            Debug.Log("[Match] 練習中のゴール(点は数えない)team=" + scoringTeam);
            if (NetBall.Instance != null) NetBall.Instance.ResetBall();
            return;
        }

        if (State.Value != MatchState.Playing) return;

        if (scoringTeam == 0) BlueScore.Value = BlueScore.Value + 1;
        else RedScore.Value = RedScore.Value + 1;

        LastScorer.Value = scoringTeam;
        Debug.Log("[Match] ゴール team=" + scoringTeam + " BLUE " + BlueScore.Value + " - " + RedScore.Value + " RED");
        stateTimer = goalPauseSeconds;
        State.Value = MatchState.Goal;
    }

    private static void SetIfChanged(NetworkVariable<int> v, int value)
    {
        if (v.Value != value) v.Value = value;
    }

    // ---------------- 全員で実行 ----------------

    /// <summary>各自が自分のプレイヤーをスタート位置へ戻す。</summary>
    [Rpc(SendTo.Everyone)]
    private void ResetPositionsRpc()
    {
        Debug.Log("[Match] スタート位置へ戻る合図を受信 team=" + LocalTeam);
        TeleportToSpawn();
    }

    private void TeleportToSpawn()
    {
        Transform spawn = LocalTeam == 0 ? blueSpawn : redSpawn;
        if (spawn != null) LocalRig.Teleport(spawn);
        else Debug.LogWarning("[Match] スタート位置(" + (LocalTeam == 0 ? "Blue Spawn" : "Red Spawn") + ")が空、または消えている");
    }
}