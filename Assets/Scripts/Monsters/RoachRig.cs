using UnityEngine;

/// <summary>
/// Hình động bằng code cho model gián (các bộ phận rời trong FBX): chân bò kiểu 3 chân luân phiên, râu ngoe nguẩy,
/// cánh cứng mở + cánh màng đập khi bay. Tự tính tốc độ từ chuyển động của chính nó nên chạy được cả ở client
/// (NetMonsterProxy gắn lại component này lên bóng quái và đặt Pose).
/// Tự phát tiếng lạch xạch khi bò và tiếng vo ve khi bay (thư mục Monsters/GiantRoach/Skitter, Wings).
/// </summary>
public class RoachRig : MonoBehaviour
{
    /// <summary>0 = sàn, 1 = bay, 2 = rơi / leo, 3 = trần (GiantRoach.NetPose).</summary>
    public int Pose;
    public GiantRoach Owner;

    private static readonly string[] LegNames = { "LegL0", "LegL1", "LegL2", "LegR0", "LegR1", "LegR2" };
    private readonly Transform[] legs = new Transform[6];
    private readonly Quaternion[] legRest = new Quaternion[6];
    private Transform antL, antR, elyL, elyR, memL, memR;
    private Quaternion antLRest, antRRest, elyLRest, elyRRest, memLRest, memRRest;
    private Renderer memLR, memRR;

    private Vector3 lastPos;
    private float speed, phase, open;
    private AudioSource skitter, wings;

    private void Awake()
    {
        for (int i = 0; i < 6; i++)
        {
            legs[i] = Find(LegNames[i]);
            if (legs[i] != null) legRest[i] = legs[i].localRotation;
        }
        antL = Find("AntennaL"); antR = Find("AntennaR");
        elyL = Find("ElytraL"); elyR = Find("ElytraR");
        memL = Find("MembraneL"); memR = Find("MembraneR");
        if (antL) antLRest = antL.localRotation;
        if (antR) antRRest = antR.localRotation;
        if (elyL) elyLRest = elyL.localRotation;
        if (elyR) elyRRest = elyR.localRotation;
        if (memL) { memLRest = memL.localRotation; memLR = memL.GetComponent<Renderer>(); }
        if (memR) { memRRest = memR.localRotation; memRR = memR.GetComponent<Renderer>(); }

        skitter = MakeLoop("Monsters/GiantRoach/Skitter", ProceduralAudio.Skitter);
        wings = MakeLoop("Monsters/GiantRoach/Wings", ProceduralAudio.WingBuzz);
        lastPos = transform.position;
    }

    private Transform Find(string n)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
            if (t.name == n) return t;
        return null;
    }

    private AudioSource MakeLoop(string folder, System.Func<AudioClip> fallback)
    {
        AudioClip clip = AudioLibrary.Pick(folder, fallback);
        if (clip == null) return null;
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.playOnAwake = false;
        s.volume = 0f;
        s.spatialBlend = 1f;
        s.rolloffMode = AudioRolloffMode.Linear;
        s.minDistance = 1f;
        s.maxDistance = 16f;
        s.dopplerLevel = 0f;
        s.time = Random.Range(0f, clip.length * 0.9f);
        s.Play();
        return s;
    }

    private void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        if (Owner != null) Pose = Owner.NetPose;

        Vector3 p = transform.position;
        float raw = (p - lastPos).magnitude / dt;
        lastPos = p;
        speed = Mathf.Lerp(speed, Mathf.Min(raw, 12f), dt * 8f);

        bool fly = Pose == 1;
        bool falling = Pose == 2;
        open = Mathf.MoveTowards(open, fly ? 1f : 0f, dt * 6f);
        float t = Time.time;

        // Chân: 3 chân luân phiên (L0, L2, R1) / (R0, R2, L1)
        float moving = fly ? 0f : Mathf.Clamp01(speed / 1.2f);
        phase += dt * (3f + speed * 7f) * (moving > 0.05f ? 1f : 0f);
        for (int i = 0; i < 6; i++)
        {
            if (legs[i] == null) continue;
            bool left = i < 3;
            bool groupA = i == 0 || i == 2 || i == 4;
            float ph = phase + (groupA ? 0f : Mathf.PI);
            float swing = Mathf.Sin(ph) * 22f * moving;
            float lift = Mathf.Max(0f, Mathf.Cos(ph)) * 14f * moving;
            float side = left ? 1f : -1f;
            // Bay / rơi: co chân lại sát bụng, khua loạn
            float tuck = fly ? 35f : falling ? 15f + Mathf.Sin(t * 30f + i) * 12f : 0f;
            float twitch = moving < 0.05f && !fly ? Mathf.Sin(t * 1.7f + i * 1.3f) * 2f : 0f;
            legs[i].localRotation = legRest[i] * Quaternion.Euler(0f, swing + twitch, (lift + tuck) * side);
        }

        // Râu: ngoe nguẩy, nhanh hơn khi chạy
        float sway = Mathf.Sin(t * (2.2f + speed)) * 9f;
        float sway2 = Mathf.Sin(t * (2.7f + speed) + 1.3f) * 9f;
        if (antL) antL.localRotation = antLRest * Quaternion.Euler(sway, sway2 * 0.6f, 0f);
        if (antR) antR.localRotation = antRRest * Quaternion.Euler(sway2, -sway * 0.6f, 0f);

        // Cánh cứng tách ra + nhấc lên, cánh màng xoè rộng và đập
        if (elyL) elyL.localRotation = elyLRest * Quaternion.Euler(-30f * open, 22f * open, 30f * open);
        if (elyR) elyR.localRotation = elyRRest * Quaternion.Euler(-30f * open, -22f * open, -30f * open);
        float flap = Mathf.Sin(t * 55f) * 35f * open;
        if (memL) memL.localRotation = memLRest * Quaternion.Euler(0f, 75f * open, 10f * open + flap);
        if (memR) memR.localRotation = memRRest * Quaternion.Euler(0f, -75f * open, -10f * open - flap);
        if (memLR) memLR.enabled = open > 0.05f;
        if (memRR) memRR.enabled = open > 0.05f;

        // Âm thanh
        if (skitter != null) skitter.volume = Mathf.MoveTowards(skitter.volume, fly ? 0f : moving * (Pose == 3 ? 0.55f : 0.75f), dt * 3f);
        if (wings != null)
        {
            wings.volume = Mathf.MoveTowards(wings.volume, open * 0.85f, dt * 4f);
            wings.pitch = 0.9f + open * 0.2f;
        }
    }
}
