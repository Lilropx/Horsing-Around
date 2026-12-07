using System.Collections;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Ảo giác do Shade gây ra khi SANITY thấp (chạy cả khi Shade đang ngủ / vô hình — nó ám vào đầu người chơi):
///  - Bóng ma giả: một hình Shade đứng im trong chỗ tối ở rìa tầm nhìn, nhìn chằm chằm. Nhìn thẳng vào / chiếu đèn pin /
///    lại gần thì tan mất (trừ thêm chút sanity). Không gây hại.
///  - Bước chân sau lưng: tiến lại gần dần, quay người lại thì im bặt.
///  - Thì thầm sát tai, đèn gần đó chập chờn một nhịp.
/// Sanity càng thấp càng dày. Không xảy ra trong phòng an toàn hoặc khi Shade thật đang săn.
/// ShadeMonster tự gắn component này.
/// SFX: Resources/Audio/Hallucinations (tiếng rít khi bóng ma tan), dùng chung Ambience/Whispers, Ambience/Footsteps.
/// </summary>
public class ShadeHallucinations : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float startBelowSanity = 0.65f;
    [Tooltip("Khoảng cách giữa 2 ảo giác (giây): x = sanity cạn, y = vừa chạm ngưỡng")]
    [SerializeField] private Vector2 interval = new Vector2(8f, 35f);

    [Header("Bóng ma giả")]
    [SerializeField] private Vector2 phantomDistance = new Vector2(7f, 14f);
    [SerializeField] private Vector2 phantomAngle = new Vector2(25f, 55f);
    [SerializeField] private Vector2 phantomLifetime = new Vector2(4f, 8f);
    [SerializeField] private float vanishLookAngle = 9f;
    [SerializeField] private float vanishDistance = 4.5f;
    [SerializeField] private float sanityOnSeen = 3f;
    [SerializeField] private LayerMask occluders = 1;

    private ShadeMonster shade;
    private Transform player;
    private Camera cam;
    private SanitySystem sanity;
    private Flashlight flashlight;
    private float timer = 15f;

    private Transform phantom;
    private float phantomLife;
    private float lookTimer;
    private bool vanishing;
    private bool footstepsRunning;

    private void Awake() => shade = GetComponent<ShadeMonster>();

    private void OnDestroy()
    {
        if (phantom != null) Destroy(phantom.gameObject);
    }

    private void Update()
    {
        if (player == null)
        {
            PlayerMotor m = FindFirstObjectByType<PlayerMotor>();
            if (m == null) return;
            player = m.transform;
            sanity = m.GetComponent<SanitySystem>();
            flashlight = m.GetComponent<Flashlight>();
            PlayerLook look = m.GetComponent<PlayerLook>();
            cam = look != null ? look.cam : Camera.main;
        }
        if (cam == null || sanity == null) return;

        bool blocked = SafeRoom.Contains(player.position) || (shade != null && shade.isActiveAndEnabled && shade.ThreatLevel >= 1f)
                       || PlayerHiding.PlayerIsHidden;
        if (phantom != null) UpdatePhantom(blocked);

        float s = sanity.Normalized;
        if (blocked || s > startBelowSanity) return;

        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Mathf.Lerp(interval.x, interval.y, s / Mathf.Max(0.01f, startBelowSanity)) * Random.Range(0.7f, 1.3f);

        float r = Random.value;
        if (r < 0.45f && phantom == null) SpawnPhantom();
        else if (r < 0.7f && !footstepsRunning) StartCoroutine(FootstepsBehind());
        else if (r < 0.85f)
            AudioLibrary.PlayAt("Ambience/Whispers", cam.transform.position + cam.transform.right * (Random.value < 0.5f ? -0.6f : 0.6f),
                0.8f, 5f, ProceduralAudio.Whisper, 0.15f);
        else FlickerNearest();
    }

    // ================================================================ Bóng ma giả

    private void SpawnPhantom()
    {
        Transform template = shade != null ? shade.ModelTemplate : null;
        if (template == null) return;

        for (int i = 0; i < 20; i++)
        {
            float side = Random.value < 0.5f ? -1f : 1f;
            Vector3 dir = Quaternion.Euler(0f, side * Random.Range(phantomAngle.x, phantomAngle.y), 0f) *
                          Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            Vector3 p = player.position + dir * Random.Range(phantomDistance.x, phantomDistance.y);
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas)) continue;
            Vector3 chest = hit.position + Vector3.up * 1.3f;
            if (SafeRoom.Contains(hit.position) || SafeLight.IsLit(chest, true)) continue; // chỉ hiện trong tối
            if (Physics.Linecast(cam.transform.position, chest, occluders, QueryTriggerInteraction.Ignore)) continue; // phải thấy được

            GameObject go = Instantiate(template.gameObject, hit.position, Quaternion.identity);
            go.name = "ShadePhantom";
            go.SetActive(true);
            foreach (Collider c in go.GetComponentsInChildren<Collider>()) Destroy(c);
            phantom = go.transform;
            phantom.localScale = template.lossyScale;
            FacePlayer();
            phantomLife = Random.Range(phantomLifetime.x, phantomLifetime.y);
            lookTimer = 0f;
            vanishing = false;
            return;
        }
    }

    private void UpdatePhantom(bool blocked)
    {
        if (vanishing) return;
        FacePlayer();
        phantomLife -= Time.deltaTime;

        Vector3 chest = phantom.position + Vector3.up * 1.3f;
        Vector3 toP = chest - cam.transform.position;
        bool los = !Physics.Linecast(cam.transform.position, chest, occluders, QueryTriggerInteraction.Ignore);
        bool looking = los && Vector3.Angle(cam.transform.forward, toP) < vanishLookAngle;
        lookTimer = looking ? lookTimer + Time.deltaTime : 0f;

        bool lit = flashlight != null && flashlight.IsIlluminating(chest, occluders);
        bool close = toP.magnitude < vanishDistance;

        if (lookTimer > 0.2f || lit || close)
        {
            sanity?.Damage(sanityOnSeen);
            AudioLibrary.PlayAt("Hallucinations", chest, 0.9f, 15f, ProceduralAudio.Whisper, 0.2f);
            StartCoroutine(Vanish());
        }
        else if (blocked || phantomLife <= 0f) StartCoroutine(Vanish());
    }

    private void FacePlayer()
    {
        Vector3 d = player.position - phantom.position;
        d.y = 0f;
        if (d.sqrMagnitude > 0.01f) phantom.rotation = Quaternion.LookRotation(d);
    }

    private IEnumerator Vanish()
    {
        vanishing = true;
        Transform p = phantom;
        Vector3 s0 = p.localScale;
        for (float t = 0f; t < 0.3f && p != null; t += Time.deltaTime)
        {
            float k = t / 0.3f;
            p.localScale = new Vector3(s0.x * (1f - k), s0.y * (1f + k * 0.4f), s0.z * (1f - k)); // kéo dài rồi tan
            yield return null;
        }
        if (p != null) Destroy(p.gameObject);
        phantom = null;
        vanishing = false;
    }

    // ================================================================ Âm thanh / đèn

    private IEnumerator FootstepsBehind()
    {
        footstepsRunning = true;
        Vector3 back = -Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        float dist = Random.Range(4.5f, 6f);
        int steps = Random.Range(4, 7);
        for (int i = 0; i < steps; i++)
        {
            // Người chơi quay lại nhìn -> im bặt
            Vector3 pos = player.position + back * dist;
            if (Vector3.Angle(cam.transform.forward, pos - cam.transform.position) < 70f) break;
            AudioLibrary.PlayAt("Ambience/Footsteps", pos, 0.75f, 12f, ProceduralAudio.Footstep, 0.08f);
            dist = Mathf.Max(1.2f, dist - 0.7f);
            yield return new WaitForSeconds(Random.Range(0.5f, 0.65f));
        }
        footstepsRunning = false;
    }

    private void FlickerNearest()
    {
        FlickerLight best = null;
        float bestSqr = 64f;
        foreach (FlickerLight f in FlickerLight.All)
        {
            if (f == null) continue;
            float d = (f.transform.position - player.position).sqrMagnitude;
            if (d < bestSqr) { bestSqr = d; best = f; }
        }
        if (best != null) best.Flicker(Random.Range(0.3f, 0.7f));
    }
}
