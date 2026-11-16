using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 相手の画面に映る「自分の分身」。NetworkManager の Player Prefab に指定する。
///
/// 自分の分身(IsOwner): シーンの自分のプレイヤー(LocalRig)の位置・向きを毎フレームコピーする。
///                      それを NetworkTransform(Authority Mode = Owner)が相手に送る。
/// 相手の分身          : NetworkTransform が動かすので、このスクリプトは速度を測るだけ。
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

    [Header("アニメーション(任意)")]
    [SerializeField] private Animator animator;
    [Tooltip("この速度で Speed=1 になる")]
    [SerializeField] private float animRefSpeed = 2.5f;

    private Vector3 lastPos;
    private bool hasLastPos;
    private bool hasSpeedParam;

    /// <summary>0 = BLUE(ホスト) / 1 = RED(参加した側)</summary>
    public int Team
    {
        get { return OwnerClientId == Unity.Netcode.NetworkManager.ServerClientId ? 0 : 1; }
    }

    public Vector3 Velocity { get; private set; }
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
        Velocity = Vector3.zero;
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

        if (IsOwner) FollowLocalRig();
        else if (visualRoot != null)
        {
            // マッチング画面(MatchManager が無いシーン)では相手の分身を見せない
            bool show = MatchManager.Instance != null;
            if (visualRoot.activeSelf != show) visualRoot.SetActive(show);
        }

        // 速度を位置の変化から測る(ボールを弾く強さに使う)
        float dt = Time.deltaTime;
        if (hasLastPos && dt > 0.0001f)
        {
            Vector3 raw = (transform.position - lastPos) / dt;
            // 瞬間移動(リスポーン)を速度として拾わない
            if (raw.sqrMagnitude > 60f * 60f) raw = Vector3.zero;
            Velocity = Vector3.Lerp(Velocity, raw, 1f - Mathf.Exp(-15f * dt));
        }
        lastPos = transform.position;
        hasLastPos = true;

        if (hasSpeedParam && animator != null && animator.gameObject.activeInHierarchy)
        {
            Vector3 flat = new Vector3(Velocity.x, 0f, Velocity.z);
            animator.SetFloat("Speed", Mathf.Clamp01(flat.magnitude / Mathf.Max(0.01f, animRefSpeed)));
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