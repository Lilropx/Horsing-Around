using UnityEngine;

/// <summary>
/// Mảnh kính bóng đèn vỡ trên sàn: giẫm lên bị cứa chân (sát thương nhỏ) -> chảy máu (BloodTrail)
/// -> cá mập dưới sàn đánh hơi được. Đi khom (crouch) thì bước cẩn thận, không bị thương.
/// FlickerLight tự gắn component này (kèm trigger) khi bóng đèn vỡ.
/// </summary>
[RequireComponent(typeof(Collider))]
public class GlassShardHazard : MonoBehaviour
{
    [SerializeField] private float damage = 6f;
    [SerializeField] private float cooldown = 1.5f;

    private float next;

    private void OnTriggerStay(Collider other)
    {
        if (Time.time < next) return;
        PlayerHealth h = other.GetComponentInParent<PlayerHealth>();
        if (h == null || h.IsDead) return;
        if (h.TryGetComponent(out PlayerMotor motor) && motor.IsCrouching) return; // bước cẩn thận
        next = Time.time + cooldown;
        AudioLibrary.PlayAt("Lights/Pop", transform.position, 0.4f, 8f, ProceduralAudio.Pop, 0.2f);
        h.Damage(damage);
    }
}
