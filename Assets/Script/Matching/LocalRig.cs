using UnityEngine;

/// <summary>
/// シーンに置いてある「自分のプレイヤー」(VRPlayerController が付いたオブジェクト)への窓口。
/// 自分のプレイヤーはネットワーク化せず今までどおり動かし、
/// その位置を NetAvatar が相手に送る、という構成にしている。
///
/// VRPlayerController がシーンに複数ある場合(enemy など)は、
/// 「いま映しているカメラを子に持つもの」を最優先で自分のプレイヤーとして選ぶ。
/// 次に Tag が "Player" のもの、有効になっているものを優先する。
/// </summary>
public static class LocalRig
{
    private const string PlayerTag = "Player";

    private static VRPlayerController controller;
    private static CharacterController characterController;
    private static float nextSearchTime;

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
            return controller;
        }
    }

    /// <summary>
    /// 自分のプレイヤーを探す。候補が複数ある時は点数の高いものを選ぶ。
    /// いま映しているカメラを子に持つ = +4点、Tag が "Player" = +2点、オブジェクトもスクリプトも有効 = +1点。
    /// </summary>
    private static VRPlayerController FindLocalPlayer()
    {
        VRPlayerController[] all = Object.FindObjectsByType<VRPlayerController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);

        Camera cam = Camera.main;

        VRPlayerController best = null;
        int bestScore = -1;
        foreach (VRPlayerController c in all)
        {
            if (c == null) continue;

            int score = 0;
            if (cam != null && cam.transform.IsChildOf(c.transform)) score += 4;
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
            bool camInside = cam != null && cam.transform.IsChildOf(best.transform);
            Debug.Log("[LocalRig] 自分のプレイヤー = " + best.name + "(候補 " + all.Length + " 個、Tag=" + best.tag
                + "、カメラが子にある=" + camInside + ")", best);
        }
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

    /// <summary>操作のON/OFF(カウントダウン中などに止める)。</summary>
    public static void SetControl(bool on)
    {
        VRPlayerController c = Controller;
        if (c != null && c.enabled != on) c.enabled = on;
    }

    /// <summary>自分のプレイヤーを指定位置へ瞬間移動する。</summary>
    public static void Teleport(Transform target)
    {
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
        t.SetPositionAndRotation(target.position, target.rotation);
        if (cc != null) cc.enabled = wasEnabled;

        Debug.Log("[LocalRig] " + t.name + " を " + target.name + " へ移動 " + target.position, t);
    }
}