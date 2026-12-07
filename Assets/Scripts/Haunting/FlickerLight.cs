using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Đèn có thể chập chờn khi bị ma / quái phá. Poltergeist, Shade, MonsterPresence tìm đèn qua danh sách All.
///
/// Chập chờn quá nhiều thì VỠ BÓNG: mỗi lần chập chờn cộng "độ mỏi" (stress) bằng thời gian chập chờn,
/// stress giảm dần theo thời gian. Vượt breakStress thì cuối lần chập chờn đó bóng đèn có thể nổ:
/// loé sáng, tiếng nổ + kính vỡ, mảnh kính rơi xuống sàn, đèn tắt vĩnh viễn (PowerSystem.BreakBulb).
/// Lúc chập chờn có tiếng điện rè. Đèn ở phòng an toàn không vỡ.
/// </summary>
[RequireComponent(typeof(Light))]
public class FlickerLight : MonoBehaviour
{
    public static readonly List<FlickerLight> All = new List<FlickerLight>();

    [Tooltip("Tổng thời gian chập chờn (giây) trước khi có thể vỡ bóng")]
    [SerializeField] private float breakStress = 7f;
    [Tooltip("Stress giảm bao nhiêu mỗi giây khi đèn yên")]
    [SerializeField] private float stressRecovery = 0.08f;
    [Tooltip("Xác suất vỡ mỗi lần chập chờn khi đã vượt ngưỡng")]
    [SerializeField, Range(0f, 1f)] private float breakChance = 0.45f;
    [SerializeField] private bool buzzSound = true;

    private Light lightComp;
    public Light LightComponent => lightComp;
    private bool originalState;
    private Coroutine routine;
    private float stress;
    private AudioSource buzz;

    public float Stress01 => Mathf.Clamp01(stress / breakStress);

    private void Awake() => lightComp = GetComponent<Light>();
    private void OnEnable() => All.Add(this);

    private void OnDisable()
    {
        All.Remove(this);
        if (routine != null)
        {
            StopCoroutine(routine);
            routine = null;
            lightComp.enabled = RestoredState();
        }
        if (buzz != null) buzz.Stop();
    }

    private void Update()
    {
        if (routine == null && stress > 0f) stress = Mathf.Max(0f, stress - stressRecovery * Time.deltaTime);
    }

    public void Flicker(float duration = 1.5f)
    {
        if (routine != null) return; // đang chập chờn rồi
        if (!lightComp.enabled) return; // đèn đang tắt (công tắc, mất điện) thì không chập chờn

        originalState = lightComp.enabled;
        routine = StartCoroutine(FlickerRoutine(duration));
        NetWorld.OnFlicker(this, duration); // host: cả phòng thấy đèn chập chờn
    }

    private IEnumerator FlickerRoutine(float duration)
    {
        float elapsed = 0f;
        float nextToggle = 0f;
        bool safe = SafeRoom.Contains(transform.position);
        // Càng mỏi càng chập chờn dữ (tắt lâu hơn)
        float offChance = Mathf.Lerp(0.4f, 0.65f, Stress01);

        if (buzzSound && Application.isPlaying)
        {
            if (buzz == null)
            {
                buzz = gameObject.AddComponent<AudioSource>();
                buzz.loop = true;
                buzz.spatialBlend = 1f;
                buzz.rolloffMode = AudioRolloffMode.Linear;
                buzz.maxDistance = 12f;
                buzz.volume = 0.35f;
            }
            buzz.clip = AudioLibrary.Pick("Lights/Buzz", ProceduralAudio.Buzz);
            buzz.Play();
            // Mỗi bóng bắt đầu ở 1 đoạn khác nhau của vòng lặp -> nhiều đèn cùng chập không nghe trùng nhau
            if (buzz.clip != null && buzz.clip.length > 0.5f) buzz.time = Random.Range(0f, buzz.clip.length * 0.9f);
        }

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            nextToggle -= Time.deltaTime;

            if (nextToggle <= 0f)
            {
                bool on = Random.value > offChance;
                lightComp.enabled = on;
                nextToggle = Random.Range(0.03f, 0.12f);
                // Tiếng rè khớp nhịp đèn: sáng -> rè to (càng sắp vỡ càng gắt), tắt -> chỉ còn lách tách nhỏ
                if (buzz != null)
                {
                    buzz.volume = on ? Mathf.Lerp(0.3f, 0.6f, Stress01) : 0.05f;
                    buzz.pitch = on ? Random.Range(0.96f, 1.06f) + Stress01 * 0.12f : 0.8f;
                }
            }
            yield return null;
        }

