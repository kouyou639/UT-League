using UnityEngine;

/// <summary>
/// シーンに置いてある「自分のプレイヤー」(VRPlayerController が付いたオブジェクト)への窓口。
/// 自分のプレイヤーはネットワーク化せず今までどおり動かし、
/// その位置を NetAvatar が相手に送る、という構成にしている。
///
/// VRPlayerController がシーンに複数ある場合(enemy など)は、
/// 「実際に画面を映しているカメラ(ViewCamera)を子に持つもの」を自分のプレイヤーとして選ぶ。
/// Camera.main(MainCamera タグ)ではなく、いま有効なカメラのうち一番手前に描かれるものを見るので、
/// 端末ごとに映っているカメラが違っても、正しいほうを動かせる。
/// 途中で映すカメラが変わった場合も、1秒おきに確認して選び直す。
/// </summary>
public static class LocalRig
{
    private const string PlayerTag = "Player";

    private static VRPlayerController controller;
    private static CharacterController characterController;
    private static float nextSearchTime;
    private static float nextCheckTime;

    // ---------------- 画面を映しているカメラ ----------------

    /// <summary>
    /// いま実際に画面に映っているカメラ。
    /// 有効なカメラのうち、RenderTexture に描いていないもので Depth が一番大きいもの。
    /// 同じ Depth なら VR(ステレオ)のもの、次に MainCamera タグのものを優先する。
    /// </summary>
    public static Camera ViewCamera
    {
        get
        {
            Camera best = null;
            foreach (Camera c in Camera.allCameras) // 有効でアクティブなカメラだけが入っている
            {
                if (c == null || c.targetTexture != null || c.cameraType != CameraType.Game) continue;
                if (best == null || Better(c, best)) best = c;
            }
            return best != null ? best : Camera.main;
        }
    }

    private static bool Better(Camera a, Camera b)
    {
        if (a.depth != b.depth) return a.depth > b.depth;
        if (a.stereoEnabled != b.stereoEnabled) return a.stereoEnabled;
        return a.CompareTag("MainCamera") && !b.CompareTag("MainCamera");
    }

    // ---------------- 自分のプレイヤー ----------------

    public static VRPlayerController Controller
    {
        get
        {
            // 見つからない時に毎フレーム探すと重いので、1秒おきにする
            if (controller == null && Time.unscaledTime >= nextSearchTime)
            {
                nextSearchTime = Time.unscaledTime + 1f;
                controller = FindLocalPlayer();
                characterController = null;
            }
            // 見つかっていても、映っているカメラが別のプレイヤーに移っていないか1秒おきに確認する
            else if (controller != null && Time.unscaledTime >= nextCheckTime)
            {
                nextCheckTime = Time.unscaledTime + 1f;
                Camera cam = ViewCamera;
                // 自分のチームのプレイヤー(LocalTeamPlayer)を選べている時は切り替えない
                // (VR ではもう片方の OVRCameraRig のカメラが「映っているカメラ」に選ばれてしまうことがあるため)
                bool marked = LocalTeamPlayer.IsMine(controller);
                if (!marked && cam != null && !cam.transform.IsChildOf(controller.transform))
                {
                    VRPlayerController other = FindLocalPlayer();
                    if (other != null && other != controller && cam.transform.IsChildOf(other.transform))
                    {
                        Debug.Log("[LocalRig] 映っているカメラが変わったので、自分のプレイヤーを " + other.name + " に切り替え", other);
                        controller = other;
                        characterController = null;
                    }
                }
            }
            return controller;
        }
    }

