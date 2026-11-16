using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 両スティックを上に倒すとウィリー(機首上げ)。
/// ウィリー中にブーストを押すと、前上方へ飛び出す。
/// VRPlayerController と同じオブジェクトに付ける。
/// </summary>
public class HoverWheelie : MonoBehaviour
{
    [Header("見た目")]
    [SerializeField] private Transform visual;              // 傾けるモデル(ボード/キャラの親)
    [SerializeField] private float maxWheelieAngle = 15f;    // 最大ウィリー角度(度)
    [SerializeField] private float wheelieSpeed = 4f;        // 立ち上がる/戻る速さ

    [Header("入力")]
    [SerializeField, Range(0.1f, 1f)] private float stickThreshold = 0.3f;

    [Header("ウィリー発射")]
    [SerializeField, Range(0.1f, 1f)] private float launchThreshold = 0.6f; // これ以上で発射可能
    [SerializeField] private float launchSpeed = 7f;         // 初速(m/s)
    [SerializeField] private float launchAngleFromUp = 35f;  // 真上から前へ倒す角度(度)

    public float Amount { get; private set; }  // 0〜1

    private float appliedAngle;

    // 両スティックの上入力の小さい方(0〜1)
    private float ReadInput()
    {
        float l = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick, OVRInput.Controller.LTouch).y;
        float r = OVRInput.Get(OVRInput.Axis2D.SecondaryThumbstick, OVRInput.Controller.RTouch).y;
        float v = Mathf.Clamp01(Mathf.Min(l, r));
        if (v < stickThreshold) v = 0f;

        if (PcWheelieHeld()) v = 1f;   // PC確認用: Rキー
        return v;
    }

    // 毎フレーム呼ぶ。接地中だけウィリーできる
    public void Tick(bool grounded)
    {
        float target = grounded ? ReadInput() : 0f;
        Amount = Mathf.MoveTowards(Amount, target, wheelieSpeed * Time.deltaTime);

        if (visual == null) return;
        float newAngle = Amount * maxWheelieAngle;
        visual.Rotate(-(newAngle - appliedAngle), 0f, 0f, Space.Self); // 前回分を引いて差分だけ回す
        appliedAngle = newAngle;
    }

    // ブーストを押した瞬間に呼ぶ。発射できたら true と初速ベクトルを返す
    public bool TryLaunch(bool grounded, Vector3 forwardFlat, out Vector3 velocity)
    {
        velocity = Vector3.zero;
        if (!grounded || Amount < launchThreshold) return false;

        float a = launchAngleFromUp * Mathf.Deg2Rad;
        velocity = (Vector3.up * Mathf.Cos(a) + forwardFlat * Mathf.Sin(a)) * launchSpeed;
        Amount = 0f;
        return true;
    }

    private static bool PcWheelieHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.rKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(KeyCode.R);
#else
        return false;
#endif
    }
}