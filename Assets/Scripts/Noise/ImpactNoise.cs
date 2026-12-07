using UnityEngine;

/// <summary>
/// Đồ vật có Rigidbody va chạm mạnh (rơi, bị ném, bị ma hất) thì gây tiếng ồn.
/// RenovationDirector tự gắn vào dụng cụ / vật liệu được sinh ra.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class ImpactNoise : MonoBehaviour
{
    [SerializeField] private float minVelocity = 2.5f;
    [SerializeField] private float radiusPerVelocity = 1.6f;
    [SerializeField] private float maxRadius = 14f;
    [SerializeField] private float cooldown = 0.3f;

    private Rigidbody rb;
    private float nextTime;

    private void Awake() => rb = GetComponent<Rigidbody>();

    private void OnCollisionEnter(Collision collision)
    {
        if (rb.isKinematic || Time.time < nextTime) return;

        float v = collision.relativeVelocity.magnitude;
        if (v < minVelocity) return;

        nextTime = Time.time + cooldown;
        float massFactor = Mathf.Clamp(Mathf.Sqrt(rb.mass), 0.5f, 2f);
        float radius = Mathf.Min(maxRadius, v * radiusPerVelocity * massFactor);

        Vector3 p = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
        NoiseSystem.Emit(p, radius, NoiseType.Impact, gameObject);
    }
}
