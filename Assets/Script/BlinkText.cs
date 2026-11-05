using UnityEngine;
using TMPro;

public class BlinkText : MonoBehaviour
{
    [SerializeField] private float speed = 2f;      // 点滅の速さ
    [SerializeField] private float minAlpha = 0.2f; // 一番薄いときの透明度

    private TMP_Text text;

    void Awake()
    {
        text = GetComponent<TMP_Text>();
    }

    void Update()
    {
        // 0〜1を往復する値を作り、minAlpha〜1に変換
        float t = (Mathf.Sin(Time.time * speed) + 1f) * 0.5f;
        Color c = text.color;
        c.a = Mathf.Lerp(minAlpha, 1f, t);
        text.color = c;
    }
}