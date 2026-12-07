using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Máu của người chơi. Gắn lên Player.
/// Gây sát thương từ script khác:  GetComponent&lt;PlayerHealth&gt;().Damage(10f);
/// (hoặc qua IDamageable.TakeDamage vì script này cũng implement IDamageable)
/// </summary>
public class PlayerHealth : MonoBehaviour, IDamageable
{
    [Header("Health")]
    [SerializeField, Min(1f)] private float maxHealth = 100f;

    [Header("Hồi máu tự động (0 = tắt)")]
    [SerializeField] private float regenPerSecond = 0f;
    [SerializeField] private float regenDelay = 5f; // giây sau lần bị đau cuối

    [Header("UI")]
    [SerializeField] private StatBar healthBar;

    [Header("Khi chết")]
    [Tooltip("Các component bị tắt khi chết, ví dụ kéo InputManager vào đây")]
    [SerializeField] private Behaviour[] disableOnDeath;

    [Header("Events")]
    public UnityEvent<float> onHealthChanged; // 0..1, nối với vignette đỏ, âm thanh tim đập...
    public UnityEvent onDamaged;
    public UnityEvent onHealed;
    public UnityEvent onDied;

    public float Current { get; private set; }
    public float Max => maxHealth;
    public float Normalized => Current / maxHealth;
    public bool IsDead { get; private set; }

    private float lastDamageTime = float.NegativeInfinity;

    private void Awake()
    {
        Current = maxHealth;
        if (GetComponent<BloodTrail>() == null) gameObject.AddComponent<BloodTrail>(); // bị thương thì chảy máu (cá mập dưới sàn lần theo)
        if (GetComponent<PlayerAudio>() == null) gameObject.AddComponent<PlayerAudio>(); // bước chân, tiếp đất, thở dốc, đau
        if (GetComponent<PlayerStun>() == null) gameObject.AddComponent<PlayerStun>(); // trúng đồ ném -> choáng
    }
    private void Start()
    {
        Refresh();
        LocalPlayerTarget.For(transform); // luôn là một mục tiêu (đồ ném trúng được cả ở xe tải / tutorial, nơi không có quái)
    }

    private void Update()
    {
        if (regenPerSecond <= 0f || IsDead || Current >= maxHealth) return;
        if (Time.time - lastDamageTime < regenDelay) return;

        SetHealth(Current + regenPerSecond * Time.deltaTime);
    }

    public void TakeDamage(float amount, Vector3 point, Vector3 direction) => Damage(amount);

    public void Damage(float amount)
    {
        if (IsDead || amount <= 0f) return;

        lastDamageTime = Time.time;
        SetHealth(Current - amount);
        if (Current > 0f) PlayerAnimEvents.Fire(AvatarAction.Hit);
        onDamaged.Invoke();

        if (Current <= 0f) Die();
    }

    public void Heal(float amount)
    {
        if (IsDead || amount <= 0f) return;

        SetHealth(Current + amount);
        onHealed.Invoke();
    }

    /// <summary>Hồi sinh với máu đầy.</summary>
    public void Revive()
    {
        IsDead = false;
        SetDeathBehaviours(true);
        SetHealth(maxHealth);
    }

    private void Die()
    {
        if (IsDead) return;

        IsDead = true;
        SetDeathBehaviours(false);
        onDied.Invoke();
    }

    private void SetDeathBehaviours(bool enabledState)
    {
        for (int i = 0; i < disableOnDeath.Length; i++)
        {
            if (disableOnDeath[i] != null) disableOnDeath[i].enabled = enabledState;
        }
    }

    private void SetHealth(float value)
    {
        float clamped = Mathf.Clamp(value, 0f, maxHealth);
        if (Mathf.Approximately(clamped, Current)) return;

        Current = clamped;
        Refresh();
    }

    private void Refresh()
    {
        if (healthBar != null) healthBar.SetValue(Current, maxHealth);
        onHealthChanged.Invoke(Normalized);
    }
}