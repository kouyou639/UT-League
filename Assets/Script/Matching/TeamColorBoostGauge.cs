using UnityEngine;
using UnityEngine.UI;
using Unity.Netcode;

public class TeamColorBoostGauge : MonoBehaviour
{
    [Tooltip("色を変えたいブーストゲージのImageをここに入れる(バーの塗りつぶし部分など、複数あってもOK)")]
    [SerializeField] private Image[] targetImages;

    [SerializeField] private Color blueColor = new Color(0.25f, 0.6f, 1f);
    [SerializeField] private Color redColor = new Color(1f, 0.25f, 0.25f);

    private void Start()
    {
        bool isBlue = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
        Color c = isBlue ? blueColor : redColor;

        foreach (var img in targetImages)
        {
            if (img != null) img.color = c;
        }
    }
}