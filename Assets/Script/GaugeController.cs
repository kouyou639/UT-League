using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;

/// <summary>
/// 時間で勝手にたまるゲージ(左→右)。
/// fillTime(秒)で「空→満タン」までの時間を設定できる。
/// 表示は「UI Image(Filled)」か「3Dメッシュのスケール」のどちらでも使える。
/// </summary>
public class GaugeController : MonoBehaviour
{
    public enum Axis { X, Y, Z }

    [Header("ためる設定")]
    [Tooltip("空から満タンになるまでの時間(秒)")]
    [SerializeField] private float fillTime = 10f;
    [Tooltip("ゲーム開始と同時にたまり始めるか")]
    [SerializeField] private bool autoStart = true;
    [Tooltip("開始してから、たまり始めるまでの待ち時間(秒)")]
    [SerializeField] private float startDelay = 0f;
    [Tooltip("満タンになったら自動で0に戻って、またためる")]
    [SerializeField] private bool loopWhenFull = false;

    [Header("現在値(0〜1)")]
    [Range(0f, 1f)]
    [SerializeField] private float current = 0f;

    [Header("表示A: UI Image(左→右に固定される)")]
    [SerializeField] private Image fillImage;

    [Header("表示B: 3Dメッシュ(Blenderのモデル)")]
    [SerializeField] private Transform fillMesh;
    [Tooltip("ゲージが伸びる向きのローカル軸。通常は X")]
    [SerializeField] private Axis meshAxis = Axis.X;
    [Tooltip("左右が逆(右→左)に伸びてしまう場合にチェック")]
    [SerializeField] private bool reverseDirection = false;

    [Header("イベント")]
    public UnityEvent onFull;

    private bool initialized;
    private bool isCharging;
    private float delayTimer;

    private Vector3 meshBaseScale;
    private Vector3 meshBasePos;
    private float meshEdge; // 伸びる軸方向の「左端」(ローカル座標)

    public float Normalized => current;
    public bool IsFull => current >= 1f;
    public bool IsCharging => isCharging;

    private void Awake()
    {
        EnsureInit();
        UpdateView();
    }

    // Awake より先に外部から SetNormalized が呼ばれても壊れないよう、初期化は1回だけここで行う
    private void EnsureInit()
    {
        if (initialized) return;
        initialized = true;
        SetupImage();
        SetupMesh();
        isCharging = autoStart;
        delayTimer = startDelay;
    }

    private void SetupImage()
    {
        if (fillImage == null) return;
        // 左から右へ埋まる設定をコードで強制
        fillImage.type = Image.Type.Filled;
        fillImage.fillMethod = Image.FillMethod.Horizontal;
        fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
    }

    private void SetupMesh()
    {
        if (fillMesh == null) return;
        meshBaseScale = fillMesh.localScale;
        meshBasePos = fillMesh.localPosition;

        // 縮むときに固定する端を、Sprite/メッシュの実際の大きさから自動で求める
        // (pivot が中央でも左端でも、左端を固定して右から縮む)
        int i = (int)meshAxis;
        if (TryGetLocalBounds(fillMesh, out Bounds bounds))
            meshEdge = reverseDirection ? bounds.max[i] : bounds.min[i];
        else
            meshEdge = reverseDirection ? 0.5f : 0f;
    }

    private static bool TryGetLocalBounds(Transform t, out Bounds bounds)
    {
        var sr = t.GetComponent<SpriteRenderer>();
        if (sr != null && sr.sprite != null) { bounds = sr.sprite.bounds; return true; }

        var mf = t.GetComponent<MeshFilter>();
        if (mf != null && mf.sharedMesh != null) { bounds = mf.sharedMesh.bounds; return true; }

        bounds = default;
        return false;
    }

    private void Update()
    {
        if (!isCharging || IsFull) return;

        if (delayTimer > 0f)
        {
            delayTimer -= Time.deltaTime;
            return;
        }

        float rate = fillTime <= 0f ? 1f : Time.deltaTime / fillTime;
        current = Mathf.Clamp01(current + rate);
        UpdateView();

        if (IsFull)
        {
            onFull?.Invoke();
            if (loopWhenFull) ResetGauge(true);
        }
    }

    // ---- 外部から呼ぶAPI ----

    /// <summary>外部(ブーストなど)から残量(0〜1)を直接セットする。時間でためる動作は止まる。</summary>
    public void SetNormalized(float value)
    {
        EnsureInit();
        isCharging = false;
        current = Mathf.Clamp01(value);
        UpdateView();
    }

    public void StartCharging() => isCharging = true;
    public void PauseCharging() => isCharging = false;

    /// <summary>ゲージを0に戻す。restart=true ならそのままためなおす。</summary>
    public void ResetGauge(bool restart = true)
    {
        current = 0f;
        delayTimer = 0f;
        isCharging = restart;
        UpdateView();
    }

    /// <summary>満タンの時だけ消費して0に戻す(必殺技など)。使えたら true。</summary>
    public bool TryConsumeFull(bool restart = true)
    {
        if (!IsFull) return false;
        ResetGauge(restart);
        return true;
    }

    /// <summary>実行中にたまる時間を変更したい時用。</summary>
    public void SetFillTime(float seconds) => fillTime = Mathf.Max(0.01f, seconds);

    private void UpdateView()
    {
        if (fillImage != null) fillImage.fillAmount = current;

        if (fillMesh != null)
        {
            int i = (int)meshAxis;

            // 伸びる軸だけスケール
            Vector3 s = meshBaseScale;
            s[i] = meshBaseScale[i] * current;
            fillMesh.localScale = s;

            // 端(左端)が動かないように位置を補正する
            Vector3 shift = Vector3.zero;
            shift[i] = meshEdge * (meshBaseScale[i] - s[i]);
            fillMesh.localPosition = meshBasePos + fillMesh.localRotation * shift;
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        fillTime = Mathf.Max(0.01f, fillTime);
        startDelay = Mathf.Max(0f, startDelay);
    }
#endif
}