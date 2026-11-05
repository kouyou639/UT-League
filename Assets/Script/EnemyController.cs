using UnityEngine;

public class EnemyController : MonoBehaviour
{
    public Transform ball;         // ボール
    public float moveSpeed = 3f;   // 移動速度
    public float rotateSpeed = 5f; // 回転速度

    void Update()
    {
        if (ball == null) return;

        // ボールの方向を向く
        Vector3 direction = (ball.position - transform.position).normalized;
        Quaternion targetRot = Quaternion.LookRotation(direction);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotateSpeed * Time.deltaTime);

        // 前に進む
        transform.position += transform.forward * moveSpeed * Time.deltaTime;
    }
}
