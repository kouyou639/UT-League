using UnityEngine;
using TMPro;

public class ResetManager : MonoBehaviour
{
    public TextMeshProUGUI scoreText;

    public Transform ball;          // ボール
    public Transform player;        // プレイヤー
    public Transform enemy;         // 敵プレイヤー

    public Transform ballStartPos;  // 最初の位置
    public Transform playerStartPos;
    public Transform enemyStartPos;

    private int score = 0;

    Rigidbody ballRb;
    Rigidbody playerRb;
    Rigidbody enemyRb;

    private void Awake()
    {
        if (ball != null)   ballRb   = ball.GetComponent<Rigidbody>();
        if (player != null) playerRb = player.GetComponent<Rigidbody>();
        if (enemy != null)  enemyRb  = enemy.GetComponent<Rigidbody>();
    }

    private void Start()
    {
        UpdateScoreUI();
    }

    private void OnTriggerEnter(Collider other)
    {
        // ボールが入ったときだけ
        if (other.CompareTag("Ball"))
        {
            score++;
            UpdateScoreUI();

            // いったん物理を止めてからリセット
            StartCoroutine(ResetRoutine());
        }
    }

    System.Collections.IEnumerator ResetRoutine()
    {
        // 0.1秒待ってからリセットすると、Trigger の中で連続発火しにくい
        yield return new WaitForSeconds(0.1f);

        ResetOne(ball, ballStartPos, ballRb, true);
        ResetOne(player, playerStartPos, playerRb, false);
        ResetOne(enemy, enemyStartPos, enemyRb, false);
    }

    void ResetOne(Transform obj, Transform start, Rigidbody rb, bool resetRotation)
    {
        if (obj == null || start == null) return;

        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;

            rb.position = start.position;
            if (resetRotation)
            {
                rb.rotation = start.rotation;
            }
            else
            {
                obj.rotation = start.rotation;
            }
        }
        else
        {
            obj.position = start.position;
            obj.rotation = start.rotation;
        }
    }

    void UpdateScoreUI()
    {
        if (scoreText != null)
        {
            scoreText.text = "Score: " + score;
        }
    }
}
