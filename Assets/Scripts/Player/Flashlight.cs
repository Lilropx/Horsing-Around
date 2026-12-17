using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Đèn pin luôn mang theo, bấm F bật/tắt (không chiếm ô túi đồ). Gắn lên Player;
/// tự tạo Spot Light con của camera nếu chưa gán.
/// - Pin tụt khi bật, gần hết thì chập chờn, hết thì tắt hẳn. Nhặt BatteryPickup để nạp.
/// - Có SafeLight (portable) nên bật đèn = người chơi KHÔNG ở trong tối (sanity, quái sợ sáng).
/// - IsIlluminating(): điểm có nằm trong chùm sáng không (quái sợ sáng bị chiếu thì biến mất).
/// </summary>
public class Flashlight : MonoBehaviour
{
    [SerializeField] private Key toggleKey = Key.F;
    [SerializeField] private Light spot;
    [Tooltip("Camera để gắn đèn. Để trống = PlayerLook.cam")]
    [SerializeField] private Camera cam;

    [Header("Pin")]
    [SerializeField, Range(0f, 100f)] private float startBattery = 100f;
    [Tooltip("% pin mất mỗi giây khi bật (1 = ~100 giây cho 1 cục pin đầy)")]
    [SerializeField] private float drainPerSecond = 1f;
    [Tooltip("Dưới mức này (%) đèn bắt đầu chập chờn")]
    [SerializeField] private float lowBattery = 15f;

    [Header("Chùm sáng")]
    [SerializeField] private float range = 16f;
    [SerializeField] private float spotAngle = 60f;
    [SerializeField] private float intensity = 6f;
    [SerializeField] private Color color = new Color(1f, 0.96f, 0.86f);

    [Header("Âm thanh")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip clickClip;

    public UnityEvent onToggle;
    public UnityEvent onBatteryEmpty;

    public float Battery { get; private set; }
    public bool IsOn { get; private set; }
    public float Range => range;

    private float flickerPhase;
    private float cycleScale = 1f;
    private bool flickerDim;

    private void Awake()
    {
        Battery = startBattery;

        if (cam == null && TryGetComponent(out PlayerLook look)) cam = look.cam;
        if (cam == null) cam = GetComponentInChildren<Camera>();

        if (spot == null)
        {
            var go = new GameObject("Flashlight");
            go.transform.SetParent(cam != null ? cam.transform : transform, false);
            go.transform.localPosition = new Vector3(0.18f, -0.15f, 0.1f);
            spot = go.AddComponent<Light>();
            go.AddComponent<SafeLight>().IsPortable = true; // bật đèn pin = không ở trong tối
        }

        spot.type = LightType.Spot;
        spot.range = range;
        spot.spotAngle = spotAngle;
        spot.innerSpotAngle = spotAngle * 0.55f;
        spot.intensity = intensity;
        spot.color = color;
        spot.shadows = LightShadows.Soft;
        spot.enabled = false;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        bool canControl = CursorLockManager.Instance == null || CursorLockManager.IsLocked;
        if (kb != null && canControl && !ChatSystem.Typing && kb[toggleKey].wasPressedThisFrame && !IsRestrainedOrDead())
            SetOn(!IsOn);

        if (IsOn)
        {
            Battery = Mathf.Max(0f, Battery - drainPerSecond * Time.deltaTime);
            if (Battery <= 0f)
            {
                SetOn(false);
                ScreenOverlay.Instance.Toast("Flashlight battery is dead");
                onBatteryEmpty.Invoke();
            }
        }

        UpdateBeam();
        ScreenOverlay.Instance.SetBattery(Battery / 100f, IsOn, flickerDim);
    }

    public void SetOn(bool on)
    {
        if (on && Battery <= 0f)
        {
            ScreenOverlay.Instance.Toast("No battery left - find batteries");
            return;
        }
        if (IsOn == on) return;

        IsOn = on;
        if (clickClip != null && audioSource != null) audioSource.PlayOneShot(clickClip);
        else NetSfx.Player(PlayerSfx.Flashlight, transform.position + Vector3.up * 0.4f, 0.5f, 6f, 0.05f);
        onToggle.Invoke();
        UpdateBeam();
    }

    /// <summary>Nạp pin (0..100). Trả về true nếu có nạp.</summary>
    public bool AddBattery(float percent)
    {
        if (Battery >= 99.9f) return false;
        Battery = Mathf.Min(100f, Battery + percent);
        return true;
    }

    /// <summary>Tốn thêm pin (vd: chiếu đuổi quái).</summary>
    public void Drain(float percent) => Battery = Mathf.Max(0f, Battery - percent);

    /// <summary>Điểm có đang bị chùm đèn chiếu trúng không (trong tầm, trong góc, không bị tường che).</summary>
    public bool IsIlluminating(Vector3 point, LayerMask occluders)
    {
        if (!IsOn || spot == null || !spot.enabled) return false;

        Vector3 from = spot.transform.position;
        Vector3 to = point - from;
        float dist = to.magnitude;
        if (dist > range || dist < 0.01f) return false;
        if (Vector3.Angle(spot.transform.forward, to) > spotAngle * 0.5f) return false;
        return !Physics.Linecast(from, point, occluders, QueryTriggerInteraction.Ignore);
    }

    private void UpdateBeam()
    {
        if (spot == null) return;

        if (!IsOn || Battery > lowBattery || lowBattery <= 0f)
        {
            flickerPhase = 0f;
            cycleScale = 1f;
            flickerDim = false;
            spot.enabled = IsOn;
            spot.intensity = IsOn ? intensity : 0f;
            return;
        }

        // A short dip every ~2 s becomes a longer dip every ~0.5 s.
        float remaining = Mathf.Clamp01(Battery / lowBattery);
        float period = Mathf.Lerp(0.5f, 2f, remaining * remaining);
        flickerPhase += Time.deltaTime / (period * cycleScale);
        if (flickerPhase >= 1f)
        {
            flickerPhase %= 1f;
            cycleScale = Random.Range(0.88f, 1.12f);
        }

        float duration = Mathf.Lerp(0.25f, 0.12f, remaining);
        float elapsed = flickerPhase * period * cycleScale;
        float edge = Mathf.Min(elapsed, duration - elapsed);
        float dip = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / 0.045f));
        flickerDim = dip > 0.5f;
        float fade = Mathf.Clamp01(Battery / Mathf.Min(1f, lowBattery));
        float output = Mathf.Lerp(0.45f, 1f, remaining) * fade;
        spot.enabled = true;
        spot.intensity = intensity * output * Mathf.Lerp(1f, 0.08f, dip);
    }

    private bool IsRestrainedOrDead()
    {
        if (TryGetComponent(out PlayerHealth h) && h.IsDead) return true;
        return TryGetComponent(out PlayerRestraint r) && r.IsRestrained;
    }
}
