using UnityEngine;

public class ThirdPersonCamera : MonoBehaviour
{
    public Transform target;      // 追従するプレイヤー
    public float distance = 6f;   // プレイヤーの後ろ方向の距離
    public float height = 3f;     // プレイヤーよりどれくらい上に置くか
    public float smoothSpeed = 10f; // 追従のなめらかさ

    void LateUpdate()
    {
        if (target == null) return;

        // プレイヤーの後ろ＋上の位置を計算
        Vector3 desiredPosition =
            target.position
            - target.forward * distance   // 後ろ
            + Vector3.up * height;        // 上

        // なめらかに追従
        transform.position = Vector3.Lerp(
            transform.position,
            desiredPosition,
            smoothSpeed * Time.deltaTime
        );

        // 少し上の方を狙って見る（頭〜少し上あたり）
        Vector3 lookTarget = target.position + Vector3.up * 1.5f;
        transform.LookAt(lookTarget);
    }
}
