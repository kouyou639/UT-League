using TMPro;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// ゴールが決まった瞬間の演出(音・パーティクル・文字・コントローラーの振動)。
/// ゲームのシーンに1つ置く。NetworkObject は不要(各端末が自分で再生する)。
///
/// 仕組み: MatchManager.State を毎フレーム見て、Goal に変わった瞬間に1回だけ再生する。
/// 決めたチームは MatchManager.LastScorer、自分のチームは MatchManager.LocalTeam で分かる。
/// MatchManager.cs は変更しない。
///
/// どの枠も空のままでよい(空の演出は飛ばすだけ)。
/// </summary>
public class GoalEffect : MonoBehaviour
{
    [Header("音")]
    [SerializeField] private AudioSource audioSource;
    [Tooltip("自分のチームが決めた時の音")]
    [SerializeField] private AudioClip scoredClip;
    [Tooltip("相手に決められた時の音(空なら Scored Clip を使う)")]
    [SerializeField] private AudioClip concededClip;
    [Range(0f, 1f)]
    [SerializeField] private float volume = 1f;

    [Header("パーティクル(Play On Awake はオフにしておく)")]
    [Tooltip("BLUE が得点した時に出す(RED が守るゴールの所に置く)")]
    [SerializeField] private ParticleSystem[] blueScoredParticles;
    [Tooltip("RED が得点した時に出す(BLUE が守るゴールの所に置く)")]
    [SerializeField] private ParticleSystem[] redScoredParticles;

    [Header("文字(任意。NetHud とは別のテキストを割り当てる)")]
    [SerializeField] private TMP_Text text;
    [SerializeField] private string scoredMessage = "GOAL!";
    [SerializeField] private string concededMessage = "GOAL...";
    [SerializeField] private Color blueColor = new Color(0.25f, 0.6f, 1f);
    [SerializeField] private Color redColor = new Color(1f, 0.3f, 0.3f);
    [Tooltip("文字を出しておく秒数(MatchManager の Goal Pause Seconds 以下にする)")]
    [SerializeField] private float textSeconds = 2.5f;
    [Tooltip("出た瞬間の大きさ(1 = そのまま)。ここから元の大きさへ縮む")]
    [SerializeField] private float popScale = 1.8f;
    [SerializeField] private float popSeconds = 0.35f;
    [Tooltip("文字をいつも自分のほうへ向ける(フィールドに置いた文字用。2人とも正面から読める)。Canvas の中の文字ならオフにする")]
    [SerializeField] private bool faceCamera = true;
    [Tooltip("オン: 文字を自分の目の前に出す(頭の動きについてくる)/ オフ: シーンに置いた場所に出す")]
    [SerializeField] private bool followCamera = true;
    [Tooltip("目の前に出す時の距離(m)")]
    [SerializeField] private float followDistance = 3f;
    [Tooltip("目の前に出す時の上下のずれ(m)。+ で上")]
    [SerializeField] private float followHeight = 0.3f;

    [Header("コントローラーの振動(Quest)")]
    [SerializeField] private bool haptics = true;
    [Range(0f, 1f)]
    [SerializeField] private float scoredAmplitude = 0.8f;
    [Range(0f, 1f)]
    [SerializeField] private float concededAmplitude = 0.3f;
    [SerializeField] private float hapticSeconds = 0.4f;

    private MatchManager manager;
    private MatchState prevState;
    private Vector3 textBaseScale = Vector3.one;
    private float textElapsed = -1f; // 0 以上 = 文字を表示中

    private void Awake()
    {
        if (text != null)
        {
            textBaseScale = text.transform.localScale;
            // GameObject ごと消すと、同じオブジェクトに付いたこのスクリプトも止まるので enabled を使う
            text.enabled = false;
        }
    }

