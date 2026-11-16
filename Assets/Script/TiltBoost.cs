using UnityEngine;

// Player(Rigidbodyがあるオブジェクト)に追加する。
// 空中で傾けてブースト → ボードの上方向(visual.up)へ噴射する。
public class TiltBoost : MonoBehaviour
{
    [Header("参照")]
    public Transform visual;           // 傾ける見た目(今のスクリプトと同じものを割り当て)
    public LayerMask groundMask;       // 地面のLayer
    public float groundCheckDistance = 1.5f;

    [Header("傾き")]
    public float maxTilt = 80f;
    public float tiltSmoothing = 12f;
    public float tiltReturnSpeed = 6f;

    [Header("ブースト")]
    public float boostAcceleration = 28f;  // 重力より大きくする
    public float boostMaxSpeed = 35f;
    public float maxFuel = 3f;
    public float fuelDrain = 1f;
    public float fuelRecover = 1.5f;

    Rigidbody rb;
    float fuel, pitch, roll;

    void Awake() { rb = GetComponent<Rigidbody>(); fuel = maxFuel; }

    bool IsGrounded() =>
        Physics.Raycast(transform.position, Vector3.down, groundCheckDistance, groundMask);

    // ---- 入力(Quest対応はここだけ) ----
    void ReadInput(out float targetPitch, out float targetRoll, out bool boost)
    {
#if UNITY_EDITOR
        // PC確認用: マウスY+Q/E、Spaceでブースト
        targetPitch = Mathf.Clamp(pitch + Input.GetAxis("Mouse Y") * 3f, -maxTilt, maxTilt);
        targetRoll  = Mathf.Clamp(roll + ((Input.GetKey(KeyCode.Q) ? 1f : 0f) - (Input.GetKey(KeyCode.E) ? 1f : 0f)) * 1.5f, -maxTilt, maxTilt);
        boost = Input.GetKey(KeyCode.Space);
#else
        Vector3 e = OVRInput.GetLocalControllerRotation(OVRInput.Controller.RTouch).eulerAngles;
        targetPitch = Mathf.Clamp(Mathf.DeltaAngle(0f, e.x), -maxTilt, maxTilt);
        targetRoll  = Mathf.Clamp(Mathf.DeltaAngle(0f, e.z), -maxTilt, maxTilt);
        boost = OVRInput.Get(OVRInput.Button.PrimaryIndexTrigger, OVRInput.Controller.RTouch);
#endif
    }

    void FixedUpdate()
    {
        if (IsGrounded())
        {
            fuel = Mathf.Min(maxFuel, fuel + fuelRecover * Time.fixedDeltaTime);
            pitch = Mathf.Lerp(pitch, 0f, tiltReturnSpeed * Time.fixedDeltaTime);
            roll  = Mathf.Lerp(roll,  0f, tiltReturnSpeed * Time.fixedDeltaTime);
            return; // 接地中は既存スクリプトに任せる
        }

        ReadInput(out float tp, out float tr, out bool boost);
        pitch = Mathf.Lerp(pitch, tp, tiltSmoothing * Time.fixedDeltaTime);
        roll  = Mathf.Lerp(roll,  tr, tiltSmoothing * Time.fixedDeltaTime);
        visual.localRotation = Quaternion.Euler(pitch, 0f, roll);

        if (boost && fuel > 0f)
        {
            rb.AddForce(visual.up * boostAcceleration, ForceMode.Acceleration);
            fuel -= fuelDrain * Time.fixedDeltaTime;
            Vector3 v = rb.linearVelocity;
            if (v.magnitude > boostMaxSpeed) rb.linearVelocity = v.normalized * boostMaxSpeed;
        }
    }
}