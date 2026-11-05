using UnityEngine;
using UnityEngine.Events;
using TMPro;

/// <summary>
/// 制限時間カウントダウン。
/// 空のGameObjectに付けて、timerText に TextMeshPro(UI)を割り当てる。
/// VR対応時は Canvas を World Space にして、Playerの子(視界の端など)に置く。
/// </summary>
public class GameTimer : MonoBehaviour
{
    [Header("設定")]
    [SerializeField] private float timeLimit = 180f;      // 制限時間(秒)
    [SerializeField] private bool startOnAwake = true;    // 開始と同時にカウントするか
    [SerializeField] private bool useUnscaledTime = false; // true: Time.timeScale の影響を受けない

    [Header("表示")]
    [SerializeField] private TMP_Text timerText;          // 残り時間を表示するText
    [SerializeField] private float warningTime = 10f;     // この秒数以下で警告色にする
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color warningColor = Color.red;

    [Header("イベント")]
    public UnityEvent onTimeUp;                           // 時間切れ時に呼ばれる(Inspectorで登録可)

    public float RemainingTime { get; private set; }
    public bool IsRunning { get; private set; }
    public bool IsTimeUp { get; private set; }

    private void Awake()
    {
        ResetTimer();
        if (startOnAwake) StartTimer();
    }

    private void Update()
    {
        if (!IsRunning) return;

        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        RemainingTime -= dt;

        if (RemainingTime <= 0f)
        {
            RemainingTime = 0f;
            IsRunning = false;
            IsTimeUp = true;
            UpdateDisplay();
            onTimeUp?.Invoke();
            return;
        }

        UpdateDisplay();
    }

    /// <summary>カウント開始(一時停止からの再開も兼ねる)</summary>
    public void StartTimer()
    {
        if (IsTimeUp) return;
        IsRunning = true;
    }

    /// <summary>一時停止</summary>
    public void PauseTimer() => IsRunning = false;

    /// <summary>初期状態に戻す(停止状態)</summary>
    public void ResetTimer()
    {
        RemainingTime = timeLimit;
        IsRunning = false;
        IsTimeUp = false;
        UpdateDisplay();
    }

    /// <summary>リセットして即スタート</summary>
    public void RestartTimer()
    {
        ResetTimer();
        StartTimer();
    }

    /// <summary>残り時間を加算(ボーナスなど)。マイナス値で減算</summary>
    public void AddTime(float seconds)
    {
        if (IsTimeUp) return;
        RemainingTime = Mathf.Max(0f, RemainingTime + seconds);
        UpdateDisplay();
    }

    private void UpdateDisplay()
    {
        if (timerText == null) return;

        // 切り上げ表示(0.1秒残っていても「0:01」。0:00 は本当に終了した時だけ)
        int total = Mathf.CeilToInt(RemainingTime);
        int minutes = total / 60;
        int seconds = total % 60;
        timerText.text = $"{minutes}:{seconds:00}";
        timerText.color = RemainingTime <= warningTime ? warningColor : normalColor;
    }
}