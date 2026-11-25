using UnityEngine;
using UnityEngine.Serialization;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Meta Quest用のプレイヤー操作(CharacterController式)。
/// 左スティック: 移動(頭の向き基準) / 右スティック: 旋回 / Aボタン: ジャンプ / 右トリガー: ブースト
/// 両スティックを上: ウィリー(HoverWheelie) → ウィリー中に右トリガーで前上方へ飛び出す
/// PC確認用: WASD/矢印=移動, Q/E=旋回, Space=ジャンプ, 左Ctrl=ブースト, R=ウィリー
///
/// 修正点(勝手に動く対策):
///  - カプセルの半径を高さに合わせて自動で小さくする(床に食い込んで押し出されるのを防ぐ)
///  - Animatorのルートモーションを強制OFF
///  - CharacterControllerが無効なら自動で有効化してからMove
///  - スティックはラジアルデッドゾーン(ドリフト対策)
///  - debugLog をONにすると「入力0なのに動いた」原因をConsoleに出す
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class VRPlayerController : MonoBehaviour
{
    [Header("参照")]
    [SerializeField] private OVRCameraRig cameraRig;
    [SerializeField] private Animator animator; // 任意(未設定なら子から自動取得)

    [Header("移動(だんだん加速)")]
    [Tooltip("スティックを倒した瞬間の速さ (m/秒)")]
    [FormerlySerializedAs("moveSpeed")]
    [SerializeField] private float baseSpeed = 2.5f;
    [Tooltip("倒し続けたときに到達する最大速度 (m/秒)。ダッシュ・ブーストはこの上にさらに掛かる")]
    [SerializeField] private float maxSpeed = 6f;
    [Tooltip("加速の速さ (m/秒 毎秒)。大きいほど早く最大速度に届く")]
    [SerializeField] private float acceleration = 2f;
    [Tooltip("スティックを離した時の減速の速さ (m/秒 毎秒)。小さいと滑る(VR酔いしやすい)")]
    [SerializeField] private float deceleration = 8f;
    [Tooltip("ほぼ逆方向に切り返したら、速度をデフォの速さまで落とす")]
    [SerializeField] private bool resetOnReverse = true;
    [SerializeField] private float sprintMultiplier = 1.6f; // 左スティック押し込みでダッシュ
    [SerializeField] private float deadZone = 0.15f;

    [Header("ブースト(右トリガー)")]
    [SerializeField] private float boostMultiplier = 2.0f;
    [SerializeField, Range(0.1f, 1f)] private float triggerThreshold = 0.5f;
    [SerializeField] private float boostMax = 100f;
    [SerializeField] private float boostDrainPerSecond = 25f;
    [SerializeField] private float boostRegenPerSecond = 15f;
    [SerializeField] private float regenDelay = 1.0f;
    [SerializeField, Range(0f, 1f)] private float reEnableRatio = 0.2f;
    [SerializeField] private bool drainOnlyWhileMoving = false;
    [SerializeField] private GaugeController boostGaugeUI;
    [SerializeField] private BoostGaugeDisplay gaugeDisplay;

    [Header("旋回")]
    [SerializeField] private bool snapTurn = true;
    [SerializeField] private float snapAngle = 30f;
    [SerializeField] private float smoothTurnSpeed = 90f;

    [Header("ジャンプ・重力")]
    [SerializeField] private float jumpHeight = 1.0f;
    [SerializeField] private float gravity = -9.81f;

    [Header("ウィリー発射")]
    [SerializeField] private float launchDrag = 3f; // 発射時の水平速度が空中で減る速さ

    [Header("カプセルを頭に追従させる")]
    [SerializeField] private float minHeight = 0.8f;
    [SerializeField] private float maxHeight = 2.2f;
    [SerializeField] private float capsuleRadius = 0.25f; // 大きいと床・壁に食い込んで押し出される

    [Header("デバッグ")]
    [SerializeField] private bool debugLog = false;

    private CharacterController cc;
    private Transform head;
    private float verticalVelocity;
    private bool snapped;
    private Vector3 lastEndPos;
    private bool posInitialized;

    // 加速
    private float rampSpeed;          // 今の移動の速さ(ダッシュ・ブースト倍率を掛ける前)
    private Vector3 lastMoveDir;      // 最後に進んでいた向き(離した後の惰性に使う)
    /// <summary>今の水平移動の速さ (m/秒、ダッシュ・ブースト込み)</summary>
    public float CurrentSpeed { get; private set; }

    // ウィリー
    private HoverWheelie wheelie;
    private Vector3 launchHorizontal;

    // ブースト状態
    private float boostCurrent;
    private float regenTimer;
    private bool exhausted;
    public bool IsBoosting { get; private set; }
    public float BoostRatio => boostMax > 0f ? boostCurrent / boostMax : 0f;

    private void Awake()
    {
        cc = GetComponent<CharacterController>();
        wheelie = GetComponent<HoverWheelie>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator != null) animator.applyRootMotion = false; // ルートモーションで勝手に動くのを防ぐ
        if (cameraRig == null) cameraRig = GetComponentInChildren<OVRCameraRig>(true);

        boostCurrent = boostMax;
        if (boostGaugeUI == null && gaugeDisplay == null)
            gaugeDisplay = FindFirstObjectByType<BoostGaugeDisplay>(FindObjectsInactive.Include);
        if (boostGaugeUI == null && gaugeDisplay == null)
            Debug.LogWarning("[VRPlayerController] ブーストのゲージが設定されていません(Boost Gauge UI か Gauge Display)。", this);
        UpdateGauge();
    }

    private void OnEnable()
    {
        // PC版が同時に動くと入力や回転が競合するので止めておく
        var pc = GetComponent<PlayerController>();
        if (pc != null && pc.enabled) pc.enabled = false;

        if (cc == null) cc = GetComponent<CharacterController>();
        if (cc != null) cc.enabled = true;
        posInitialized = false;
    }

    private bool TryGetHead()
    {
        if (head != null) return true;
        if (cameraRig == null) cameraRig = GetComponentInChildren<OVRCameraRig>(true);
        if (cameraRig != null && cameraRig.centerEyeAnchor != null)
            head = cameraRig.centerEyeAnchor;
        return head != null;
    }

    private void Update()
    {
        if (!TryGetHead()) return;

        // 無効化されていたら復帰させる("inactive controller" エラー対策)
        if (!cc.enabled) cc.enabled = true;

        if (debugLog && posInitialized)
        {
            Vector3 ext = transform.position - lastEndPos;
            if (ext.sqrMagnitude > 0.0001f)
                Debug.Log($"[外部移動] {ext} ← Animatorのルートモーション/他スクリプトが原因", this);
        }

        HandleTurn();
        FollowHeadWithCapsule();
        HandleMove();

        lastEndPos = transform.position;
        posInitialized = true;
    }

    // ---------- 入力ヘルパー ----------
    // ラジアルデッドゾーン: 閾値未満は0、超えた分は0〜1に再スケール(ドリフト対策)
    private Vector2 ApplyDeadZone(Vector2 v)
    {
        float m = v.magnitude;
        if (m < deadZone) return Vector2.zero;
        return v.normalized * Mathf.Clamp01((m - deadZone) / (1f - deadZone));
    }

    // ---------- 旋回(右スティック) ----------
    private void HandleTurn()
    {
        float x = OVRInput.Get(OVRInput.Axis2D.SecondaryThumbstick).x;
        if (Mathf.Abs(x) < deadZone) x = PcTurnInput();

        if (snapTurn)
        {
            if (!snapped && Mathf.Abs(x) > 0.7f)
            {
                transform.RotateAround(head.position, Vector3.up, Mathf.Sign(x) * snapAngle);
                snapped = true;
            }
            else if (Mathf.Abs(x) < 0.3f)
            {
                snapped = false;
            }
        }
        else if (Mathf.Abs(x) > deadZone)
        {
            transform.RotateAround(head.position, Vector3.up, x * smoothTurnSpeed * Time.deltaTime);
        }
    }

    // ---------- カプセルを頭の位置に合わせる ----------
    private void FollowHeadWithCapsule()
    {
        Vector3 local = transform.InverseTransformPoint(head.position);
        float h = Mathf.Clamp(local.y, minHeight, maxHeight);

        // 半径が高さの半分を超えると、カプセルが下に突き出して床に食い込む → 半径を自動で縮める
        float r = Mathf.Min(capsuleRadius, h * 0.5f - 0.01f);
        r = Mathf.Max(0.05f, r);

        cc.radius = r;
        cc.height = h;
        cc.center = new Vector3(local.x, h * 0.5f + cc.skinWidth, local.z);
    }

    // ---------- 移動・ジャンプ(左スティック / Aボタン) ----------
    private void HandleMove()
    {
        Vector2 stick = ApplyDeadZone(OVRInput.Get(OVRInput.Axis2D.PrimaryThumbstick));
        if (stick == Vector2.zero) stick = PcMoveInput();
        if (stick.sqrMagnitude > 1f) stick.Normalize();

        Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
        Vector3 right = Vector3.ProjectOnPlane(head.right, Vector3.up).normalized;

        UpdateBoost(stick.sqrMagnitude > 0f);

        float multiplier = 1f;
        if (OVRInput.Get(OVRInput.Button.PrimaryThumbstick)) multiplier *= sprintMultiplier;
        if (IsBoosting) multiplier *= boostMultiplier;

        // だんだん加速: 倒した瞬間は baseSpeed、倒し続けると maxSpeed まで上がる
        Vector3 input = fwd * stick.y + right * stick.x;
        float mag = Mathf.Clamp01(input.magnitude);
        float top = Mathf.Max(baseSpeed, maxSpeed);
        if (mag > 0.01f)
        {
            Vector3 dir = input / input.magnitude;
            if (resetOnReverse && lastMoveDir != Vector3.zero && Vector3.Dot(dir, lastMoveDir) < -0.3f)
                rampSpeed = Mathf.Min(rampSpeed, baseSpeed * mag);

            rampSpeed = Mathf.Max(rampSpeed, baseSpeed * mag);   // 動き出しはデフォの速さから
            float target = top * mag;                             // 半分だけ倒したら最大も半分
            float rate = rampSpeed > target ? deceleration : acceleration;
            rampSpeed = Mathf.MoveTowards(rampSpeed, target, rate * Time.deltaTime);
            lastMoveDir = dir;
        }
        else
        {
            // 離したら減速しながら同じ向きに少し進む
            rampSpeed = Mathf.MoveTowards(rampSpeed, 0f, deceleration * Time.deltaTime);
            if (rampSpeed <= 0f) lastMoveDir = Vector3.zero;
        }

        Vector3 horizontal = lastMoveDir * rampSpeed * multiplier;

        // 重力・ジャンプ
        bool grounded = cc.isGrounded;
        if (grounded && verticalVelocity < 0f) verticalVelocity = -2f;

        // ウィリー(両スティック上で機首上げ)
        if (wheelie != null) wheelie.Tick(grounded);

        bool boostDown = OVRInput.GetDown(OVRInput.Button.SecondaryIndexTrigger) || PcBoostDown();

        if (wheelie != null && boostDown && wheelie.TryLaunch(grounded, fwd, out Vector3 lv))
        {
            // ウィリー中のブースト → 前上方へ飛び出す
            verticalVelocity = lv.y;
            launchHorizontal = new Vector3(lv.x, 0f, lv.z);
            if (animator != null) animator.SetTrigger("Jump");
        }
        else if (grounded && (OVRInput.GetDown(OVRInput.Button.One) || PcJumpPressed()))
        {
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            if (animator != null) animator.SetTrigger("Jump");
        }
        verticalVelocity += gravity * Time.deltaTime;

        launchHorizontal = Vector3.MoveTowards(launchHorizontal, Vector3.zero, launchDrag * Time.deltaTime);
        Vector3 velocity = horizontal + launchHorizontal + Vector3.up * verticalVelocity;
        Vector3 before = transform.position;
        cc.Move(velocity * Time.deltaTime);

        // 壁などにぶつかって進めなかった分は速度を落とす(壁に向かって加速し続けないように)
        if (Time.deltaTime > 0f && lastMoveDir != Vector3.zero)
        {
            Vector3 moved = (transform.position - before) / Time.deltaTime - launchHorizontal;
            float along = Vector3.Dot(new Vector3(moved.x, 0f, moved.z), lastMoveDir) / multiplier;
            if (along < rampSpeed - 0.1f) rampSpeed = Mathf.Max(0f, along);
        }
        CurrentSpeed = rampSpeed * multiplier;

        if (debugLog)
        {
            Vector3 moved = transform.position - before;
            if (stick == Vector2.zero && new Vector2(moved.x, moved.z).sqrMagnitude > 0.00001f)
                Debug.Log($"[押し出し] 入力0なのに水平に動いた: {moved} → Collider干渉", this);
            if (stick != Vector2.zero)
                Debug.Log($"[入力] stick={stick}", this);
        }

        if (animator != null)
        {
            animator.SetFloat("Speed", Mathf.Clamp01(stick.magnitude));
            animator.SetBool("IsGround", cc.isGrounded);
        }
    }

    // ---------- ブースト(右トリガー)+ ゲージ消費・回復 ----------
    private void UpdateBoost(bool moving)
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

    private void UpdateGauge()
    {
        if (boostGaugeUI != null) boostGaugeUI.SetNormalized(BoostRatio);
        if (gaugeDisplay != null) gaugeDisplay.SetRatio(BoostRatio);
    }

    // ---------- PC確認用のキーボード入力 ----------
    private static Vector2 PcMoveInput()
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

    private static float PcTurnInput()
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

    private static bool PcJumpPressed()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.Space);
#else
        return false;
#endif
    }

    private static bool PcBoostHeld()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.leftCtrlKey.isPressed;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKey(KeyCode.LeftControl);
#else
        return false;
#endif
    }

    private static bool PcBoostDown()
    {
#if ENABLE_INPUT_SYSTEM
        return Keyboard.current != null && Keyboard.current.leftCtrlKey.wasPressedThisFrame;
#elif ENABLE_LEGACY_INPUT_MANAGER
        return Input.GetKeyDown(KeyCode.LeftControl);
#else
        return false;
#endif
    }
}