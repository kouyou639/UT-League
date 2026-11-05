using UnityEngine;
using TMPro;

public class GoalManagerTwoPlayers : MonoBehaviour
{
    public TextMeshProUGUI playerScoreText;
    public TextMeshProUGUI enemyScoreText;

    private int playerScore = 0;
    private int enemyScore = 0;

    // それぞれのタグ
    public string playerTag = "Player";
    public string enemyTag = "Enemy"; 

    private void Start()
    {
        UpdateUI();
    }

    private void OnTriggerEnter(Collider other)
    {
        Debug.Log("Collision: " + other.tag);

        if (other.CompareTag("Ball"))
        {
            // 親オブジェクトが誰かでスコアを分ける
            Transform owner = other.transform.root; // ボールを動かした相手

            if (owner.CompareTag(playerTag))
            {
                playerScore++;
                Debug.Log("Playerがゴール！");
            }
            else if (owner.CompareTag(enemyTag))
            {
                enemyScore++;
                Debug.Log("Enemyがゴール！");
            }

            UpdateUI();
        }
    }

    private void UpdateUI()
    {
        playerScoreText.text = "Player Score: " + playerScore;
        enemyScoreText.text = "Enemy Score: " + enemyScore;
    }
}
