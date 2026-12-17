using UnityEngine;

/// <summary>
/// Đinh gỉ chĩa lên từ một tấm ván lỏng (LevelPlan.nailHazards - căn nhà 8 dạy Floor Shark).
/// Giẫm phải: mất ít máu -> bắt đầu chảy máu (BloodTrail) -> cá mập dưới sàn đánh hơi được.
/// Nhìn thấy được và tránh được: tấm ván sẫm màu, đinh sáng ánh kim. Mỗi máy chỉ xử lý người chơi của chính máy đó.
/// </summary>
public class NailHazard : MonoBehaviour
{
    [SerializeField] private float damage = 8f;
    [SerializeField] private float cooldown = 3f;

    private float readyAt;
    private static Material plankMat, nailMat;

    public static NailHazard Create(Vector3 floorPos, float yaw, Transform parent)
    {
        var go = new GameObject("RustyNails");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(floorPos, Quaternion.Euler(0f, yaw, 0f));

        plankMat ??= MakeMat(new Color(0.22f, 0.15f, 0.1f), 0f);
        nailMat ??= MakeMat(new Color(0.55f, 0.42f, 0.32f), 0.6f);

        Part(go.transform, PrimitiveType.Cube, new Vector3(0f, 0.015f, 0f), new Vector3(0.7f, 0.03f, 0.22f), plankMat);
        for (int i = 0; i < 5; i++)
        {
            float x = -0.26f + i * 0.13f, z = (i % 2 == 0 ? -0.05f : 0.05f);
            Part(go.transform, PrimitiveType.Cylinder, new Vector3(x, 0.06f, z), new Vector3(0.012f, 0.035f, 0.012f), nailMat);
        }

        var box = go.AddComponent<BoxCollider>();
        box.isTrigger = true;
        box.center = new Vector3(0f, 0.25f, 0f);
        box.size = new Vector3(0.75f, 0.5f, 0.35f);
        var rb = go.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        return go.AddComponent<NailHazard>();
    }

    private static void Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        Destroy(p.GetComponent<Collider>());
        p.transform.SetParent(parent, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        p.GetComponent<Renderer>().sharedMaterial = mat;
    }

    private static Material MakeMat(Color c, float metallic)
    {
        Shader s = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(s != null ? s : Shader.Find("Standard"));
        m.SetColor("_BaseColor", c);
        m.color = c;
        m.SetFloat("_Metallic", metallic);
        return m;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (Time.time < readyAt) return;
        PlayerHealth health = other.GetComponentInParent<PlayerHealth>();
        if (health == null || health.IsDead || other.GetComponentInParent<PlayerMotor>() == null) return; // chỉ người chơi của máy này
        readyAt = Time.time + cooldown;
        GameSession.LastDeathCause = "Stepped on rusty nails";
        health.Damage(damage);
        NetSfx.Shared("Hazards/Nail", "Crunch", transform.position, 0.8f, 10f, 0.1f);
        ScreenOverlay.Instance?.Toast("Ouch - rusty nails! You're bleeding. Walk, don't run.", 3f);
        NoiseSystem.Emit(transform.position, 5f, NoiseType.Impact, gameObject);
    }
}
