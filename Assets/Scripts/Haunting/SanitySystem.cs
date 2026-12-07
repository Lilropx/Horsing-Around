using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// Gắn lên Player. Ở trong bóng tối thì tụt sanity, đứng gần SafeLight thì hồi.
/// Ma (Poltergeist) cũng gọi Damage() để hù.
/// </summary>
public class SanitySystem : MonoBehaviour
{
    [Header("Sanity")]
    [SerializeField] private float maxSanity = 100f;
    [SerializeField] private float drainInDark = 1.5f;   // mỗi giây
    [SerializeField] private float recoverInLight = 3f;  // mỗi giây

    [Tooltip("Độ cao điểm kiểm tra ánh sáng so với chân (ngang ngực/đầu)")]
    [SerializeField] private float lightCheckHeight = 1.2f;

    [Header("UI (tuỳ chọn, chọn 1)")]
    [SerializeField] private StatBar sanityStatBar; // giống thanh HP/Stamina
    [SerializeField] private Image sanityBar;       // Image Type = Filled

    [Header("Events")]
    public UnityEvent<float> onSanityChanged; // 0..1, nối vào hiệu ứng (vignette, âm thanh...)
    public UnityEvent onSanityDepleted;

    public float Current { get; private set; }
    public float Normalized => Current / maxSanity;
    public bool IsDepleted => Current <= 0f;

    private void Awake() => Current = maxSanity;
    private void Start() => Refresh();

    private void Update()
    {
        bool lit = SafeLight.IsLit(transform.position + Vector3.up * lightCheckHeight);
        Change((lit ? recoverInLight : -drainInDark) * Time.deltaTime);
    }

    public void Damage(float amount) => Change(-Mathf.Abs(amount));
    public void Restore(float amount) => Change(Mathf.Abs(amount));

    private void Change(float delta)
    {
        float before = Current;
        Current = Mathf.Clamp(Current + delta, 0f, maxSanity);

        if (Mathf.Approximately(before, Current)) return;

        Refresh();

        if (before > 0f && Current <= 0f)
            onSanityDepleted.Invoke();
    }

    private void Refresh()
    {
        if (sanityStatBar != null) sanityStatBar.SetValue(Current, maxSanity);
        if (sanityBar != null) sanityBar.fillAmount = Normalized;
        onSanityChanged.Invoke(Normalized);
    }
}