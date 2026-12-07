using UnityEngine;

/// <summary>
/// Âm thanh cơ thể người chơi: bước chân theo nhịp HeadBob (đi / chạy / ngồi đi chậm), tiếp đất, thở dốc khi hết sức,
/// kêu đau khi bị thương. PlayerHealth tự gắn component này. File SFX: Resources/Audio/Player/... (xem PlayerSfx).
/// </summary>
public class PlayerAudio : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float walkVolume = 0.45f;
    [SerializeField, Range(0f, 1f)] private float runVolume = 0.75f;
    [SerializeField, Range(0f, 1f)] private float crouchVolume = 0.2f;
    [Tooltip("Rơi nhanh hơn mức này (m/s) mới có tiếng tiếp đất")]
    [SerializeField] private float minLandSpeed = 2.5f;

    private PlayerMotor motor;
    private CharacterController cc;
    private HeadBob bob;
    private PlayerStamina stamina;
    private PlayerHealth health;
    private float lastHurt;

    private void Awake()
    {
        motor = GetComponent<PlayerMotor>();
        cc = GetComponent<CharacterController>();
        bob = GetComponentInChildren<HeadBob>(true);
        stamina = GetComponent<PlayerStamina>();
        health = GetComponent<PlayerHealth>();
    }

    private void OnEnable()
    {
        if (bob != null)
        {
            bob.onFootstep.AddListener(OnFootstep);
            bob.Landed += OnLanded;
        }
        if (stamina != null) stamina.onExhausted.AddListener(OnExhausted);
        if (health != null) health.onDamaged.AddListener(OnDamaged);
    }

    private void OnDisable()
    {
        if (bob != null)
        {
            bob.onFootstep.RemoveListener(OnFootstep);
            bob.Landed -= OnLanded;
        }
        if (stamina != null) stamina.onExhausted.RemoveListener(OnExhausted);
        if (health != null) health.onDamaged.RemoveListener(OnDamaged);
    }

    private Vector3 Feet => cc != null && cc.enabled ? new Vector3(transform.position.x, cc.bounds.min.y, transform.position.z) : transform.position;

    private void OnFootstep()
    {
        if (PlayerHiding.PlayerIsHidden) return;
        if (motor != null && motor.IsCrouching) PlayerSfx.Play(PlayerSfx.Crouch, Feet, crouchVolume, 6f, 0.1f);
        else if (motor != null && motor.IsSprinting) PlayerSfx.Play(PlayerSfx.Run, Feet, runVolume, 16f, 0.1f);
        else PlayerSfx.Play(PlayerSfx.Walk, Feet, walkVolume, 10f, 0.1f);
    }

    private void OnLanded(float fallSpeed)
    {
        if (fallSpeed < minLandSpeed) return;
        PlayerSfx.Play(PlayerSfx.Land, Feet, Mathf.Clamp01(0.35f + fallSpeed * 0.06f), 14f);
    }

    private void OnExhausted() => PlayerSfx.Play(PlayerSfx.Breath, transform.position + Vector3.up * 0.3f, 0.7f, 8f, 0.04f);

    private void OnDamaged()
    {
        if (Time.time - lastHurt < 0.5f) return; // nhiều đòn liền nhau chỉ kêu 1 lần
        lastHurt = Time.time;
        PlayerSfx.Play(PlayerSfx.Hurt, transform.position + Vector3.up * 0.3f, 0.8f, 12f);
    }
}
