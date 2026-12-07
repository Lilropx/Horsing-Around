using UnityEngine;

/// <summary>
/// Nước thánh: ném vỡ (chạm gì đó đủ mạnh, hoặc 4 giây sau khi ném) -> quái trong bán kính 4 m hoảng sợ bỏ chạy 7 giây.
/// Không cần nhìn thấy (nước bắn tung toé), nhưng phải ném gần.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class HolyWater : MonoBehaviour, IArmable
{
    public float radius = 4f, flee = 7f;
    private float armedAt = -1f;
    private bool broken;

    public void Arm(ulong thrower) => armedAt = Time.time;

    private void Update()
    {
        if (armedAt > 0f && !broken && Time.time - armedAt > 4f && !NetWorld.IsClient) Shatter(transform.position);
    }

    private void OnCollisionEnter(Collision c)
    {
        if (armedAt < 0f || broken || NetWorld.IsClient || Time.time - armedAt < 0.08f) return;
        if (c.relativeVelocity.magnitude < 1.5f) return;
        Shatter(c.contactCount > 0 ? c.GetContact(0).point : transform.position);
    }

    private void Shatter(Vector3 p)
    {
        broken = true;
        MonsterBase.RepelArea(p, radius, flee, MonsterBase.RepelKind.Flee, false);
        NoiseSystem.Emit(p, 8f, NoiseType.Impact, gameObject);
        DefenseNet.Fx(ShopFx.Kind.Splash, p);
        DefenseNet.DestroyLoose(gameObject);
    }
}
