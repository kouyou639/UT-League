using UnityEngine;
using Unity.Netcode;

public class LocalCharacterSetup : MonoBehaviour
{
    [Tooltip("ホスト側(BLUE)が操作するキャラ")]
    [SerializeField] private GameObject playerObject; // Player

    [Tooltip("参加側(RED)が操作するキャラ")]
    [SerializeField] private GameObject enemyObject;  // enemy

    private void Start()
    {
        bool isHost = NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;

        if (playerObject != null) playerObject.SetActive(isHost);
        if (enemyObject != null) enemyObject.SetActive(!isHost);
    }
}