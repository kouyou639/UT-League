using UnityEngine;

/// <summary>
/// VR で UI(Canvas やテキスト)が「頭の向き」についてこないようにする。
///
/// ・Canvas がカメラの子になっている / Screen Space の場合は、World Space に変えてカメラから切り離す
/// ・位置は毎フレーム「プレイヤーの前」に置き直すが、向きは頭ではなく体(Player 本体)の向きを使う
///   → 首を振っても UI はその場に残る。ホバーボードで移動・旋回すると UI も一緒についてくる
///
/// 使い方: UI の Canvas(または NetHud が付いているテキスト)にこのコンポーネントを付けるだけ。
/// 中のテキストに付けた場合は、自動で一番上の Canvas を動かす。
/// </summary>
[DefaultExecutionOrder(1000)] // カメラ・プレイヤーが動いた後に置き直す
public class BodyLockedUI : MonoBehaviour
{
    public enum FollowMode
    {
        /// <summary>体(Player 本体)の正面に固定。首を振ってもついてこない(おすすめ)</summary>
        BodyLocked,
        /// <summary>頭の向きが Lazy Angle 以上ずれた時だけ、ゆっくり正面に戻ってくる</summary>
        LazyFollow,
        /// <summary>最初に置いた場所から動かさない(スタート位置に戻った時だけ置き直す)</summary>
        WorldFixed,
    }

    [Header("基準(空なら自動)")]
    [Tooltip("画面を映しているカメラ。空なら Camera.main → 有効な VR カメラの順で自動で探す")]
    public Camera viewCamera;
    [Tooltip("向きの基準にする体。空なら Rigidbody 付きの親(Player)→ カメラの一番上の親(OVRCameraRig)の順で使う")]
    public Transform body;

    [Header("置き方")]
    public FollowMode mode = FollowMode.BodyLocked;
    [Tooltip("目から UI までの距離 (m)")]
    public float distance = 2.0f;
    [Tooltip("目の高さからの上下 (m)。マイナスで下")]
    public float height = -0.15f;
    [Tooltip("左右のずらし (m)。プラスで右")]
    public float sideOffset = 0f;
    [Tooltip("LazyFollow の時、頭がこの角度以上ずれたら UI が戻ってくる")]
    [Range(5f, 90f)] public float lazyAngle = 35f;
    [Tooltip("位置のなめらかさ(秒)。ボードの上下の揺れを UI に伝えにくくする。0 でなめらかにしない")]
    public float positionSmoothTime = 0.12f;
    [Tooltip("向きが追いつく速さ。大きいほど速い")]
    public float rotationSpeed = 6f;
    [Tooltip("1フレームでこれ以上カメラが動いたら(スタート位置へ戻った等)、なめらかにせず瞬時に置き直す")]
    public float snapDistance = 2.5f;

    [Header("Canvas の変換")]
    [Tooltip("Screen Space の Canvas を World Space に変える")]
    public bool convertToWorldSpace = true;
    [Tooltip("World Space に変えた時の大きさ。1920px 幅 × 0.001 = 幅 1.92m")]
    public float worldScale = 0.001f;
    [Tooltip("カメラやプレイヤーの子になっていたら切り離す(頭についてくる一番の原因)")]
    public bool detachFromRig = true;

    Transform target;          // 実際に動かすもの(一番上の Canvas か、このオブジェクト)
    Camera autoCamera;
    Transform autoBody;
    Vector3 velocity;
    Quaternion currentYaw = Quaternion.identity;
    Quaternion lazyTargetYaw = Quaternion.identity;
    Vector3 lastHeadPos;
    bool placed;
    bool prepared;

    void Awake()
    {
        var canvas = GetComponentInParent<Canvas>();
        target = canvas != null ? canvas.rootCanvas.transform : transform;
    }

    void OnEnable()
    {
        placed = false; // 有効になった瞬間に正面へ置く
    }

