using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// "BÁO VỊ TRÍ" khi đủ tiền mục tiêu (kiểu điểm khai thác cuối của R.E.P.O.) - host / chơi đơn.
/// Đủ tiền thì nhà biết người chơi sắp đi và gọi quái tới, để không ai nán lại:
///  1. Cửa chính: 3 tiếng động rất lớn trong ~10 giây (bán kính 30 m) + quái đang thức trong 30 m được gợi ý (Nudge) về cửa.
///  2. Sau đó cách 3, 5, 7... giây (tối đa 30 giây): một điểm NGẪU NHIÊN trong phòng của một người chơi ngẫu nhiên
///     (không phải đúng chỗ họ đứng) phát tiếng ồn 12 m + nhà rên kẽo kẹt ở đó; quái đang thức trong 25 m được gợi ý tới.
///     Người trong phòng an toàn (sảnh) không bị báo.
/// Dừng khi ca làm kết thúc (đồng hồ dừng) hoặc màn hướng dẫn.
/// </summary>
public class GoalPing : MonoBehaviour
{
    public static GoalPing Instance { get; private set; }

    private LevelGenerator level;
    private RenovationManager hooked;
    private Coroutine routine;

    /// <summary>Số lần đã báo (debug / kiểm thử).</summary>
    public int PingCount { get; private set; }
    public bool Active => routine != null;

    private static bool Authority => !NetSession.IsClientOnly;

    public static void Begin(LevelGenerator gen, GameObject host)
    {
        if (gen == null || host == null) return;
        if (Instance == null) Instance = host.AddComponent<GoalPing>();
        Instance.level = gen;
        Instance.PingCount = 0;
        if (Instance.routine != null) { Instance.StopCoroutine(Instance.routine); Instance.routine = null; }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (hooked != null) hooked.OnGoalReached -= OnGoal;
    }

    private void Update()
    {
        // Đăng ký muộn: RenovationManager có thể sinh sau
        if (hooked == null && RenovationManager.Instance != null)
        {
            hooked = RenovationManager.Instance;
            hooked.OnGoalReached += OnGoal;
        }
    }

    private void OnGoal()
    {
        if (!Authority || TutorialDirector.Instance != null || routine != null) return;
        routine = StartCoroutine(Run());
    }

    /// <summary>Bắt đầu báo ngay (kiểm thử).</summary>
    public void StartNow()
    {
        if (routine == null) routine = StartCoroutine(Run());
    }

    private static bool Running => HouseClock.Instance != null && HouseClock.Instance.Ticking;

    private IEnumerator Run()
    {
        ExitDoor door = FindFirstObjectByType<ExitDoor>();
        Vector3 doorPos = door != null ? door.transform.position : (level != null && level.StartRoom != null ? level.StartRoom.transform.position : Vector3.zero);

        for (int i = 0; i < 3 && Running; i++)
        {
            Ping(doorPos, 30f, 30f, true);
            yield return new WaitForSeconds(3.3f);
        }

        float wait = 3f;
        while (Running)
        {
            yield return new WaitForSeconds(wait);
            wait = Mathf.Min(30f, wait + 2f);
            if (!Running) break;
            if (TryPickPlayerRoomPoint(out Vector3 p)) Ping(p, 12f, 25f, false);
        }
        routine = null;
    }

    private void Ping(Vector3 at, float noiseRadius, float nudgeRadius, bool atDoor)
    {
        PingCount++;
        NoiseSystem.Emit(at + Vector3.up, noiseRadius, NoiseType.Impact, gameObject);
        NetSfx.Shared(atDoor ? "Doors/Slam" : "Ambience/Creaks", atDoor ? "Slam" : "Creak", at + Vector3.up, atDoor ? 1f : 0.8f, atDoor ? 40f : 22f, 0.08f);
        foreach (MonsterBase m in MonsterBase.All.ToArray())
        {
            if (m == null || !m.enabled || m is ShadeMonster || !m.AcceptsNudge || m.ThreatLevel >= 0.5f) continue;
            if ((m.transform.position - at).sqrMagnitude <= nudgeRadius * nudgeRadius) m.Nudge(at);
        }
    }

    /// <summary>Điểm ngẫu nhiên trong phòng của một người chơi ngẫu nhiên (ngoài phòng an toàn).</summary>
    private bool TryPickPlayerRoomPoint(out Vector3 point)
    {
        point = default;
        var who = new List<PlayerTarget>();
        foreach (PlayerTarget t in PlayerTarget.All) if (t != null && t.IsAlive && !t.InSafeRoom) who.Add(t);
        if (who.Count == 0 || level == null) return false;
        PlayerTarget pick = who[Random.Range(0, who.Count)];
        RoomModule room = RoomGraph.RoomAt(level.Rooms, pick.Position);
        Vector3 center = room != null ? room.transform.position : pick.Position;
        Vector3 size = room != null ? room.Size : new Vector3(6f, 0f, 6f);
        for (int i = 0; i < 8; i++)
        {
            Vector3 local = new Vector3(Random.Range(-0.35f, 0.35f) * size.x, 0f, Random.Range(-0.35f, 0.35f) * size.z);
            Vector3 p = room != null ? room.transform.TransformPoint(local) : center + local;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, NavMesh.AllAreas)) { point = hit.position; return true; }
        }
        point = pick.Position;
        return true;
    }
}
