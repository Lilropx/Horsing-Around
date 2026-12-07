using UnityEngine;

/// <summary>
/// Bị choáng (trúng đồ ném): sao xoay xoay trước mắt, camera lắc nhẹ kiểu con lắc (tắt dần), đi chậm, không chạy được.
/// Người khác thấy sao trên đầu capsule (NetPlayerAvatar đọc IsStunned). PlayerHealth tự gắn component này.
/// </summary>
public class PlayerStun : MonoBehaviour
{
    [SerializeField] private float swayDegrees = 7f;       // biên độ lắc nghiêng
    [SerializeField] private float swayFrequency = 0.9f;   // nhịp con lắc (lần / giây)
    [SerializeField, Range(0.1f, 1f)] private float slowMultiplier = 0.45f;

    public bool IsStunned => Time.time < stunUntil;
    public float Remaining => Mathf.Max(0f, stunUntil - Time.time);

    private float stunUntil, stunStart, stunLength;
    private HeadBob bob;
    private PlayerMotor motor;
    private StunStars stars;

    private void Awake()
    {
        bob = GetComponentInChildren<HeadBob>(true);
        motor = GetComponent<PlayerMotor>();
    }

    /// <summary>Choáng 'duration' giây (trúng liên tiếp thì cộng dồn nhẹ, tối đa 5 s).</summary>
    public void Stun(float duration)
    {
        float remaining = Remaining;
        stunLength = Mathf.Min(5f, Mathf.Max(duration, remaining + duration * 0.4f));
        stunStart = Time.time;
        stunUntil = Time.time + stunLength;
        PlayerSfx.Play(PlayerSfx.Stunned, transform.position + Vector3.up * 0.4f, 0.8f, 10f, 0.05f);
        EnsureStars();
    }

    private void EnsureStars()
    {
        if (stars != null) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        // Lượn ở mép trên tầm nhìn (góc nhìn thứ nhất không thấy đỉnh đầu mình)
        var go = new GameObject("StunStars_View");
        go.transform.SetParent(cam.transform, false);
        go.transform.localPosition = new Vector3(0f, 0.2f, 0.55f);
        stars = go.AddComponent<StunStars>();
        stars.radius = 0.16f;
        stars.starSize = 0.025f;
        stars.bob = 0.012f;
    }

    private void Update()
    {
        bool on = IsStunned;
        if (stars != null) stars.Showing = on;

        if (motor != null) motor.SpeedMultiplier = on ? slowMultiplier : 1f;
        if (bob == null) return;
        if (!on)
        {
            bob.ExtraRoll = Mathf.MoveTowards(bob.ExtraRoll, 0f, Time.deltaTime * 20f);
            bob.ExtraPitch = Mathf.MoveTowards(bob.ExtraPitch, 0f, Time.deltaTime * 20f);
            return;
        }
        // Con lắc tắt dần: mạnh nhất lúc vừa trúng
        float t = Time.time - stunStart;
        float decay = 1f - Mathf.Clamp01(t / Mathf.Max(0.1f, stunLength));
        float w = Mathf.PI * 2f * swayFrequency;
        bob.ExtraRoll = Mathf.Sin(t * w) * swayDegrees * (0.35f + 0.65f * decay);
        bob.ExtraPitch = Mathf.Sin(t * w * 2f) * swayDegrees * 0.25f * decay;
    }

    private void OnDisable()
    {
        if (motor != null) motor.SpeedMultiplier = 1f;
        if (bob != null) { bob.ExtraRoll = 0f; bob.ExtraPitch = 0f; }
    }
}