    void LateUpdate()
    {
        var cam = ResolveCamera();
        if (cam == null) return;
        var head = cam.transform;

        if (!prepared) Prepare(cam);

        var bodyT = ResolveBody(cam);
        Vector3 headPos = head.position;

        bool snap = !placed || (headPos - lastHeadPos).sqrMagnitude > snapDistance * snapDistance;
        lastHeadPos = headPos;

        Quaternion headYaw = FlatYaw(head.forward, currentYaw);
        Quaternion desiredYaw;
        switch (mode)
        {
            case FollowMode.LazyFollow:
                if (snap || Quaternion.Angle(lazyTargetYaw, headYaw) > lazyAngle) lazyTargetYaw = headYaw;
                desiredYaw = lazyTargetYaw;
                break;
            case FollowMode.WorldFixed:
                if (!snap) return; // 置いた後は動かさない
                desiredYaw = bodyT != null ? FlatYaw(bodyT.forward, headYaw) : headYaw;
                break;
            default: // BodyLocked
                if (bodyT != null)
                {
                    desiredYaw = FlatYaw(bodyT.forward, headYaw);
                }
                else
                {
                    // 体が見つからない時は、置いた瞬間の向きのまま固定する(頭についていかない)
                    if (snap) lazyTargetYaw = headYaw;
                    desiredYaw = lazyTargetYaw;
                }
                break;
        }

        if (snap)
        {
            currentYaw = desiredYaw;
            lazyTargetYaw = mode == FollowMode.LazyFollow ? desiredYaw : lazyTargetYaw;
        }
        else
        {
            currentYaw = Quaternion.Slerp(currentYaw, desiredYaw, 1f - Mathf.Exp(-rotationSpeed * Time.deltaTime));
        }

        Vector3 desiredPos = headPos + currentYaw * new Vector3(sideOffset, height, distance);
        if (snap || positionSmoothTime <= 0f)
        {
            target.position = desiredPos;
            velocity = Vector3.zero;
        }
        else
        {
            target.position = Vector3.SmoothDamp(target.position, desiredPos, ref velocity, positionSmoothTime);
        }

        // 頭の上下・首かしげは無視し、水平方向の向きだけ使う(UI の表は -forward 側から見える)
        target.rotation = currentYaw;
        placed = true;
    }

    /// <summary>Canvas を World Space にし、カメラ/プレイヤーから切り離す</summary>
    void Prepare(Camera cam)
    {
        prepared = true;

        var canvas = target.GetComponent<Canvas>();
        if (canvas != null && convertToWorldSpace && canvas.renderMode != RenderMode.WorldSpace)
        {
            var rt = (RectTransform)target;
            Vector2 size = new Vector2(1920f, 1080f);
            var scaler = target.GetComponent<UnityEngine.UI.CanvasScaler>();
            if (scaler != null && scaler.referenceResolution.x > 0f) size = scaler.referenceResolution;

            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * worldScale;
            Debug.Log($"[BodyLockedUI] {target.name} を World Space に変更しました(幅 {size.x * worldScale:0.##}m)", this);
        }

        if (detachFromRig && target.parent != null)
        {
            var bodyT = ResolveBody(cam);
            bool underRig = target.IsChildOf(cam.transform) || (bodyT != null && target.IsChildOf(bodyT));
            if (underRig)
            {
                target.SetParent(null, true);
                Debug.Log($"[BodyLockedUI] {target.name} をカメラ/プレイヤーから切り離しました", this);
            }
        }
    }

    Camera ResolveCamera()
    {
        if (viewCamera != null) return viewCamera;
        if (autoCamera != null && autoCamera.isActiveAndEnabled) return autoCamera;

        var main = Camera.main;
        if (main != null && main.isActiveAndEnabled) return SetAutoCamera(main);

        foreach (var c in Camera.allCameras)
        {
            if (c.targetTexture == null && c.stereoTargetEye != StereoTargetEyeMask.None) return SetAutoCamera(c);
        }
        return Camera.allCameras.Length > 0 ? SetAutoCamera(Camera.allCameras[0]) : null;
    }

    Camera SetAutoCamera(Camera c)
    {
        if (c != autoCamera) { autoCamera = c; autoBody = null; placed = false; }
        return c;
    }

    Transform ResolveBody(Camera cam)
    {
        if (body != null) return body;
        if (autoBody == null && cam != null)
        {
            // 1) Player(Rigidbody 付き)  2) なければカメラの一番上の親(OVRCameraRig など。頭を振っても回らない)
            var rb = cam.GetComponentInParent<Rigidbody>();
            if (rb != null) autoBody = rb.transform;
            else if (cam.transform.root != cam.transform) autoBody = cam.transform.root;
            else autoBody = null;
        }
        return autoBody;
    }

    static Quaternion FlatYaw(Vector3 forward, Quaternion fallback)
    {
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-4f) return fallback;
        return Quaternion.LookRotation(forward.normalized, Vector3.up);
    }

    [ContextMenu("今すぐ正面に置き直す")]
    public void Recenter()
    {
        placed = false;
    }
}