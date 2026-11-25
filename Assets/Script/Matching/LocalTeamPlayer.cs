using Unity.Netcode;
using UnityEngine;

/// <summary>
/// ゲームのシーンに置いた2人のプレイヤー(Player と enemy)のうち、
/// 「この端末で操作するのはどっちか」をチームで決める。
///
///   ホスト(BLUE)の端末   → Team = 0 のものを操作。Team = 1 のものは止める
///   参加した側(RED)の端末 → Team = 1 のものを操作。Team = 0 のものは止める
///
/// 使い方: Player(VRPlayerController が付いたオブジェクト)に付けて Team = 0、
///         enemy に付けて Team = 1。
///
/// 止めた側は、オブジェクトごと非表示にする(初期設定)。
/// こうしないと、VR で両方の OVRCameraRig が動いて、ヘッドセットに映るカメラや
/// スティックで動くキャラが入れ替わってしまう。相手の姿は NetAvatar(分身)で見える。
///
/// 接続せずにゲームのシーンを直接再生した時は Offline Team のほうを操作する
/// (enemy を1人で試したい時は、enemy の Offline Team を 1 にする)。
/// </summary>
[DefaultExecutionOrder(-1000)] // 他のスクリプトや LocalRig より先に決める
[DisallowMultipleComponent]
public class LocalTeamPlayer : MonoBehaviour
{
    [Tooltip("0 = BLUE(ホストが操作) / 1 = RED(参加した側が操作)")]
    [SerializeField] private int team = 0;

    [Tooltip("接続していない時(ゲームのシーンを直接再生した時)に操作するチーム。Player と enemy で同じ値にする")]
    [SerializeField] private int offlineTeam = 0;

    [Tooltip("操作しない側をオブジェクトごと非表示にする。オフにすると、カメラ・音・操作だけ止める")]
    [SerializeField] private bool hideWhenNotMine = true;

    private static int offlineTeamShared = 0;

    public int Team { get { return team; } }

    /// <summary>この端末のチーム。接続していなければ Offline Team。</summary>
    public static int LocalTeam
    {
        get
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.IsListening) return nm.IsServer ? 0 : 1;
            return offlineTeamShared;
        }
    }

    /// <summary>このプレイヤーがこの端末で操作するものか。LocalTeamPlayer が付いていなければ false。</summary>
    public static bool IsMine(Component player)
    {
        if (player == null) return false;
        LocalTeamPlayer t = player.GetComponent<LocalTeamPlayer>();
        return t != null && t.team == LocalTeam;
    }

    private void Awake()
    {
        offlineTeamShared = offlineTeam;
        Apply();
    }

    private void Apply()
    {
        bool mine = team == LocalTeam;
        Debug.Log("[LocalTeamPlayer] " + name + "(Team " + team + ")は この端末(Team " + LocalTeam + ")で "
            + (mine ? "操作する" : "操作しない"), this);

        if (!mine)
        {
            if (hideWhenNotMine)
            {
                gameObject.SetActive(false);
            }
            else
            {
                // 見た目は残して、カメラ・音・操作だけ止める
                foreach (Camera c in GetComponentsInChildren<Camera>(true)) c.enabled = false;
                foreach (AudioListener a in GetComponentsInChildren<AudioListener>(true)) a.enabled = false;
                foreach (VRPlayerController p in GetComponentsInChildren<VRPlayerController>(true)) p.enabled = false;
            }
        }

        LocalRig.Refresh();
    }
}