    private void Update()
    {
        MatchManager m = MatchManager.Instance;
        if (m == null || !m.IsSpawned)
        {
            // 試合から抜けた時だけ文字を消す(1人でのテスト中は消さない)
            if (manager != null)
            {
                manager = null;
                HideText();
            }
            UpdateText();
            return;
        }

        MatchState s = m.State.Value;
        if (m != manager)
        {
            // 初めて見た(シーンに入った直後・再戦後)。この時点の状態では再生しない
            manager = m;
            prevState = s;
        }
        else if (s != prevState)
        {
            if (s == MatchState.Goal) Play(m.LastScorer.Value, m.LastScorer.Value == m.LocalTeam);
            else if (prevState == MatchState.Goal) HideText();
            prevState = s;
        }

        UpdateText();
    }

    /// <summary>演出を1回再生する。scoringTeam: 0 = BLUE / 1 = RED、mine: 自分のチームが決めたか。</summary>
    private void Play(int scoringTeam, bool mine)
    {
        // 音
        AudioClip clip = (mine || concededClip == null) ? scoredClip : concededClip;
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, volume);

        // パーティクル
        ParticleSystem[] particles = scoringTeam == 0 ? blueScoredParticles : redScoredParticles;
        if (particles != null)
        {
            for (int i = 0; i < particles.Length; i++)
            {
                if (particles[i] != null) particles[i].Play(true);
            }
        }

        // 文字
        if (text != null)
        {
            text.text = mine ? scoredMessage : concededMessage;
            text.color = scoringTeam == 0 ? blueColor : redColor;
            text.transform.localScale = textBaseScale * popScale;
            text.enabled = true;
            textElapsed = 0f;
        }

        // 振動
        if (haptics)
        {
            float amplitude = mine ? scoredAmplitude : concededAmplitude;
            Vibrate(XRNode.LeftHand, amplitude, hapticSeconds);
            Vibrate(XRNode.RightHand, amplitude, hapticSeconds);
        }
    }

    private void UpdateText()
    {
        if (text == null || textElapsed < 0f) return;

        textElapsed += Time.deltaTime;
        if (textElapsed >= textSeconds)
        {
            HideText();
            return;
        }

        // 大きく出て、すばやく元の大きさへ縮む
        float t = popSeconds > 0f ? Mathf.Clamp01(textElapsed / popSeconds) : 1f;
        float eased = 1f - (1f - t) * (1f - t);
        text.transform.localScale = textBaseScale * Mathf.Lerp(popScale, 1f, eased);

        Camera cam = (followCamera || faceCamera) ? Camera.main : null;
        if (cam != null && followCamera)
        {
            // 自分の目の前に出す
            Transform c = cam.transform;
            text.transform.position = c.position + c.forward * followDistance + c.up * followHeight;
            text.transform.rotation = c.rotation;
        }
        else if (cam != null)
        {
            // 置いた場所のまま、自分のほうへ向ける(上下には傾けない)
            Vector3 dir = text.transform.position - cam.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f) text.transform.rotation = Quaternion.LookRotation(dir);
        }
    }

    private void HideText()
    {
        if (textElapsed < 0f) return;
        textElapsed = -1f;
        if (text != null)
        {
            text.enabled = false;
            text.transform.localScale = textBaseScale;
        }
    }

    private static void Vibrate(XRNode node, float amplitude, float seconds)
    {
        if (amplitude <= 0f || seconds <= 0f) return;
        InputDevice device = InputDevices.GetDeviceAtXRNode(node);
        if (device.isValid) device.SendHapticImpulse(0, amplitude, seconds);
    }

    // ---------------- 1人での確認用 ----------------
    // 再生中に、Inspector のコンポーネント名を右クリック → 下の項目を選ぶと、対戦しなくても演出だけ試せる

    [ContextMenu("テスト: BLUE のゴール(自分が決めた)")]
    private void TestBlueScored()
    {
        Play(0, true);
    }

    [ContextMenu("テスト: RED のゴール(相手に決められた)")]
    private void TestRedScored()
    {
        Play(1, false);
    }
}