using UnityEngine;

/// <summary>
/// PC版とVR版のカメラを切り替える。
/// プレイヤー操作は PlayerController を共通で使う。
/// useVR のチェックを入れ替えるだけで、PC/VRどちらでもテストできる。
/// </summary>
public class PlayerModeSwitcher : MonoBehaviour
{
    [SerializeField] private bool useVR = false;

    [Header("PC用")]
    [SerializeField] private GameObject pcCamera;      // Main Camera

    [Header("VR用")]
    [SerializeField] private GameObject vrCameraRig;   // OVRCameraRig

    private void Awake()
    {
        Apply();
    }

    // インスペクターでチェックを変えたとき(再生中)にも反映
    private void OnValidate()
    {
        if (Application.isPlaying) Apply();
    }

    private void Apply()
    {
        if (pcCamera != null) pcCamera.SetActive(!useVR);
        if (vrCameraRig != null) vrCameraRig.SetActive(useVR);
    }
}