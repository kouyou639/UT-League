using UnityEngine;

/// <summary>
/// ゴール。Is Trigger の Collider を付けて、ゴールの中に置く。
/// ボールが入ったら Scoring Team に1点入る(判定はホストだけが行う)。
/// </summary>
[RequireComponent(typeof(Collider))]
public class NetGoal : MonoBehaviour
{
    [Tooltip("ここにボールが入った時に点が入るチーム。0 = BLUE(ホスト) / 1 = RED(参加した側)")]
    [SerializeField, Range(0, 1)] private int scoringTeam = 0;

    private void Reset()
    {
        Collider c = GetComponent<Collider>();
        if (c != null) c.isTrigger = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        MatchManager m = MatchManager.Instance;
        if (m == null || !m.IsSpawned || !m.IsServer) return;
        if (other.GetComponentInParent<NetBall>() == null) return;
        m.ServerGoal(scoringTeam);
    }
}