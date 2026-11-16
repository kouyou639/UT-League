using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// 対戦メニュー用の入力をまとめたもの。
/// Quest: X=ホスト / Y=参加 / B=キャンセル / X=再戦(ホストのみ)
/// PC   : H=ホスト / J=参加 / Esc=キャンセル / R=再戦(ホストのみ)
/// </summary>
public static class NetInput
{
    public static bool HostPressed()
    {
        return OVRInput.GetDown(OVRInput.Button.Three) || KeyDown(PcKey.H);
    }

    public static bool JoinPressed()
    {
        return OVRInput.GetDown(OVRInput.Button.Four) || KeyDown(PcKey.J);
    }

    public static bool CancelPressed()
    {
        return OVRInput.GetDown(OVRInput.Button.Two) || KeyDown(PcKey.Escape);
    }

    public static bool RematchPressed()
    {
        return OVRInput.GetDown(OVRInput.Button.Three) || KeyDown(PcKey.R);
    }

    private enum PcKey { H, J, R, Escape }

    private static bool KeyDown(PcKey key)
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard k = Keyboard.current;
        if (k == null) return false;
        switch (key)
        {
            case PcKey.H: return k.hKey.wasPressedThisFrame;
            case PcKey.J: return k.jKey.wasPressedThisFrame;
            case PcKey.R: return k.rKey.wasPressedThisFrame;
            default: return k.escapeKey.wasPressedThisFrame;
        }
#elif ENABLE_LEGACY_INPUT_MANAGER
        switch (key)
        {
            case PcKey.H: return Input.GetKeyDown(KeyCode.H);
            case PcKey.J: return Input.GetKeyDown(KeyCode.J);
            case PcKey.R: return Input.GetKeyDown(KeyCode.R);
            default: return Input.GetKeyDown(KeyCode.Escape);
        }
#else
        return false;
#endif
    }
}