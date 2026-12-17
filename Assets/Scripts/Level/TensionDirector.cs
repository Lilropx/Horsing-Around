using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ĐẠO DIỄN ĐỘ CĂNG THẲNG (host / chơi đơn) - kiểu AI Director: người chơi không được yên ổn quá lâu.
///  - Mỗi người chơi có "lần cuối bị đe doạ": có quái đang nhắm họ với ThreatLevel >= 0.5, hoặc quái thức ở trong 8 m.
///  - Yên quá CalmLimit giây (90 -> 50 theo độ khó) -> gợi ý (MonsterBase.Nudge) cho một con quái đang thức, rảnh, gần nhất
///    đi về KHU VỰC của người đó (điểm ngẫu nhiên quanh họ, không phải vị trí chính xác). Không con nào thức thì đánh thức
///    con đang ngủ gần nhất. Shade không bị gợi ý (nó có luật bóng tối riêng).
///  - Nhịp nghỉ: vừa bị đe doạ xong thì đồng hồ yên ổn tính lại từ đầu -> sau cuộc rượt luôn có khoảng thở.
/// Không chạy khi đồng hồ ca làm đã hết giờ (đèn đang tắt / Shade săn) và trong màn hướng dẫn.
/// </summary>
public class TensionDirector : MonoBehaviour
{
    public static TensionDirector Instance { get; private set; }

    private const float ThreatNearDistance = 8f;
    private const float NudgeCooldown = 30f;
    private const float NudgeRadius = 7f;

    private LevelGenerator level;
    private readonly Dictionary<PlayerTarget, float> lastThreat = new Dictionary<PlayerTarget, float>();
    private float lastNudge = -999f;
    private float tick;

    /// <summary>Debug / kiểm thử: lần gợi ý gần nhất.</summary>
    public string LastNudge { get; private set; } = "-";
    public int NudgeCount { get; private set; }

    private static bool Authority => !NetSession.IsClientOnly;

    public float CalmLimit => Mathf.Lerp(90f, 50f, level != null ? level.Difficulty : 0.3f);

    public static void Begin(LevelGenerator gen, GameObject host)
    {
        if (gen == null || host == null) return;
        if (Instance == null) Instance = host.AddComponent<TensionDirector>();
        Instance.level = gen;
        Instance.lastThreat.Clear();
        Instance.lastNudge = -999f;
        Instance.NudgeCount = 0;
        Instance.LastNudge = "-";
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Giây yên ổn của người chơi này (debug).</summary>
    public float CalmFor(PlayerTarget t) => t != null && lastThreat.TryGetValue(t, out float at) ? Time.time - at : 0f;

    private void Update()
    {
        if (!Authority || level == null) return;
        HouseClock clock = HouseClock.Instance;
        if (clock == null || !clock.Ticking || clock.Current != HouseClock.Phase.Running) return;
        if (TutorialDirector.Instance != null) return;

        tick -= Time.deltaTime;
        if (tick > 0f) return;
        tick = 1f;

        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive) continue;
            if (!lastThreat.ContainsKey(t) || Threatened(t)) { lastThreat[t] = Time.time; continue; }
            if (Time.time - lastThreat[t] < CalmLimit || Time.time - lastNudge < NudgeCooldown) continue;

            if (TryNudgeToward(t))
            {
                lastNudge = Time.time;
                lastThreat[t] = Time.time - CalmLimit * 0.5f; // vẫn yên thì lần sau đến sớm hơn
            }
        }
    }

    private static bool Threatened(PlayerTarget t)
    {
        foreach (MonsterBase m in MonsterBase.All)
        {
            if (m == null || !m.enabled) continue;
            if (m.Target == t && m.ThreatLevel >= 0.5f) return true;
            if (!(m is ShadeMonster) && (m.transform.position - t.Position).sqrMagnitude <= ThreatNearDistance * ThreatNearDistance) return true;
        }
        return false;
    }

    private bool TryNudgeToward(PlayerTarget t)
    {
        Vector3 area = AreaAround(t.Position);

        // 1. Quái đang thức, rảnh (không đang đuổi ai), gần nhất
        MonsterBase best = null;
        float bestD = float.PositiveInfinity;
        foreach (MonsterBase m in MonsterBase.All)
        {
            if (m == null || !m.enabled || m is ShadeMonster || !m.AcceptsNudge || m.IsRepelled || m.ThreatLevel >= 0.5f) continue;
            float d = (m.transform.position - t.Position).sqrMagnitude;
            if (d < bestD) { bestD = d; best = m; }
        }

        // 2. Không có: đánh thức con đang ngủ gần nhất
        if (best == null)
        {
            MonsterAnchor sleeper = null;
            foreach (MonsterAnchor a in FindObjectsByType<MonsterAnchor>(FindObjectsSortMode.None))
            {
                if (a == null || !a.IsDormant || a.GetComponent<ShadeMonster>() != null) continue;
                float d = (a.transform.position - t.Position).sqrMagnitude;
                if (d < bestD) { bestD = d; sleeper = a; }
            }
            if (sleeper == null) return false;
            sleeper.Wake("đạo diễn: người chơi yên quá lâu");
            best = sleeper.GetComponent<MonsterBase>();
            if (best == null) return false;
        }

        best.Nudge(area);
        NudgeCount++;
        LastNudge = $"{best.name} -> gần người chơi ({Mathf.Sqrt(bestD):0} m) sau {Time.time - lastThreat[t]:0}s yên";
        Debug.Log($"[TensionDirector] {LastNudge}", this);
        return true;
    }

    /// <summary>Điểm NavMesh ngẫu nhiên quanh người chơi (không đúng chỗ họ đứng).</summary>
    private static Vector3 AreaAround(Vector3 p)
    {
        for (int i = 0; i < 8; i++)
        {
            Vector2 r = Random.insideUnitCircle.normalized * Random.Range(3f, NudgeRadius);
            if (UnityEngine.AI.NavMesh.SamplePosition(p + new Vector3(r.x, 0f, r.y), out UnityEngine.AI.NavMeshHit hit, 2f, UnityEngine.AI.NavMesh.AllAreas))
                return hit.position;
        }
        return p;
    }
}
