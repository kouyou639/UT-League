using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// VR(Meta Quest)とPCの両対応プレイヤー操作(Rigidbody式)。
/// VR : 左スティック=移動(頭の向き基準) / 右スティック=旋回 / Aボタン=ジャンプ / 右トリガー=ブースト(押している間だけ消費)
/// PC : WASD・矢印=移動 / Q,E=旋回 / Space=ジャンプ / 左Ctrl=ブースト
/// ヘッドセットが動作中ならOVRCameraRig、そうでなければMain Cameraを自動で有効にする。
/// VRPlayerController は使わない(チェックを外したままにする)。
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    [Header("参照")]
    [SerializeField] private OVRCameraRig cameraRig;      // 空なら子から自動取得
    [SerializeField] private Camera pcCamera;             // PC確認用のMain Camera(空なら子から自動取得)
    [SerializeField] private Animator animator;           // 任意(空なら子から自動取得)

    [Header("移動")]
    public float moveSpeed = 20f;       // 最高速度
    public float acceleration = 30f;    // 加速の強さ
    public float deceleration = 15f;    // 入力なしのときの減速
    [SerializeField] private float deadZone = 0.15f;

    [Header("旋回")]
    [SerializeField] private bool snapTurn = true;
    [SerializeField] private float snapAngle = 30f;
    [SerializeField] private float smoothTurnSpeed = 90f;   // 度/秒(スナップOFF時、PCのQ/Eもこれ)

    [Header("ジャンプ")]
    public float jumpForce = 7f;

    [Header("接地判定")]
    public LayerMask groundMask = ~0;   // 地面のレイヤー(Playerを除外推奨)
    public float groundCheckDistance = 0.3f;
    public float groundCheckOffset = 0.1f;

    [Header("風船のような落下")]
    public float groundGravityScale = 1f;
    public float airGravityScale = 0.25f;
    public float maxFallSpeed = 3f;

    [Header("ブースト(右トリガー / 左Ctrl)")]
    [SerializeField] private float boostMultiplier = 2.0f;
    public float boostAcceleration = 80f;
    [SerializeField, Range(0.1f, 1f)] private float triggerThreshold = 0.5f;
    [SerializeField] private float boostMax = 100f;
    [SerializeField] private float boostDrainPerSecond = 25f;   // 満タンから約4秒
    [SerializeField] private float boostRegenPerSecond = 15f;
    [SerializeField] private float regenDelay = 1.0f;           // ブースト終了後、回復が始まるまでの待ち時間
    [SerializeField, Range(0f, 1f)] private float reEnableRatio = 0.2f; // 空になった後、ここまで回復したら再使用可
    [SerializeField] private bool drainOnlyWhileMoving = false;
    [SerializeField] private GaugeController boostGaugeUI;      // 2D UIゲージ(使わなければ空)
    [SerializeField] private BoostGaugeDisplay gaugeDisplay;    // 3Dゲージ(空なら自動で探す)

    [Header("ボールへの体当たり")]
    public float hitPower = 10f;

    Rigidbody rb;
    Transform head;

    // 入力(Updateで読み、FixedUpdateで使う)
    Vector2 moveInput;
    float pendingTurn;
    bool jumpRequested;
    bool snapped;

    bool isGrounded;
    bool useVR;

    // ブースト状態
    float boostCurrent;
    float regenTimer;
    bool exhausted;

    // 他スクリプト(UIなど)用
    public bool IsBoosting { get; private set; }
    public float BoostRatio => boostMax > 0f ? boostCurrent / boostMax : 0f;
    public float GaugeRatio => BoostRatio;
    public bool IsGrounded => isGrounded;

    // Unity 6 は linearVelocity、それ以前は velocity
    Vector3 Velocity
    {
#if UNITY_6000_0_OR_NEWER
        get => rb.linearVelocity;
        set => rb.linearVelocity = value;
#else
        get => rb.velocity;
        set => rb.velocity = value;
#endif
    }

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        rb.useGravity = false; // 重力は自前で適用する
        rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

        if (cameraRig == null) cameraRig = GetComponentInChildren<OVRCameraRig>(true);
        if (pcCamera == null) pcCamera = GetComponentInChildren<Camera>(true);
        if (animator == null) animator = GetComponentInChildren<Animator>();

        boostCurrent = boostMax;
        if (boostGaugeUI == null && gaugeDisplay == null)
            gaugeDisplay = FindFirstObjectByType<BoostGaugeDisplay>(FindObjectsInactive.Include);
        UpdateGauge();
    }

    void Start()
    {
        SetupCamera();
    }

    // ヘッドセットが動作中ならVR用カメラ、そうでなければPC用カメラを有効にする
    void SetupCamera()
    {
        useVR = UnityEngine.XR.XRSettings.isDeviceActive;

        if (cameraRig != null) cameraRig.gameObject.SetActive(useVR);
        if (pcCamera != null && (cameraRig == null || pcCamera.transform != cameraRig.centerEyeAnchor))
            pcCamera.gameObject.SetActive(!useVR);

        head = null;
        if (useVR && cameraRig != null) head = cameraRig.centerEyeAnchor;
    }

    void Update()
    {
        // OVRCameraRigが有効になった直後はcenterEyeAnchorがnullのことがあるので毎回確認
        if (useVR && head == null && cameraRig != null) head = cameraRig.centerEyeAnchor;

        ReadMoveInput();
        ReadTurnInput();

        if (OVRInput.GetDown(OVRInput.Button.One) || PcJumpPressed()) jumpRequested = true;

        UpdateBoost(moveInput.sqrMagnitude > 0f);

        if (animator != null)
        {
            animator.SetFloat("Speed", Mathf.Clamp01(new Vector2(Velocity.x, Velocity.z).magnitude / moveSpeed));
            animator.SetBool("IsGround", isGrounded);
        }
    }

    void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;

        CheckGround();
        ApplyTurn();

        if (isGrounded) MoveOnGround(dt);

        HandleJump();
        ApplyGravity();
    }

    // ---------- 入力 ----------
    void ReadMoveInput()
    {
        Vector2 stick = OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick);
        if (stick.magnitude < deadZone) stick = Vector2.zero;
        if (stick == Vector2.zero) stick = PcMoveInput();   // VR入力がなければキーボード
        if (stick.sqrMagnitude > 1f) stick.Normalize();
        moveInput = stick;
    }

    void ReadTurnInput()
    {
        float x = OVRInput.Get(OVRInput.Axis2D.SecondaryThumbstick).x;
        bool fromPc = false;
        if (Mathf.Abs(x) < deadZone) { x = PcTurnInput(); fromPc = true; }

        if (snapTurn && !fromPc)
        {
            if (!snapped && Mathf.Abs(x) > 0.7f)
            {
                pendingTurn += Mathf.Sign(x) * snapAngle;
                snapped = true;
            }
            else if (Mathf.Abs(x) < 0.3f)
            {
                snapped = false;
            }
        }
        else if (Mathf.Abs(x) > deadZone)
        {
            pendingTurn += x * smoothTurnSpeed * Time.deltaTime;
        }
    }

    // ---------- 旋回(VRでは頭の位置を軸に回す) ----------
    void ApplyTurn()
    {
        if (Mathf.Abs(pendingTurn) < 0.001f) return;

        Quaternion q = Quaternion.Euler(0f, pendingTurn, 0f);
        Vector3 pivot = (useVR && head != null) ? head.position : rb.position;
        rb.MovePosition(pivot + q * (rb.position - pivot));
        rb.MoveRotation(q * rb.rotation);
        pendingTurn = 0f;
    }

    // ---------- 接地 ----------
    void CheckGround()
    {
        Vector3 origin = transform.position + Vector3.up * groundCheckOffset;
        isGrounded = Physics.Raycast(origin, Vector3.down,
            groundCheckOffset + groundCheckDistance, groundMask,
            QueryTriggerInteraction.Ignore);
    }

    // ---------- 移動 ----------
    void MoveOnGround(float dt)
    {
        Vector3 vel = Velocity;
        Vector3 planar = new Vector3(vel.x, 0f, vel.z);

        // VRでは頭の向き、PCでは体の向きを基準にする
        Transform basis = (useVR && head != null) ? head : transform;
        Vector3 fwd = Vector3.ProjectOnPlane(basis.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(basis.right, Vector3.up).normalized;

        float maxSpeed = moveSpeed;
        float accel = acceleration;
        if (IsBoosting)
        {
            maxSpeed *= boostMultiplier;
            accel = boostAcceleration;
        }

        Vector3 target = (fwd * moveInput.y + right * moveInput.x) * maxSpeed;
        float rate = moveInput.sqrMagnitude > 0.0001f ? accel : deceleration;
        planar = Vector3.MoveTowards(planar, target, rate * dt);

        Velocity = new Vector3(planar.x, vel.y, planar.z);
    }

    void HandleJump()
    {
        if (jumpRequested && isGrounded)
        {
            Vector3 vel = Velocity;
            Velocity = new Vector3(vel.x, jumpForce, vel.z);
            if (animator != null) animator.SetTrigger("Jump");
        }
        jumpRequested = false;
    }

    void ApplyGravity()
    {
        float scale = isGrounded ? groundGravityScale : airGravityScale;
        rb.AddForce(Physics.gravity * scale, ForceMode.Acceleration);

        // 空中では落下速度に上限をかけて、風船のようにゆっくり降りる
        if (!isGrounded)
        {
            Vector3 vel = Velocity;
            if (vel.y < -maxFallSpeed)
            {
                vel.y = -maxFallSpeed;
                Velocity = vel;
            }
        }
    }

    // ---------- ブースト(押している間だけ消費、離すと回復) ----------
    void UpdateBoost(bool moving)
    {
        bool wantsBoost = OVRInput.Get(OVRInput.Axis1D.SecondaryIndexTrigger) > triggerThreshold;
        if (PcBoostHeld()) wantsBoost = true;

        IsBoosting = wantsBoost && !exhausted && boostCurrent > 0f && (moving || !drainOnlyWhileMoving);

        if (IsBoosting)
        {
            boostCurrent -= boostDrainPerSecond * Time.deltaTime;
            regenTimer = regenDelay;
            if (boostCurrent <= 0f)
            {
                boostCurrent = 0f;
                exhausted = true;
                IsBoosting = false;
            }
        }
        else if (regenTimer > 0f)
        {
            regenTimer -= Time.deltaTime;
        }
        else
        {
            boostCurrent = Mathf.Min(boostMax, boostCurrent + boostRegenPerSecond * Time.deltaTime);
            if (exhausted && BoostRatio >= reEnableRatio) exhausted = false;
        }

        UpdateGauge();
    }

    void UpdateGauge()
    {
        if (boostGaugeUI != null) boostGaugeUI.SetNormalized(BoostRatio);
        if (gaugeDisplay != null) gaugeDisplay.SetRatio(BoostRatio);
    }

    // ---------- ボールへの体当たり ----------
    void OnCollisionEnter(Collision collision)
    {
        if (collision.gameObject.CompareTag("Ball"))
        {
            Rigidbody ballRb = collision.rigidbody;
            if (ballRb != null)
            {
                Vector3 dir = collision.transform.position - transform.position;
                dir.y = 0f;
                ballRb.AddForce(dir.normalized * hitPower, ForceMode.Impulse);
            }
        }
    }

    // ---------- PC確認用のキーボード入力(新Input System / 旧Input Manager両対応) ----------
    static Vector2 PcMoveInput()
    {
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k == null) return Vector2.zero;
        float x = (k.dKey.isPressed || k.rightArrowKey.isPressed ? 1f : 0f) - (k.aKey.isPressed || k.leftArrowKey.isPressed ? 1f : 0f);
        float y = (k.wKey.isPressed || k.upArrowKey.isPressed ? 1f : 0f) - (k.sKey.isPressed || k.downArrowKey.isPressed ? 1f : 0f);
        return new Vector2(x, y);
#elif ENABLE_LEGACY_INPUT_MANAGER
        float x = (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow) ? 1f : 0f);
        float y = (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow) ? 1f : 0f) - (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow) ? 1f : 0f);
        return new Vector2(x, y);
#else
        return Vector2.zero;
#endif
    }

    static float PcTurnInput()
    {
#if ENABLE_INPUT_SYSTEM
        var k = Keyboard.current;
        if (k == null) return 0f;
        return (k.eKey.isPressed ? 1f : 0f) - (k.qKey.isPressed ? 1f : 0f);
#elif ENABLE_LEGACY_INPUT_MANAGER
        return (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
#else
        return 0f;
#endif
    }

    static bool PcJumpPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Space);
#else
        return false;
#endif
    }

    static bool PcBoostHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(KeyCode.LeftControl);
#else
        return false;
#endif
    }
}