    /// <summary>
    /// 自分のプレイヤーを探す。候補が複数ある時は点数の高いものを選ぶ。
    /// LocalTeamPlayer のチームがこの端末のチームと同じ = +32点(最優先)、映っているカメラを子に持つ = +8点、Camera.main を子に持つ = +4点、
    /// Tag が "Player" = +2点、オブジェクトもスクリプトも有効 = +1点。
    /// </summary>
    private static VRPlayerController FindLocalPlayer()
    {
        VRPlayerController[] all = Object.FindObjectsByType<VRPlayerController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        Camera view = ViewCamera;
        Camera main = Camera.main;

        VRPlayerController best = null;
        int bestScore = -1;
        foreach (VRPlayerController c in all)
        {
            if (c == null) continue;

            int score = 0;
            // 手動で「これが自分」と指定されたものを最優先(2026-11-19 追加)
            if (LocalTeamPlayer.IsMine(c)) score += 32;
            if (view != null && view.transform.IsChildOf(c.transform)) score += 8;
            if (main != null && main.transform.IsChildOf(c.transform)) score += 4;
            if (c.CompareTag(PlayerTag)) score += 2;
            if (c.isActiveAndEnabled) score += 1;

            if (score > bestScore)
            {
                bestScore = score;
                best = c;
            }
        }

        // 確認用: どれを自分のプレイヤーとして選んだか
        if (best == null)
        {
            Debug.LogWarning("[LocalRig] VRPlayerController が付いたオブジェクトが見つからない");
        }
        else
        {
            bool viewInside = view != null && view.transform.IsChildOf(best.transform);
            Debug.Log("[LocalRig] 自分のプレイヤー = " + best.name + "(候補 " + all.Length + " 個、Tag=" + best.tag
                + "、映っているカメラ=" + (view != null ? view.name : "なし")
                + "、そのカメラが子にある=" + viewInside + ")", best);
        }
        nextCheckTime = Time.unscaledTime + 1f;
        return best;
    }

    /// <summary>シーンが変わった直後などに、すぐ探し直させる。</summary>
    public static void Refresh()
    {
        controller = null;
        characterController = null;
        nextSearchTime = 0f;
    }

    public static CharacterController CharacterController
    {
        get
        {
            VRPlayerController c = Controller;
            if (c == null) return null;
            if (characterController == null) characterController = c.GetComponent<CharacterController>();
            return characterController;
        }
    }

    public static Transform Transform
    {
        get
        {
            VRPlayerController c = Controller;
            return c != null ? c.transform : null;
        }
    }

    // 操作を止めた時に実際に止めたプレイヤー(あとで必ずこれを戻す)
    private static VRPlayerController lockedController;

    /// <summary>操作のON/OFF(カウントダウン中などに止める)。</summary>
    public static void SetControl(bool on)
    {
        if (!on)
        {
            VRPlayerController c = Controller;
            if (c != null && c.enabled)
            {
                c.enabled = false;
                lockedController = c;
            }
            Debug.Log("[LocalRig] 操作OFF: " + (c != null ? c.name : "自分のプレイヤーが見つからない"));
            return;
        }

        // 止めた時と「自分のプレイヤー」が入れ替わっていても、止めたほうを必ず戻す
        if (lockedController != null)
        {
            lockedController.enabled = true;
            Debug.Log("[LocalRig] 操作ON: " + lockedController.name);
            lockedController = null;
        }
        VRPlayerController cur = Controller;
        if (cur != null && !cur.enabled)
        {
            cur.enabled = true;
            Debug.Log("[LocalRig] 操作ON: " + cur.name);
        }
    }

    /// <summary>
    /// 動いてよい時に毎フレーム呼ぶ保険。止めたまま戻っていないプレイヤーがあれば戻す。
    /// (探し直しはしないので軽い)
    /// </summary>
    public static void EnsureControl()
    {
        if (lockedController != null)
        {
            lockedController.enabled = true;
            Debug.Log("[LocalRig] 戻し忘れを復帰: " + lockedController.name);
            lockedController = null;
        }
        if (controller != null && !controller.enabled)
        {
            controller.enabled = true;
            Debug.Log("[LocalRig] 無効のままだったので復帰: " + controller.name);
        }
    }

    /// <summary>自分のプレイヤーを指定位置へ瞬間移動する。</summary>
    public static void Teleport(Transform target)
    {
        // 移動の直前に、映っているカメラから自分のプレイヤーを選び直す(間違ったほうを動かさないため)
        Refresh();

        Transform t = Transform;
        if (t == null || target == null)
        {
            Debug.LogWarning("[LocalRig] 移動できない: " + (t == null ? "自分のプレイヤーが見つからない" : "移動先が空"));
            return;
        }

        // CharacterController が有効なままだと位置を書き換えても戻されるので、一瞬切る
        CharacterController cc = CharacterController;
        bool wasEnabled = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false;

        // Rigidbody が付いている場合は速度も止める(慣性で流されないように)
        Rigidbody rb = t.GetComponent<Rigidbody>();
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        t.SetPositionAndRotation(target.position, target.rotation);
        Physics.SyncTransforms();
        if (cc != null) cc.enabled = wasEnabled;

        Debug.Log("[LocalRig] " + t.name + " を " + target.name + " へ移動 " + target.position, t);
    }
}