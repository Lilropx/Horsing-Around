using UnityEngine;

/// <summary>
/// Đồ ném được: bay đủ nhanh mà trúng người chơi (kể cả bạn co-op) thì người đó bị choáng (PlayerStun).
/// Kiểm tra va chạm ở máy giữ vật lý của món đồ: chơi đơn = máy này; online = HOST (host mô phỏng đồ bay),
/// rồi PlayerTarget.Stun gửi tới đúng người. Người vừa ném không tự trúng mình trong 0.4 s đầu.
/// Ma (Poltergeist) quăng đồ trúng người cũng choáng.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class StunThrowable : MonoBehaviour
{
    [SerializeField] private float minSpeed = 4.5f;
    [SerializeField] private float stunDuration = 2.5f;
    [Tooltip("Bán kính va chạm của món đồ (m)")]
    [SerializeField] private float hitRadius = 0.15f;
    [SerializeField] private float bodyRadius = 0.33f;
    [SerializeField] private float bodyHeight = 1f;

    private Rigidbody rb;
    private ulong throwerId = ulong.MaxValue;
    private float thrownAt = -99f;
    private float cooldownUntil;

    private void Awake() => rb = GetComponent<Rigidbody>();

    /// <summary>Ai vừa ném (để không tự choáng chính mình).</summary>
    public void MarkThrown(ulong clientId)
    {
        throwerId = clientId;
        thrownAt = Time.time;
    }

    private void FixedUpdate()
    {
        if (rb == null || rb.isKinematic || Time.time < cooldownUntil) return;
        if (NetWorld.IsClient) return; // online: host kiểm tra
        Vector3 v = rb.linearVelocity;
        if (v.sqrMagnitude < minSpeed * minSpeed) return;

        // Quét cả quãng bay của bước vật lý sắp tới: bay nhanh có thể nảy khỏi capsule trước khi kịp kiểm tra
        Vector3 p0 = rb.worldCenterOfMass;
        Vector3 step = v * Time.fixedDeltaTime;
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (!CanHit(t)) continue;
            for (int i = 0; i <= 2; i++)
            {
                Vector3 p = p0 + step * (i * 0.5f);
                if (!Touches(t, p, out Vector3 closest)) continue;
                Hit(t, p, closest);
                return;
            }
        }
    }

    /// <summary>Va chạm thật với thân người chơi (capsule avatar / CharacterController) khi bay đủ nhanh.</summary>
    private void OnCollisionEnter(Collision c)
    {
        if (rb == null || Time.time < cooldownUntil || NetWorld.IsClient) return;
        if (c.relativeVelocity.sqrMagnitude < minSpeed * minSpeed) return;
        PlayerTarget t = c.collider.GetComponentInParent<PlayerTarget>();
        if (t == null || !CanHit(t)) return;
        Vector3 p = rb.worldCenterOfMass;
        Vector3 feet = FeetOf(t);
        Hit(t, p, new Vector3(feet.x, p.y, feet.z));
    }

    private bool CanHit(PlayerTarget t) =>
        t != null && t.IsAlive && !t.IsHidden && !(t.ClientId == throwerId && Time.time - thrownAt < 0.4f);

    private bool Touches(PlayerTarget t, Vector3 p, out Vector3 closest)
    {
        // Thân người = đoạn thẳng đứng từ chân lên đầu, dày bodyRadius
        Vector3 feet = FeetOf(t);
        float y = Mathf.Clamp(p.y, feet.y + bodyRadius, feet.y + bodyHeight - bodyRadius * 0.5f);
        closest = new Vector3(feet.x, y, feet.z);
        return (p - closest).sqrMagnitude <= (bodyRadius + hitRadius) * (bodyRadius + hitRadius);
    }

    private void Hit(PlayerTarget t, Vector3 p, Vector3 closest)
    {
        t.Stun(stunDuration);
        PlayerSfx.Play(PlayerSfx.Bonk, p, 1f, 14f, 0.1f);
        NoiseSystem.Emit(p, 5f, NoiseType.Impact, gameObject);
        // Nảy ngược ra, mất đà
        Vector3 away = p - closest;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f) away = -rb.linearVelocity;
        away.y = 0f;
        rb.linearVelocity = away.normalized * 1.5f + Vector3.up * 1.2f;
        cooldownUntil = Time.time + 0.5f;
    }

    private static Vector3 FeetOf(PlayerTarget t)
    {
        // Người chơi thật: transform ở giữa thân (CharacterController); capsule mạng: transform ở chân
        if (t.TryGetComponent(out CharacterController cc) && cc.enabled) return new Vector3(t.Position.x, cc.bounds.min.y, t.Position.z);
        return t.Position;
    }
}
