using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// BIẾN MẤT / XUẤT HIỆN LẠI kiểu R.E.P.O. (host / chơi đơn). MonsterDirector gắn cho mọi quái trừ Shade.
/// Quái đang thức mà không đe doạ ai:
///  - Giai đoạn 1: đếm RespawnDelay() giây (90 s đầu ca -> 25 s lúc hết giờ; càng ở lâu càng ngắn). Không dừng.
///  - Giai đoạn 2: đếm thêm 20..40 s, nhưng DỪNG khi có người chơi trong 15 m (đang ở gần người chơi thì không biến).
///  - Hết: "xuất hiện lại" ở chỗ khuất tầm nhìn, cách một người chơi ngẫu nhiên 8..15 m (MonsterBase.Relocate).
/// Tiếng ồn lớn (bán kính >= 10 m: búa tạ, đồ vỡ, còi...) trừ 5 s vào giai đoạn 1 - nhà ồn thì quái kéo tới sớm.
/// Quái bị giết: MonsterDirector cho xuất hiện lại sau RespawnDelay() x3.
/// </summary>
[DisallowMultipleComponent]
public class MonsterRelocator : MonoBehaviour
{
    private const float NearRadius = 15f;
    private const float LoudNoise = 10f;

    private MonsterBase monster;
    private float phase1, phase2;

    public float Phase1Left => phase1;
    public float Phase2Left => phase2;
    public int RelocateCount { get; private set; }

    /// <summary>Thời gian giai đoạn 1 theo tiến độ ca làm: 90 s lúc mới vào -> 25 s khi hết giờ.</summary>
    public static float RespawnDelay()
    {
        HouseClock c = HouseClock.Instance;
        float t = c != null && c.Limit > 0f ? 1f - c.Remaining / c.Limit : 0f;
        return Mathf.Lerp(90f, 25f, Mathf.Clamp01(t)) * Random.Range(0.85f, 1.15f);
    }

    private void Awake()
    {
        monster = GetComponent<MonsterBase>();
        ResetTimers();
    }

    private void OnEnable() => NoiseSystem.NoiseMade += OnNoise;
    private void OnDisable() => NoiseSystem.NoiseMade -= OnNoise;

    private void ResetTimers()
    {
        phase1 = RespawnDelay();
        phase2 = Random.Range(20f, 40f);
    }

    private void OnNoise(NoiseEvent e)
    {
        if (e.radius >= LoudNoise && phase1 > 0f) phase1 = Mathf.Max(0f, phase1 - 5f);
    }

    private void Update()
    {
        if (monster == null || !monster.enabled || monster.IsRepelled) return; // đang ngủ ở neo / bị xua
        HouseClock clock = HouseClock.Instance;
        if (clock == null || !clock.Ticking || TutorialDirector.Instance != null) return;
        if (monster.ThreatLevel >= 0.5f) { ResetTimers(); return; } // đang săn ai đó: không biến

        float dt = Time.deltaTime;
        if (phase1 > 0f) { phase1 -= dt; return; }
        if (AnyPlayerNear(transform.position, NearRadius)) return; // giai đoạn 2 dừng khi có người ở gần
        phase2 -= dt;
        if (phase2 > 0f) return;

        if (FindSpawnNearPlayer(out Vector3 p))
        {
            monster.Relocate(p);
            RelocateCount++;
            Debug.Log($"[MonsterRelocator] {monster.name} xuất hiện lại gần người chơi (lần {RelocateCount})", this);
        }
        ResetTimers();
    }

    private static bool AnyPlayerNear(Vector3 p, float r)
    {
        foreach (PlayerTarget t in PlayerTarget.All)
            if (t != null && t.IsAlive && (t.Position - p).sqrMagnitude <= r * r) return true;
        return false;
    }

    /// <summary>Điểm NavMesh cách một người chơi ngẫu nhiên 8..15 m, khuất tầm nhìn của MỌI người chơi, ngoài phòng an toàn.</summary>
    public static bool FindSpawnNearPlayer(out Vector3 point)
    {
        point = default;
        var alive = new System.Collections.Generic.List<PlayerTarget>();
        foreach (PlayerTarget t in PlayerTarget.All) if (t != null && t.IsAlive) alive.Add(t);
        if (alive.Count == 0) return false;
        PlayerTarget who = alive[Random.Range(0, alive.Count)];

        for (int i = 0; i < 30; i++)
        {
            Vector2 c = Random.insideUnitCircle.normalized * Random.Range(8f, 15f);
            Vector3 probe = who.Position + new Vector3(c.x, 0f, c.y);
            if (!NavMesh.SamplePosition(probe, out NavMeshHit hit, 2.5f, NavMesh.AllAreas)) continue;
            if (SafeRoom.Contains(hit.position)) continue;
            // Phải đi tới được người đó (không kẹt trong phòng còn bị tường chặn)
            var path = new NavMeshPath();
            if (!NavMesh.CalculatePath(hit.position, who.Position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete) continue;
            bool seen = false;
            foreach (PlayerTarget t in alive)
            {
                if (Vector3.Distance(t.Position, hit.position) < 6f) { seen = true; break; }
                if (!Physics.Linecast(t.EyePosition, hit.position + Vector3.up * 1f, 1, QueryTriggerInteraction.Ignore)) { seen = true; break; }
            }
            if (seen) continue;
            point = hit.position;
            return true;
        }
        return false;
    }
}
