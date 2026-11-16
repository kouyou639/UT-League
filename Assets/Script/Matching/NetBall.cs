using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

/// <summary>
/// 対戦用ボール。物理はホスト(サーバー)だけが計算し、NetworkTransform で全員に同期する。
///
/// プレイヤーは CharacterController なので、普通の物理ではボールを押せない。
/// そこでホスト側で「プレイヤーの当たり判定の球」と「ボール」の重なりを毎フレーム調べ、
/// プレイヤーの速度に応じてボールを弾く。
///
/// 構成: NetworkObject + NetworkTransform(Authority Mode = Server)+ Rigidbody + NetworkRigidbody
///       + SphereCollider + NetBall。シーンに直接置く。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(NetworkTransform))]
[RequireComponent(typeof(NetworkRigidbody))]
public class NetBall : NetworkBehaviour
{
    public static NetBall Instance { get; private set; }

    [Header("弾かれ方")]
    [Tooltip("プレイヤーの速度をどれだけボールに伝えるか")]
    [SerializeField] private float hitPower = 1.3f;
    [Tooltip("当たった時の最低の速さ(ゆっくり触れても少しは転がる)")]
    [SerializeField] private float minHitSpeed = 2.5f;
    [Tooltip("当てた時にボールが浮く量")]
    [SerializeField] private float lift = 0.25f;
    [SerializeField] private float maxSpeed = 30f;

    [Header("場外に落ちた時")]
    [SerializeField] private float fallResetY = -20f;

    private Rigidbody rb;
    private Collider col;
    private NetworkTransform netTransform;
    private Vector3 startPos;
    private float radius = 0.5f;
    private float ignoreTimer;

    private void Awake()
    {
        Instance = this;
        rb = GetComponent<Rigidbody>();
        col = GetComponent<Collider>();
        netTransform = GetComponent<NetworkTransform>();
        startPos = transform.position;

        SphereCollider sphere = col as SphereCollider;
        if (sphere != null)
        {
            Vector3 s = transform.lossyScale;
            radius = sphere.radius * Mathf.Max(s.x, Mathf.Max(s.y, s.z));
        }
    }

    public override void OnDestroy()
    {
        if (Instance == this) Instance = null;
        base.OnDestroy();
    }

    private void Update()
    {
        // 自分のプレイヤー(CharacterController)がボールに引っかからないようにする。
        // Collider を無効→有効にすると設定が消えるので、定期的に掛け直す。
        ignoreTimer -= Time.deltaTime;
        if (ignoreTimer <= 0f)
        {
            ignoreTimer = 0.5f;
            CharacterController cc = LocalRig.CharacterController;
            if (cc != null && col != null) Physics.IgnoreCollision(col, cc, true);
        }
    }

    private void FixedUpdate()
    {
        if (!IsSpawned || !IsServer) return;
        if (rb.constraints == RigidbodyConstraints.FreezeAll) return;

        if (rb.position.y < fallResetY)
        {
            ResetBall();
            return;
        }

        for (int i = 0; i < NetAvatar.All.Count; i++)
        {
            NetAvatar a = NetAvatar.All[i];
            if (a == null || !a.IsSpawned) continue;
            HitBy(a);
        }

        Vector3 v = rb.linearVelocity;
        if (v.sqrMagnitude > maxSpeed * maxSpeed) rb.linearVelocity = v.normalized * maxSpeed;
    }

    private void HitBy(NetAvatar a)
    {
        Vector3 center = a.HitCenterWorld;
        Vector3 diff = rb.position - center;
        float reach = radius + a.HitRadius;
        float dist = diff.magnitude;
        if (dist >= reach) return;

        Vector3 n = dist > 0.001f ? diff / dist : Vector3.up;

        // プレイヤーがボールに近づいている速さ
        Vector3 v = rb.linearVelocity;
        float closing = Vector3.Dot(a.Velocity - v, n);
        if (closing > 0f)
        {
            float push = Mathf.Max(closing * hitPower, minHitSpeed);
            v += n * push + Vector3.up * (lift * closing);
            rb.linearVelocity = v;
        }

        // めり込みを解消
        rb.position += n * (reach - dist);
    }

    /// <summary>ボールを中央に戻す(ホストのみ)。</summary>
    public void ResetBall()
    {
        if (!IsSpawned || !IsServer) return;

        RigidbodyConstraints keep = rb.constraints;
        rb.constraints = RigidbodyConstraints.None;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.constraints = keep;

        rb.position = startPos;
        transform.position = startPos;
        // 相手側で「中央まで滑って戻る」ように見えないよう、補間なしで飛ばす
        netTransform.Teleport(startPos, Quaternion.identity, transform.localScale);
    }

    /// <summary>ボールを止める/動かす(ホストのみ)。</summary>
    public void SetFrozen(bool frozen)
    {
        if (!IsSpawned || !IsServer) return;
        rb.constraints = frozen ? RigidbodyConstraints.FreezeAll : RigidbodyConstraints.None;
    }
}