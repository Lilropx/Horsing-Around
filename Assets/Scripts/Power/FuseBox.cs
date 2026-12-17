using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Cầu dao / máy phát điện. Nhấn E khi nhà mất điện hoặc có đèn bị phá để bắt đầu reset.
/// Reset mất resetDuration giây, người chơi phải đứng gần; đi xa là bị huỷ.
/// Reset rất ồn (kéo cần gạt, máy chạy) -> có thể gọi quái tới.
/// </summary>
public class FuseBox : Interactable
{
    [Header("Reset")]
    [SerializeField] private float resetDuration = 4f;
    [SerializeField] private float maxDistance = 2.6f;
    [SerializeField] private float startNoiseRadius = 12f;
    [SerializeField] private float finishNoiseRadius = 20f;

    [Header("Visual")]
    [SerializeField] private Transform lever;
    [SerializeField] private Vector3 leverDownEuler = new Vector3(-110f, 0f, 0f);
    [SerializeField] private Renderer statusLamp;
    [SerializeField] private Color okColor = new Color(0.2f, 1f, 0.3f);
    [SerializeField] private Color faultColor = new Color(1f, 0.15f, 0.1f);

    [Header("Events")]
    public UnityEvent onResetStarted;   // tiếng cần gạt
    public UnityEvent onResetCancelled;
    public UnityEvent onResetCompleted; // tiếng máy chạy lại

    public bool IsResetting { get; private set; }
    public float ResetProgress { get; private set; }

    private Transform player;
    private Quaternion leverUp;
    private MaterialPropertyBlock mpb;
    private bool lastFault;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        if (lever != null) leverUp = lever.localRotation;
        mpb = new MaterialPropertyBlock();
    }

    private void Start()
    {
        UpdateLamp(true);
        // Cầu dao đang ngắt: xẹt lửa cho dễ tìm trong bóng tối
        TaskTell.AddToggle(gameObject, TaskTell.Kind.Sparks, () => PowerSystem.Instance != null && PowerSystem.Instance.NeedsReset);
    }

    public override string OnLook()
    {
        PowerSystem power = PowerSystem.Instance;
        if (IsResetting) return $"Resetting breaker... {Mathf.RoundToInt(ResetProgress * 100f)}%";
        if (power == null) return "Fuse box";
        return power.NeedsReset ? "Reset fuse box" : "Fuse box (power OK)";
    }

    protected override void Interact()
    {
        PowerSystem power = PowerSystem.Instance;
        if (IsResetting || power == null || !power.NeedsReset) return;

        if (player == null)
        {
            PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
            if (pi != null) player = pi.transform;
        }

        IsResetting = true;
        NetSfx.Player(PlayerSfx.FuseLever, transform.position, 0.8f, 14f, 0.05f);
        ResetProgress = 0f;
        NoiseSystem.Emit(transform.position, startNoiseRadius, NoiseType.Machine, gameObject);
        onResetStarted.Invoke();
    }

    private void Update()
    {
        UpdateLamp(false);
        if (!IsResetting) return;

        if (player != null && (player.position - transform.position).sqrMagnitude > maxDistance * maxDistance)
        {
            IsResetting = false;
            ResetProgress = 0f;
            SetLever(0f);
            ScreenOverlay.Instance.Toast("Reset interrupted - stay near the fuse box");
            onResetCancelled.Invoke();
            return;
        }

        ResetProgress = Mathf.Clamp01(ResetProgress + Time.deltaTime / Mathf.Max(0.1f, resetDuration));
        SetLever(ResetProgress);

        if (ResetProgress >= 1f)
        {
            IsResetting = false;
            SetLever(0f);
            PowerSystem.Instance?.RestorePower();
            NetWorld.RequestRestorePower(); // online (client): nhờ host khôi phục thật
            NetSfx.Player(PlayerSfx.PowerOn, transform.position, 0.9f, 20f, 0.02f);
            NoiseSystem.Emit(transform.position, finishNoiseRadius, NoiseType.Machine, gameObject);
            ScreenOverlay.Instance.Toast("Power restored");
            onResetCompleted.Invoke();
        }
    }

    private void SetLever(float t)
    {
        if (lever == null) return;
        // Kéo xuống rồi bật lên ở cuối
        float k = t < 0.85f ? t / 0.85f : 1f - (t - 0.85f) / 0.15f;
        lever.localRotation = leverUp * Quaternion.Euler(leverDownEuler * k);
    }

    private void UpdateLamp(bool force)
    {
        if (statusLamp == null) return;

        PowerSystem power = PowerSystem.Instance;
        bool fault = power != null && power.NeedsReset;
        if (!force && fault == lastFault) return;
        lastFault = fault;

        Color c = fault ? faultColor : okColor;
        statusLamp.GetPropertyBlock(mpb);
        mpb.SetColor(BaseColorId, c);
        mpb.SetColor(EmissionId, c * 2f);
        statusLamp.SetPropertyBlock(mpb);
    }
}
