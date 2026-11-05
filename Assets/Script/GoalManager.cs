using UnityEngine;
using TMPro;

public class GoalManager : MonoBehaviour
{
    public TextMeshProUGUI scoreText; // Canvas 上のスコアUI
    private int score = 0;

    private void Start()
    {
        UpdateScoreText();
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Ball"))
        {
            score++;
            UpdateScoreText();
        }
    }

    private void UpdateScoreText()
    {
        scoreText.text = "Score: " + score;
    }
}