        if (buzz != null) buzz.Stop();
        if (!safe) stress += duration;

        // Online: chỉ host làm vỡ bóng (rồi báo cả phòng) - client chỉ chập chờn cho có
        if (!safe && !NetWorld.IsClient && stress >= breakStress && Random.value < breakChance && PowerSystem.Instance != null)
        {
            // Loé sáng rồi nổ
            float baseIntensity = lightComp.intensity;
            lightComp.enabled = true;
            lightComp.intensity = baseIntensity * 3f;
            yield return new WaitForSeconds(0.06f);
            lightComp.intensity = baseIntensity;
            routine = null;
            Shatter();
            yield break;
        }

        lightComp.enabled = RestoredState();
        routine = null;
    }

    /// <summary>Vỡ bóng ngay (gọi từ ngoài được).</summary>
    public void Shatter()
    {
        if (PowerSystem.Instance == null || !PowerSystem.Instance.BreakBulb(lightComp)) return;
        stress = 0f;
        NetWorld.OnBulbBroken(this);
        ShatterEffects();
    }

    /// <summary>Tiếng nổ + mảnh kính rơi (online: client chạy khi host báo bóng vỡ).</summary>
    public void ShatterEffects()
    {
        stress = 0f;
        AudioLibrary.PlayAt("Lights/Pop", transform.position, 0.9f, 18f, ProceduralAudio.Pop);
        NoiseSystem.Emit(transform.position, 6f, NoiseType.Break, gameObject);
        SpawnShards();
    }

    private void SpawnShards()
    {
        // Mảnh kính nhỏ rơi xuống sàn ngay dưới đèn (chỉ hình ảnh)
        if (!Physics.Raycast(transform.position, Vector3.down, out RaycastHit hit, 5f, 1, QueryTriggerInteraction.Ignore)) return;
        Material glass = Resources.Load<Material>("Materials/BulbShard");
        var root = new GameObject("BulbShards").transform;
        root.position = hit.point;
        root.SetParent(transform.parent, true);
        // Vùng giẫm phải kính: cứa chân -> chảy máu
        root.gameObject.layer = 2; // Ignore Raycast
        var trigger = root.gameObject.AddComponent<BoxCollider>();
        trigger.isTrigger = true;
        trigger.center = new Vector3(0f, 0.15f, 0f);
        trigger.size = new Vector3(0.9f, 0.3f, 0.9f);
        root.gameObject.AddComponent<GlassShardHazard>();
        for (int i = 0; i < 9; i++)
        {
            GameObject s = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(s.GetComponent<Collider>());
            s.name = "Shard";
            s.transform.SetParent(root, false);
            float size = Random.Range(0.015f, 0.05f);
            s.transform.position = hit.point + new Vector3(Random.Range(-0.4f, 0.4f), 0.004f, Random.Range(-0.4f, 0.4f));
            s.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            s.transform.localScale = new Vector3(size, 0.004f, size * Random.Range(0.5f, 1.5f));
            Renderer r = s.GetComponent<Renderer>();
            if (glass != null) r.sharedMaterial = glass;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    /// <summary>Trạng thái sau khi chập chờn: nghe theo PowerSystem (công tắc / mất điện có thể đã đổi giữa chừng).</summary>
    private bool RestoredState() =>
        PowerSystem.Instance != null ? PowerSystem.Instance.ShouldBeOn(lightComp, originalState) : originalState;
}
