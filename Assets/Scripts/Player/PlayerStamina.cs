using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Thể lực của người chơi. Gắn lên Player (cùng PlayerMotor).
/// PlayerMotor tự gọi DrainSprint khi chạy và TryJump khi nhảy.
/// Cạn kiệt thì không chạy/nhảy được cho tới khi hồi đủ recoverThreshold.
/// </summary>
public class PlayerStamina : MonoBehaviour
{
    [Header("Stamina")]
    [SerializeField, Min(1f)] private float maxStamina = 40f;
    [SerializeField] private float sprintDrainPerSecond = 8f;
    [SerializeField] private float jumpCost = 10f; // 0 = nhảy không tốn

    [Header("Hồi phục")]
    [SerializeField] private float regenPerSecond = 10f;
    [SerializeField] private float regenDelay = 1f;
    [Tooltip("Sau khi cạn kiệt, phải hồi tới mức này (0..1) mới được chạy lại")]
    [SerializeField, Range(0f, 1f)] private float recoverThreshold = 0.25f;

    [Header("UI")]
    [SerializeField] private StatBar staminaBar;

    [Header("Events")]
    public UnityEvent onExhausted; // vd: tiếng thở dốc
    public UnityEvent onRecovered;

    public float Current { get; private set; }
    public float Max => maxStamina;
    public float Normalized => Current / maxStamina;
    public bool IsExhausted { get; private set; }
    public bool CanSprint => !IsExhausted && Current > 0f;

    private float regenTimer;
    private bool drainedThisFrame;

    private void Awake() => Current = maxStamina;
    private void Start() => Refresh();

    /// <summary>Gọi mỗi frame khi đang chạy (truyền Time.deltaTime).</summary>
    public void DrainSprint(float dt)
    {
        drainedThisFrame = true;
        Change(-sprintDrainPerSecond * dt);

        if (Current <= 0f) Exhaust();
    }

    /// <summary>Trừ stamina khi nhảy. Trả về false nếu không đủ.</summary>
    public bool TryJump()
    {
        if (jumpCost <= 0f) return true;
        if (IsExhausted || Current < jumpCost) return false;

        Change(-jumpCost);
        regenTimer = regenDelay;
        return true;
    }

    // Hồi phục xử lý ở LateUpdate để chắc chắn đã biết frame này có chạy hay không
    private void LateUpdate()
    {
        float dt = Time.deltaTime;

        if (drainedThisFrame)
        {
            regenTimer = regenDelay;
            drainedThisFrame = false;
        }
        else
        {
            regenTimer = Mathf.Max(0f, regenTimer - dt);
            if (regenTimer <= 0f && Current < maxStamina)
                Change(regenPerSecond * dt);
        }

        if (IsExhausted && Normalized >= recoverThreshold)
        {
            IsExhausted = false;
            onRecovered.Invoke();
        }
    }

    private void Exhaust()
    {
        if (IsExhausted) return;

        IsExhausted = true;
        onExhausted.Invoke();
    }

    private void Change(float delta)
    {
        float clamped = Mathf.Clamp(Current + delta, 0f, maxStamina);
        if (Mathf.Approximately(clamped, Current)) return;

        Current = clamped;
        Refresh();
    }

    private void Refresh()
    {
        if (staminaBar != null) staminaBar.SetValue(Current, maxStamina);
    }
}