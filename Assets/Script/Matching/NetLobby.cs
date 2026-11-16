using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// マッチング画面(別シーン)用。マッチング用シーンのどこかに付ける。
///  - 接続の状況を text に表示する
///  - ホスト側で2人そろったら、全員をゲームのシーンへ移動させる
///
/// ゲームのシーンは File > Build Profiles の Scene List に追加しておくこと。
/// NetworkManager の Enable Scene Management はオン(初期値)のままにする。
/// </summary>
public class NetLobby : MonoBehaviour
{
    [SerializeField] private TMP_Text text;
    [Tooltip("対戦するシーンの名前")]
    [SerializeField] private string gameSceneName = "Game";
    [Tooltip("2人そろってからシーンを切り替えるまでの秒数")]
    [SerializeField] private float startDelay = 2f;

    private float timer;
    private bool loading;
    private string shown;

    private void Update()
    {
        NetworkManager nm = NetworkManager.Singleton;
        NetLauncher launcher = NetLauncher.Instance;
        string s;

        bool inSession = nm != null && nm.IsListening && (nm.IsServer || nm.IsConnectedClient);
        if (!inSession)
        {
            s = launcher != null ? launcher.Status : "";
            timer = 0f;
            loading = false;
        }
        else
        {
            if (!loading && launcher != null && NetInput.CancelPressed())
            {
                launcher.CancelFromUI();
                return;
            }

            if (!nm.IsServer)
            {
                s = "MATCH FOUND!\nSTARTING...";
            }
            else if (nm.ConnectedClientsIds.Count < 2)
            {
                s = "ROOM OPEN\nWAITING FOR PLAYER 2...\nB: CLOSE";
                timer = 0f;
            }
            else
            {
                s = "MATCH FOUND!\nSTARTING...";
                timer += Time.deltaTime;
                if (!loading && timer >= startDelay)
                {
                    loading = true;
                    // ホストが呼ぶと、参加側も同じシーンに切り替わる
                    nm.SceneManager.LoadScene(gameSceneName, LoadSceneMode.Single);
                }
            }
        }

        if (text != null && s != shown)
        {
            shown = s;
            text.text = s;
        }
    }
}