using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 相手の画面に映る「自分の分身」。NetworkManager の Player Prefab に指定する。
///
/// 自分の分身(IsOwner): シーンの自分のプレイヤー(LocalRig)の位置・向きを毎フレームコピーする。
///                      それを NetworkTransform(Authority Mode = Owner)が相手に送る。
/// 相手の分身          : NetworkTransform が動かす。
///
/// --- 速度の扱い(2026-11-17 修正)---
/// 以前は、ホストが「相手の分身の位置の変化」から速度を測っていた。
/// しかし相手の分身を動かしているのは NetworkTransform で、通信のガタつきを消すために
/// 位置を補間(なめらか化)している。補間後の位置から速度を測ると実際より小さい値になり、
/// さらに下の Lerp でもう一段なまされるので、二重に鈍っていた。
/// その結果、参加側(RED)がボールを弾く力だけが弱くなっていた。
///
/// 修正: 持ち主が自分で測った正確な速度を NetworkVariable でホストへ送り、
///       ホストは相手の分身についてはその値を読む。補間を経由しないので正確。
///
/// プレハブ構成: NetworkObject + NetworkTransform(Owner) + NetAvatar、子に見た目(ボード+キャラ)。
/// Collider は付けない(付けると自分のプレイヤーが引っかかる)。
///
/// 見た目はチームで切り替える: Visual の中に青用(Blue Look)と赤用(Red Look)を両方入れておくと、
/// 持ち主が BLUE(ホスト)なら青、RED(参加した側)なら赤だけが表示される。
/// </summary>
public class NetAvatar : NetworkBehaviour
{
    public static readonly List<NetAvatar> All = new List<NetAvatar>();

    [Header("見た目")]
    [Tooltip("ボード+キャラの見た目をまとめた子オブジェクト")]
    [SerializeField] private GameObject visualRoot;
    [Tooltip("自分の分身は隠す(自分のプレイヤー側に見た目があるので二重になるのを防ぐ)")]
    [SerializeField] private bool hideOwnVisual = true;
    [Tooltip("BLUE(ホスト)の時だけ表示する見た目")]
    [SerializeField] private GameObject blueLook;
    [Tooltip("RED(参加した側)の時だけ表示する見た目")]
    [SerializeField] private GameObject redLook;

    [Header("ボールとの当たり判定(球)")]
    [SerializeField] private Vector3 hitCenter = new Vector3(0f, 0.6f, 0f);
    [SerializeField] private float hitRadius = 0.9f;

    [Header("速度の同期")]
    [Tooltip("速度のなまし具合。大きいほど反応が速い(ホスト・参加側で共通)")]
    [SerializeField] private float velocitySmoothing = 15f;
    [Tooltip("この差(m/s)より大きく変わった時だけホストへ送る。通信量を減らすため")]
    [SerializeField] private float velocitySendThreshold = 0.1f;

    [Header("アニメーション(任意)")]
    [SerializeField] private Animator animator;
    [Tooltip("この速度で Speed=1 になる")]
    [SerializeField] private float animRefSpeed = 2.5f;

    /// <summary>
    /// 持ち主が測った速度。持ち主だけが書き込み、全員が読める。
    /// ホストはこれを読んでボールを弾く強さを決める。
    /// </summary>
    private readonly NetworkVariable<Vector3> netVelocity = new NetworkVariable<Vector3>(
        Vector3.zero,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner);

    private Vector3 localVelocity;
    private Vector3 lastPos;
    private bool hasLastPos;
    private bool hasSpeedParam;

    /// <summary>0 = BLUE(ホスト) / 1 = RED(参加した側)</summary>
    public int Team
    {
        get { return OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId ? 0 : 1; }
    }

    /// <summary>
    /// 自分の分身なら自分で測った値、相手の分身なら持ち主から届いた値を返す。
    /// 相手の分身の位置から測り直さないのは、NetworkTransform の補間で
    /// 実際より小さい値になってしまうため。
    /// </summary>
    public Vector3 Velocity
    {
        get { return IsOwner ? localVelocity : netVelocity.Value; }
    }

    public float HitRadius { get { return hitRadius; } }
    public Vector3 HitCenterWorld { get { return transform.TransformPoint(hitCenter); } }

    public override void OnNetworkSpawn()
    {
        if (!All.Contains(this)) All.Add(this);

        // 持ち主のチームに合わせて見た目を切り替える
        if (blueLook != null) blueLook.SetActive(Team == 0);
        if (redLook != null) redLook.SetActive(Team == 1);

        if (IsOwner)
        {
            FollowLocalRig();
            if (hideOwnVisual && visualRoot != null) visualRoot.SetActive(false);
        }

        // 表示されている側(青か赤)の Animator を使う
        GameObject look = Team == 0 ? blueLook : redLook;
        if (animator == null && look != null) animator = look.GetComponentInChildren<Animator>(true);
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        hasSpeedParam = false;
        if (animator != null)
        {
            animator.applyRootMotion = false;
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                if (p.name == "Speed" && p.type == AnimatorControllerParameterType.Float) hasSpeedParam = true;
            }
        }

        hasLastPos = false;
        localVelocity = Vector3.zero;
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
    }

    public override void OnDestroy()
    {
        All.Remove(this);
        base.OnDestroy();
    }

    private void LateUpdate()
    {
        if (!IsSpawned) return;

        if (IsOwner)
        {
            FollowLocalRig();
        }
        else if (visualRoot != null)
        {
            // マッチング画面(MatchManager が無いシーン)では相手の分身を見せない
            bool show = MatchManager.Instance != null;
            if (visualRoot.activeSelf != show) visualRoot.SetActive(show);
        }

        // 速度は持ち主だけが測って送る。相手の分身は届いた値をそのまま使う
        if (IsOwner) MeasureAndSendVelocity();

        if (hasSpeedParam && animator != null && animator.gameObject.activeInHierarchy)
        {
            Vector3 v = Velocity;
            Vector3 flat = new Vector3(v.x, 0f, v.z);
            animator.SetFloat("Speed", Mathf.Clamp01(flat.magnitude / Mathf.Max(0.01f, animRefSpeed)));
        }
    }

    /// <summary>
    /// 自分のプレイヤーの実際の位置から速度を測り、変化が大きければホストへ送る。
    /// ここは補間されていない生の位置なので正確。
    /// </summary>
    private void MeasureAndSendVelocity()
    {
        float dt = Time.deltaTime;
        if (hasLastPos && dt > 0.0001f)
        {
            Vector3 raw = (transform.position - lastPos) / dt;
            // 瞬間移動(リスポーン)を速度として拾わない
            if (raw.sqrMagnitude > 60f * 60f) raw = Vector3.zero;
            float k = 1f - Mathf.Exp(-Mathf.Max(1f, velocitySmoothing) * dt);
            localVelocity = Vector3.Lerp(localVelocity, raw, k);
        }
        lastPos = transform.position;
        hasLastPos = true;

        float th = Mathf.Max(0.01f, velocitySendThreshold);
        if ((localVelocity - netVelocity.Value).sqrMagnitude > th * th)
        {
            netVelocity.Value = localVelocity;
        }
    }

    private void FollowLocalRig()
    {
        Transform rig = LocalRig.Transform;
        if (rig != null) transform.SetPositionAndRotation(rig.position, rig.rotation);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.TransformPoint(hitCenter), hitRadius);
    }
}