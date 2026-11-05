using System.Collections;
using UnityEngine;
using UnityEngine.AI;

public class GoalController : MonoBehaviour
{
    [System.Serializable]
    public class ResetTarget
    {
        public Rigidbody body;
        [Tooltip("空なら、ゲーム開始時の位置・向きに戻す")]
        public Transform respawnPoint;
        [HideInInspector] public Vector3 initPos;
        [HideInInspector] public Quaternion initRot;
    }

    [Header("参照")]
    [SerializeField] private Rigidbody ball;                 // ゴール判定の対象
    [SerializeField] private Behaviour[] disableOnGoal;      // PlayerController、敵のAIなど
    [SerializeField] private CountdownController countdown;

    [Header("ゴール判定")]
    [Tooltip("0で完全に内側。大きくすると、さらに奥まで入らないとゴールにならない")]
    [SerializeField] private float insideMargin = 0f;

    [Header("リセット対象(Player・ボール・敵)")]
    [SerializeField] private ResetTarget[] resetTargets;

    [Header("ゴール演出")]
    [SerializeField] private AudioSource bgmSource;
    [SerializeField] private AudioClip goalBgm;
    [Range(0f, 1f)] [SerializeField] private float goalBgmVolume = 1f;
    [SerializeField] private GameObject goalUI;
    [SerializeField] private float goalShowSeconds = 4f;
    [SerializeField] private bool resumeBgmAfter = true;

    private AudioSource goalAudio;
    private Collider goalTrigger;
    private bool goaled;

    private void Awake()
    {
        goalAudio = gameObject.AddComponent<AudioSource>();
        goalAudio.playOnAwake = false;
        if (goalUI != null) goalUI.SetActive(false);

        goalTrigger = GetComponent<Collider>();

        // 開始時の位置を記録
        foreach (var t in resetTargets)
        {
            if (t.body == null) continue;
            t.initPos = t.body.position;
            t.initRot = t.body.rotation;
        }
    }

    // ボールがゲートに完全に入った時だけゴール
    private void OnTriggerStay(Collider other)
    {
        if (goaled) return;
        if (ball == null || other.attachedRigidbody != ball) return;
        if (!IsFullyInside(other)) return;

        goaled = true;
        StartCoroutine(GoalSequence());
    }

    private bool IsFullyInside(Collider ballCol)
    {
        Bounds g = goalTrigger.bounds;
        Bounds b = ballCol.bounds;

        g.Expand(-insideMargin * 2f);

        return g.Contains(b.min) && g.Contains(b.max);
    }

    private IEnumerator GoalSequence()
    {
        // 1) 操作停止 + BGM + UI
        foreach (var b in disableOnGoal) if (b != null) b.enabled = false;

        if (bgmSource != null) bgmSource.Pause();
        if (goalBgm != null) goalAudio.PlayOneShot(goalBgm, goalBgmVolume);
        if (goalUI != null) goalUI.SetActive(true);

        yield return new WaitForSecondsRealtime(goalShowSeconds);

        // 2) 後片付け
        if (goalUI != null) goalUI.SetActive(false);
        goalAudio.Stop();
        if (bgmSource != null && resumeBgmAfter) bgmSource.UnPause();

        // 3) 全員を元の位置へ
        foreach (var t in resetTargets) ResetBody(t);

        // 4) カウントダウン開始(固定/解除は向こうがやる)
        countdown.StartCountdown();

        goaled = false;
    }

    private void ResetBody(ResetTarget t)
    {
        if (t.body == null) return;

        Vector3 pos = t.respawnPoint != null ? t.respawnPoint.position : t.initPos;
        Quaternion rot = t.respawnPoint != null ? t.respawnPoint.rotation : t.initRot;

        // 速度リセット(isKinematic=false の間にしか効かない)
        if (!t.body.isKinematic)
        {
#if UNITY_6000_0_OR_NEWER
            t.body.linearVelocity = Vector3.zero;
#else
            t.body.velocity = Vector3.zero;
#endif
            t.body.angularVelocity = Vector3.zero;
        }

        // NavMeshAgent(敵)がいる場合は Warp で戻す
        var agent = t.body.GetComponent<NavMeshAgent>();
        if (agent != null && agent.enabled)
        {
            agent.ResetPath();
            agent.Warp(pos);
            t.body.rotation = rot;
            t.body.transform.rotation = rot;
            return;
        }

        t.body.position = pos;
        t.body.rotation = rot;
        t.body.transform.SetPositionAndRotation(pos, rot);
    }
}