using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

/// <summary>
/// 接続係。NetworkManager と同じオブジェクトに付ける。
///
///   X(PC: H)= 部屋を作る(ホスト)
///   Y(PC: J)= 参加する。同じWi-Fi内のホストを自動で探してつなぐ
///   B(PC: Esc)= 探すのをやめる
///
/// 自動で探す仕組み: ホストが1秒ごとに「ここにいるよ」という合図(UDPブロードキャスト)を出し、
/// 参加側がそれを受け取って、送り主のIPアドレスにつなぐ。
/// 見つからない環境では Manual Host Ip にホストのIPを直接書けば、探さずにつなぐ。
///
/// マッチング画面を別シーンにする場合: このオブジェクトはマッチング用シーンに置き、
/// Lobby Scene Name にそのシーン名を書く。切断されたら自動でそのシーンに戻る。
/// UIのボタンから使う時は HostFromUI / JoinFromUI / CancelFromUI を OnClick に割り当てる。
/// </summary>
public class NetLauncher : MonoBehaviour
{
    public static NetLauncher Instance { get; private set; }

    [Header("ポート(2台で同じ値にする)")]
    [SerializeField] private ushort gamePort = 7777;
    [SerializeField] private int discoveryPort = 47777;

    [Header("シーン")]
    [Tooltip("マッチング画面のシーン名。切断時にここへ戻る。1シーンだけで作る場合は空のまま")]
    [SerializeField] private string lobbySceneName = "";

    [Header("つながらない時の保険")]
    [Tooltip("ホストのIPアドレスを直接指定(例: 192.168.0.10)。空なら自動で探す")]
    [SerializeField] private string manualHostIp = "";
    [Tooltip("PCでは、この秒数探して見つからなければ同じPC内(127.0.0.1)につなぐ。1台でのテスト用")]
    [SerializeField] private float pcLocalFallbackSeconds = 3f;
    [SerializeField] private float connectTimeoutSeconds = 8f;

    private const string Magic = "KOMABA_VR_BALL_1";
    private const string MenuText = "X: HOST   Y: JOIN";

    private enum Phase { Menu, Searching, Connecting, Online }

    private static string carryNote = ""; // シーンをまたいで表示するメッセージ

    private Phase phase = Phase.Menu;
    private string note = "";
    private float phaseTimer;
    private float broadcastTimer;
    private UdpClient sender;
    private UdpClient listener;
    private byte[] magicBytes;
#if UNITY_ANDROID && !UNITY_EDITOR
    private AndroidJavaObject multicastLock;
#endif

    /// <summary>NetHud が表示する文字列。</summary>
    public string Status { get; private set; }

    private void Awake()
    {
        Instance = this;
        magicBytes = Encoding.ASCII.GetBytes(Magic);
        note = carryNote;
        carryNote = "";
        Status = MenuText;
    }

    // ---------------- UIボタン用 ----------------

