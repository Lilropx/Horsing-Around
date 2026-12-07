using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Búa / búa tạ. Click chuột trái để vung:
/// - Trúng NailPoint (nếu canDriveNails) -> đóng đinh sâu thêm một nấc
/// - Trúng IDamageable (BreakableWall...) -> gây sát thương
/// - Trúng vật có Rigidbody -> đẩy văng
/// Búa thường: canDriveNails = true, damage thấp. Búa tạ: canDriveNails = false, damage cao.
/// </summary>
public class HammerTool : UsableItem
{
    [Header("Hammer")]
    [SerializeField] private float damage = 10f;
    [SerializeField] private bool canDriveNails = true;
    [SerializeField] private float pushForce = 2f; // Impulse lên vật bị đập
    [Tooltip("Số nấc đinh mỗi cú đập (búa xịn ProStrike = 2)")]
    [SerializeField] private int nailHitsPerSwing = 1;

    [Header("Events")]
    public UnityEvent onHit;   // âm thanh "cốp", bụi...
    public UnityEvent onMiss;  // âm thanh vung gió

    private ToolSwingFx fx;

    public override void Equip(Transform aim)
    {
        base.Equip(aim);
        fx = ToolSwingFx.Ensure(gameObject, SwingPivot);
    }

    /// <summary>Bắt đầu vung: báo cho người khác ngay (kèm lúc nào chạm) để model của mình vung khớp tiếng "cốp", vụt gió + vệt vung.</summary>
    protected override void OnSwingStart()
    {
        PlayerAnimEvents.Fire(AvatarAction.Hammer, ImpactDelay, SwingDuration);
        if (Aim != null) PlayerSfx.Play(PlayerSfx.HammerSwing, Aim.position + Aim.forward * 0.5f, 0.45f, 8f, 0.12f);
        if (fx == null) fx = ToolSwingFx.Ensure(gameObject, SwingPivot);
        fx.Swing(ImpactDelay + 0.08f);
    }

    protected override void OnUse()
    {
        if (!TryAim(out RaycastHit hit))
        {
            onMiss.Invoke();
            return;
        }

        ToolSwingFx.Burst(hit.point, hit.normal, !canDriveNails); // tia lửa + bụi chỗ đập
        Collider col = hit.collider;

        if (canDriveNails)
        {
            NailPoint nail = col.GetComponentInParent<NailPoint>();
            if (nail != null && !nail.IsDriven)
            {
                for (int i = 0; i < Mathf.Max(1, nailHitsPerSwing); i++) NetWorld.HitNail(nail); // online: host đóng rồi phát cho cả phòng
                onHit.Invoke();
                return;
            }
        }

        IDamageable target = col.GetComponentInParent<IDamageable>();
        if (target != null) NetWorld.Damage(target, damage, hit.point, Aim.forward); // ván / tường tự phát tiếng riêng
        else PlayerSfx.Play(PlayerSfx.HammerHit, hit.point, 0.8f, 14f, 0.12f);

        Rigidbody rb = hit.rigidbody;
        if (rb != null && !rb.isKinematic)
            rb.AddForceAtPosition(Aim.forward * pushForce, hit.point, ForceMode.Impulse);

        onHit.Invoke();
    }
}
