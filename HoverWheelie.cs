using UnityEngine;

public class HoverWheelie : MonoBehaviour
{
    [Header("Wheelie")]
    public float maxWheelieAngle = 25f;      // 立ち上がる最大角度
    public float wheelieSpeed = 6f;          // 立ち上がる/戻る速さ
    public float wheelieThreshold = 0.6f;    // これ以上でブースト発射可能
    public float wheelieJumpForce = 9f;      // 発射の初速(m/s)
    public float wheelieThrusterTilt = 0.8f; // 噴射方向を前に倒す割合(0〜1)

    public float Amount { get; private set; }   // 0〜1

    float appliedAngle;   // 前フレームで visual に掛けたピッチ(度)

    // 両スティック上入力の小さい方を 0〜1 で返す
    float ReadInput()
    {
        // PC仮実装: Qキー長押し
        float v = Input.GetKey(KeyCode.Q) ? 1f : 0f;

        // Quest対応時はこちらに差し替え(Meta XR SDK)
        // float l = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick).y;
        // float r = OVRInput.Get(OVRInput.Axis2D.SecondaryThumbstick).y;
        // v = Mathf.Clamp01(Mathf.Min(l, r));

        return v;
    }

    // PlayerController の法線追従で visual の回転を決めた「後」に呼ぶ
    public void Tick(bool grounded, Transform visual)
    {
        float target = grounded ? ReadInput() : 0f;
        Amount = Mathf.MoveTowards(Amount, target, wheelieSpeed * Time.fixedDeltaTime);

        if (visual == null) return;

        // 前回のピッチを打ち消してから、新しいピッチを掛ける(累積を防ぐ)
        float newAngle = Amount * maxWheelieAngle;
        float delta = newAngle - appliedAngle;
        visual.Rotate(-delta, 0f, 0f, Space.Self);   // 機首上げ(ボードの右軸まわり)
        appliedAngle = newAngle;
    }

    // ジャンプ/噴射ボタンを押した瞬間に呼ぶ。発射したら true
    public bool TryLaunch(bool grounded, Vector3 normal, Rigidbody rb)
    {
        if (!grounded || Amount < wheelieThreshold) return false;

        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, normal).normalized;
        float a = Amount * maxWheelieAngle * Mathf.Deg2Rad * wheelieThrusterTilt;
        Vector3 dir = (normal * Mathf.Cos(a) + fwd * Mathf.Sin(a)).normalized;

#if UNITY_6000_0_OR_NEWER
        rb.linearVelocity += dir * wheelieJumpForce;
#else
        rb.velocity += dir * wheelieJumpForce;
#endif
        Amount = 0f;
        return true;
    }
}