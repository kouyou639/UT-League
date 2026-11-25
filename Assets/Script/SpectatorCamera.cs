using UnityEngine;

/// <summary>
/// 観客用モニターのカメラ。
/// カメラはその場に固定したまま、向きだけを変えてボールを追う。
/// ボールが遠いときはズームする(Field of View を狭める)。
///
/// 使い方: 観客用カメラ(Target Eye = None のカメラ)にこのスクリプトを付けるだけ。
/// Ball が空のときは、シーン内の NetBall を自動で探す。
/// </summary>
[RequireComponent(typeof(Camera))]
public class SpectatorCamera : MonoBehaviour
{
    [Header("追うもの")]
    [Tooltip("ボールの Transform。空ならシーン内の NetBall を自動で探す")]
    public Transform ball;

    [Tooltip("ボールより少し上を狙う(m)。フィールドが見えやすくなる")]
    public float aimHeight = 0.5f;

    [Header("動きのなめらかさ")]
    [Tooltip("大きいほど素早く追う。小さいほどゆったり動く")]
    public float followSpeed = 4f;

    [Header("ズーム(遠いほど寄る)")]
    public bool autoZoom = true;
    [Tooltip("ボールがこの距離以内なら一番引いた画角")]
    public float nearDistance = 10f;
    [Tooltip("ボールがこの距離以上なら一番寄った画角")]
    public float farDistance = 50f;
    [Tooltip("一番引いた時の画角(近い時)")]
    public float wideFov = 60f;
    [Tooltip("一番寄った時の画角(遠い時)")]
    public float narrowFov = 30f;
    [Tooltip("ズームの速さ")]
    public float zoomSpeed = 2f;

    Camera cam;
    float nextSearchTime;

    void Awake()
    {
        cam = GetComponent<Camera>();
    }

    void LateUpdate()
    {
        if (ball == null)
        {
            TryFindBall();
            if (ball == null) return;
        }

        Vector3 target = ball.position + Vector3.up * aimHeight;
        Vector3 dir = target - transform.position;
        if (dir.sqrMagnitude < 0.0001f) return;

        // 向きをなめらかにボールへ向ける(フレームレートに左右されない補間)
        float t = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
        Quaternion want = Quaternion.LookRotation(dir, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, want, t);

        if (autoZoom)
        {
            float k = Mathf.InverseLerp(nearDistance, farDistance, dir.magnitude);
            float wantFov = Mathf.Lerp(wideFov, narrowFov, k);
            float tz = 1f - Mathf.Exp(-zoomSpeed * Time.deltaTime);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, wantFov, tz);
        }
    }

    // NetBall を名前で探す(1秒に1回まで)。NetBall の書き方に依存しないようにしている
    void TryFindBall()
    {
        if (Time.unscaledTime < nextSearchTime) return;
        nextSearchTime = Time.unscaledTime + 1f;

        foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
        {
            if (mb != null && mb.GetType().Name == "NetBall")
            {
                ball = mb.transform;
                return;
            }
        }
    }

    // シーンビューでボールへの線を表示
    void OnDrawGizmosSelected()
    {
        if (ball == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(transform.position, ball.position);
    }
}
