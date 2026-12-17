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
        // Đánh quái (kiểu R.E.P.O.): búa thường 15 / ProStrike 22 / búa tạ 35, choáng 0,9 / 1 / 2 giây
        bool gotRay = TryAim(out RaycastHit hit);
        // MonsterHits.Find tự loại quái bị tường / đồ đạc chắn (tia ngắm thường tính cả trigger nên không dùng để so)
        if (Aim != null && MonsterHits.Find(Aim.position, Aim.forward, useRange + 0.35f, out Component monster, out Vector3 mp))
        {
            float dmg = canDriveNails ? (nailHitsPerSwing > 1 ? 22f : 15f) : 35f;
            float stun = canDriveNails ? (nailHitsPerSwing > 1 ? 1f : 0.9f) : 2f;
            MonsterHits.Hit(monster, dmg, Aim.position, stun);
            ToolSwingFx.Burst(mp, -Aim.forward, !canDriveNails);
            NetSfx.Player(PlayerSfx.HammerHit, mp, 1f, 16f, 0.12f);
            onHit.Invoke();
            return;
        }

        if (!gotRay)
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
        else NetSfx.Player(PlayerSfx.HammerHit, hit.point, 0.8f, 14f, 0.12f);

        Rigidbody rb = hit.rigidbody;
        if (rb != null && !rb.isKinematic)
            rb.AddForceAtPosition(Aim.forward * pushForce, hit.point, ForceMode.Impulse);

        onHit.Invoke();
    }
}
