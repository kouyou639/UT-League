using UnityEngine;

public class BoardTilt : MonoBehaviour
{
    [SerializeField] Transform player;          // Player本体(CharacterControllerがある方)
    [SerializeField] float groundRayLength = 1.5f;
    [SerializeField] float tiltSpeed = 10f;
    [SerializeField] LayerMask groundMask = ~0;

    void LateUpdate()
    {
        if (player == null) return;

        Vector3 origin = player.position + Vector3.up * 0.5f;
        Quaternion yaw = Quaternion.Euler(0f, player.eulerAngles.y, 0f);
        Quaternion target = yaw; // 空中では水平に戻す

        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit,
                            groundRayLength, groundMask, QueryTriggerInteraction.Ignore))
        {
            target = Quaternion.FromToRotation(Vector3.up, hit.normal) * yaw;
        }

        transform.rotation = Quaternion.Slerp(transform.rotation, target,
                                              tiltSpeed * Time.deltaTime);
    }
}