    public void HostFromUI()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && phase == Phase.Menu && !nm.IsListening) StartHost(nm);
    }

    public void JoinFromUI()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && phase == Phase.Menu && !nm.IsListening) StartJoin(nm);
    }

    /// <summary>探すのをやめる/部屋を閉じる/部屋から抜ける。</summary>
    public void CancelFromUI()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && phase != Phase.Menu) BackToMenu(nm, "");
    }

    private void OnDestroy()
    {
        CloseSockets();
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null)
        {
            Status = "NO NETWORK MANAGER";
            return;
        }

        switch (phase)
        {
            case Phase.Menu:
                Status = note.Length > 0 ? note + "\n" + MenuText : MenuText;
                if (nm.IsListening) break; // 前回の切断処理がまだ終わっていない
                if (NetInput.HostPressed()) StartHost(nm);
                else if (NetInput.JoinPressed()) StartJoin(nm);
                break;

            case Phase.Searching:
                phaseTimer += Time.deltaTime;
                Status = "SEARCHING HOST...\nB: CANCEL";
                if (NetInput.CancelPressed())
                {
                    BackToMenu(nm, "");
                    break;
                }
                string found = PollDiscovery();
                if (found == null && Application.platform != RuntimePlatform.Android && phaseTimer > pcLocalFallbackSeconds)
                {
                    found = "127.0.0.1";
                }
                if (found != null) Connect(nm, found);
                break;

            case Phase.Connecting:
                phaseTimer += Time.deltaTime;
                Status = "CONNECTING...";
                if (nm.IsConnectedClient) phase = Phase.Online;
                else if (!nm.IsListening || phaseTimer > connectTimeoutSeconds) BackToMenu(nm, "CONNECT FAILED");
                break;

            case Phase.Online:
                Status = "";
                if (!nm.IsListening || (!nm.IsServer && !nm.IsConnectedClient))
                {
                    BackToMenu(nm, "DISCONNECTED");
                    break;
                }
                if (nm.IsServer) Broadcast();
                break;
        }
    }

    // ---------------- ホスト ----------------

    private void StartHost(NetworkManager nm)
    {
        UnityTransport transport = GetTransport(nm);
        if (transport == null) { note = "NO UNITY TRANSPORT"; return; }

        // 第3引数 "0.0.0.0" = 他の端末からの接続を受け付ける
        transport.SetConnectionData("127.0.0.1", gamePort, "0.0.0.0");
        if (!nm.StartHost())
        {
            note = "HOST FAILED";
            return;
        }

        note = "";
        broadcastTimer = 0f;
        phase = Phase.Online;
    }

    private void Broadcast()
    {
        broadcastTimer -= Time.deltaTime;
        if (broadcastTimer > 0f) return;
        broadcastTimer = 1f;

        try
        {
            if (sender == null)
            {
                sender = new UdpClient();
                sender.EnableBroadcast = true;
            }
            sender.Send(magicBytes, magicBytes.Length, new IPEndPoint(IPAddress.Broadcast, discoveryPort));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetLauncher] 合図の送信に失敗: " + e.Message, this);
        }
    }

    // ---------------- 参加 ----------------

    private void StartJoin(NetworkManager nm)
    {
        note = "";
        string ip = manualHostIp != null ? manualHostIp.Trim() : "";
        if (ip.Length > 0)
        {
            Connect(nm, ip);
            return;
        }

        try
        {
            AcquireMulticastLock();
            listener = new UdpClient();
            listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort));
            phaseTimer = 0f;
            phase = Phase.Searching;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetLauncher] ホストを探す準備に失敗: " + e.Message, this);
            CloseSockets();
            note = "SEARCH FAILED";
        }
    }

    /// <summary>ホストの合図が届いていれば、そのIPアドレスを返す。</summary>
    private string PollDiscovery()
    {
        if (listener == null) return null;
        try
        {
            while (listener.Available > 0)
            {
                IPEndPoint from = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = listener.Receive(ref from);
                if (data != null && Encoding.ASCII.GetString(data) == Magic) return from.Address.ToString();
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetLauncher] 合図の受信に失敗: " + e.Message, this);
        }
        return null;
    }

    private void Connect(NetworkManager nm, string ip)
    {
        CloseSockets();

        UnityTransport transport = GetTransport(nm);
        if (transport == null) { BackToMenu(nm, "NO UNITY TRANSPORT"); return; }

        transport.SetConnectionData(ip, gamePort);
        if (!nm.StartClient())
        {
            BackToMenu(nm, "CONNECT FAILED");
            return;
        }

        Debug.Log("[NetLauncher] " + ip + " に接続します", this);
        phaseTimer = 0f;
        phase = Phase.Connecting;
    }

    // ---------------- 共通 ----------------

    private void BackToMenu(NetworkManager nm, string message)
    {
        CloseSockets();
        if (nm.IsListening) nm.Shutdown();
        note = message;
        phase = Phase.Menu;

        // ゲームのシーンにいる時に切れたら、マッチング画面へ戻る。
        // NetworkManager はシーンをまたいで残るので、マッチング画面側の新しいものと
        // 二重にならないよう、古い方(このオブジェクト)は消しておく。
        string lobby = lobbySceneName != null ? lobbySceneName.Trim() : "";
        if (lobby.Length > 0 && UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != lobby)
        {
            carryNote = message;
            Destroy(nm.gameObject);
            UnityEngine.SceneManagement.SceneManager.LoadScene(lobby);
        }
    }

    private static UnityTransport GetTransport(NetworkManager nm)
    {
        UnityTransport t = nm.NetworkConfig != null ? nm.NetworkConfig.NetworkTransport as UnityTransport : null;
        if (t == null) t = nm.GetComponent<UnityTransport>();
        return t;
    }

    private void CloseSockets()
    {
        if (sender != null) { sender.Close(); sender = null; }
        if (listener != null) { listener.Close(); listener = null; }
        ReleaseMulticastLock();
    }

    // Android(Quest)は省電力のためブロードキャストの受信を止めることがあるので、探している間だけ解除する
    private void AcquireMulticastLock()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            if (multicastLock != null) return;
            using (AndroidJavaClass player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (AndroidJavaObject activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (AndroidJavaObject wifi = activity.Call<AndroidJavaObject>("getSystemService", "wifi"))
            {
                multicastLock = wifi.Call<AndroidJavaObject>("createMulticastLock", "komaba_vr_ball");
                multicastLock.Call("acquire");
            }
        }
        catch (Exception e)
        {
            multicastLock = null;
            Debug.LogWarning("[NetLauncher] MulticastLock を取得できませんでした: " + e.Message, this);
        }
#endif
    }

    private void ReleaseMulticastLock()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        try
        {
            if (multicastLock != null) multicastLock.Call("release");
        }
        catch (Exception) { }
        multicastLock = null;
#endif
    }
}