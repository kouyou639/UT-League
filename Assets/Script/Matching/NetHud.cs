using TMPro;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 対戦の表示(接続メニュー、スコア、残り時間、カウントダウン、勝敗)。
/// ゲームのシーンに1つだけ付ける。
///
/// ・Text: お知らせ用(WAITING / GOAL! / YOU WIN! など)
/// ・My Score Text / Enemy Score Text: もともとある点数の UI。割り当てると、そこに数字だけを書く
/// ・Time Text: もともとある残り時間の UI(あれば)
/// 点数や時間の UI を割り当てた分は、Text のほうには出さない(二重にならない)。
///
/// TextMeshPro の標準フォントは日本語が出ないので、表示は英数字だけにしている。
/// 「あそんでくれてありがとう」は別のシーン(ResultScreen)が表示する。
/// </summary>
public class NetHud : MonoBehaviour
{
    [Header("お知らせ(WAITING / GOAL! / YOU WIN! など)")]
    [SerializeField] private TMP_Text text;

    [Header("もともとある UI(空でもよい)")]
    [Tooltip("自分の点数を出すテキスト。数字だけを書く")]
    [SerializeField] private TMP_Text myScoreText;
    [Tooltip("相手の点数を出すテキスト。数字だけを書く")]
    [SerializeField] private TMP_Text enemyScoreText;
    [Tooltip("残り時間を出すテキスト(2:45 の形)。延長中と残り10秒からは赤くなる")]
    [SerializeField] private TMP_Text timeText;

    [Header("練習時間の表示")]
    [Tooltip("練習中に出す操作のヒント(英数字のみ。改行は Shift+Enter)。空なら出さない")]
    [TextArea(2, 4)]
    [SerializeField] private string practiceHint = "STICK: MOVE   A: JUMP\nHIT THE BALL INTO THE GOAL!";

    private string shown;
    private int shownMine = -1;
    private int shownEnemy = -1;
    private string shownClock;

    private void Update()
    {
        UpdateOwnUI();

        if (text == null) return;

        string s = Build();
        if (s != shown)
        {
            shown = s;
            text.text = s;
        }
    }

    private static bool InMatch(out MatchManager m)
    {
        NetworkManager nm = NetworkManager.Singleton;
        m = MatchManager.Instance;
        bool inSession = nm != null && nm.IsListening && (nm.IsServer || nm.IsConnectedClient);
        return inSession && m != null && m.IsSpawned;
    }

    private static string Clock(MatchManager m)
    {
        int sec = Mathf.Max(0, m.SecondsLeft.Value);
        string clock = (sec / 60) + ":" + (sec % 60).ToString("00");
        // 延長中と、残り10秒からは赤くする
        return (m.Overtime.Value || sec <= 10) ? "<color=#FF5555>" + clock + "</color>" : clock;
    }

    // もともとある UI に点数と時間を書く
    private void UpdateOwnUI()
    {
        MatchManager m;
        if (!InMatch(out m)) return;

        int mine = m.LocalTeam == 0 ? m.BlueScore.Value : m.RedScore.Value;
        int enemy = m.LocalTeam == 0 ? m.RedScore.Value : m.BlueScore.Value;

        if (mine != shownMine)
        {
            shownMine = mine;
            if (myScoreText != null) myScoreText.text = mine.ToString();
        }
        if (enemy != shownEnemy)
        {
            shownEnemy = enemy;
            if (enemyScoreText != null) enemyScoreText.text = enemy.ToString();
        }

        if (timeText != null)
        {
            // 試合が始まる前は時間を出さない
            string clock = m.State.Value == MatchState.Waiting ? "" : Clock(m);
            if (clock != shownClock)
            {
                shownClock = clock;
                timeText.text = clock;
            }
        }
    }

    private string Build()
    {
        MatchManager m;
        if (!InMatch(out m))
        {
            NetLauncher launcher = NetLauncher.Instance;
            return launcher != null ? launcher.Status : "";
        }

        bool ownScore = myScoreText != null || enemyScoreText != null;
        bool ownTime = timeText != null;

        string you = m.LocalTeam == 0 ? "BLUE" : "RED";
        string score = "BLUE " + m.BlueScore.Value + " - " + m.RedScore.Value + " RED";

        // もともとある UI に出している分は、ここには書かない
        string top = ownScore ? "" : score;
        if (!ownTime) top += (top.Length > 0 ? "   " : "") + Clock(m);
        string header = (top.Length > 0 ? top + "\n" : "") + "YOU: " + you;

        switch (m.State.Value)
        {
            case MatchState.Waiting:
                return "WAITING FOR PLAYER 2...\nYOU: " + you;

            case MatchState.Countdown:
                return header + "\n<size=200%>" + Mathf.Max(1, m.CountdownLeft.Value) + "</size>";

            case MatchState.Playing:
                return header;

            case MatchState.Practice:
            {
                // 練習中は点数を出さない(数えていないので)。残り時間は出す
                string practiceTop = ownTime ? "" : Clock(m) + "\n";
                string hint = string.IsNullOrEmpty(practiceHint) ? "" : "\n" + practiceHint;
                string skip = m.LocalTeam == 0 ? "\n<size=70%>HOST: PRESS X TO START</size>" : "";
                return practiceTop + "<size=150%>PRACTICE</size>\n<size=80%>GOALS DON'T COUNT</size>" + hint + skip;
            }

            case MatchState.Goal:
                return header + "\n<size=200%>GOAL!</size>\n" + (m.LastScorer.Value == 0 ? "BLUE" : "RED");

            case MatchState.OvertimeStart:
                return header + "\n<size=200%>OVERTIME!</size>"
                    + (m.OvertimeGoldenGoal ? "\nNEXT GOAL WINS" : "");

            case MatchState.Finished:
            {
                // MatchEndEffect があれば、ホイッスルのあとの「間」が終わるまで勝敗は出さない
                MatchEndEffect fx = MatchEndEffect.Instance;
                if (fx != null && !fx.ResultRevealed)
                    return (ownScore ? "" : score + "\n") + "<size=200%>TIME UP!</size>";

                // 勝敗はここで出す。そのあと MatchManager が「ありがとう」画面のシーンへ移動させる
                int mine = m.LocalTeam == 0 ? m.BlueScore.Value : m.RedScore.Value;
                int theirs = m.LocalTeam == 0 ? m.RedScore.Value : m.BlueScore.Value;
                string result = mine > theirs ? "<color=#FFD933>YOU WIN!</color>"
                    : (mine < theirs ? "<color=#99BFFF>YOU LOSE...</color>" : "DRAW");
                return (ownScore ? "" : score + "\n") + "<size=200%>" + result + "</size>";
            }
        }
        return header;
    }
}