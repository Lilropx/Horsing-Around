using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Quái NHỚ TỦ (host / chơi đơn). MonsterBase tự gắn cho quái đi bộ (trừ Shade - có luật tủ riêng, và cá mập - ở dưới sàn).
///  - Ghi nhớ: người đang bị nó đuổi / ở gần chui vào tủ, hoặc nó canh tủ rồi bỏ cuộc -> nhớ cái tủ đó vài phút.
///  - Lần đầu nó vẫn bỏ đi như cũ. Nhưng khi đi tuần (MonsterBase.RandomRoomPoint) nó hay quay lại các tủ đã nhớ,
///    và nếu cái tủ nó nhớ (sau khi đã rời đi ít nhất một lần) đang có người: giật cửa lôi người đó ra.
/// Vì vậy trốn mãi một tủ không còn an toàn: phải đổi chỗ trốn, hoặc ra ngoài làm việc tiếp.
/// </summary>
[DisallowMultipleComponent]
public class ClosetSearch : MonoBehaviour
{
    private class Memory
    {
        public float at;
        public bool leftOnce;   // quái đã đi xa tủ này ít nhất một lần kể từ khi nhớ
    }

    /// <summary>Nhớ tủ bao lâu (giây).</summary>
    private const float MemorySeconds = 300f;
    /// <summary>Xác suất mỗi lần chọn điểm đi tuần thì ghé một tủ đã nhớ.</summary>
    private const float VisitChance = 0.35f;
    private const float LeaveDistance = 7f;
    private const float RevealDistance = 2.2f;
    /// <summary>Đứng trước tủ bao lâu thì giật cửa (đủ để người chơi nghe tiếng bước chân dừng lại).</summary>
    private const float RevealDelay = 1.2f;
    private const float RememberSightRange = 9f;
    /// <summary>Quái khựng lại bao lâu sau khi giật cửa.</summary>
    private const float RevealPause = 1.5f;

    public static bool Eligible(MonsterBase m) => m != null && !(m is ShadeMonster) && !(m is FloorShark);

    private MonsterBase monster;
    private readonly Dictionary<HidingSpot, Memory> memory = new Dictionary<HidingSpot, Memory>();
    private readonly List<HidingSpot> buffer = new List<HidingSpot>();
    private HidingSpot standingAt;
    private float standTime;
    private float scanTimer;

    /// <summary>Số tủ đang nhớ (debug / kiểm thử).</summary>
    public int RememberedCount => memory.Count;

    private void Awake() => monster = GetComponent<MonsterBase>();

    /// <summary>Nhớ cái tủ này (gọi khi quái bỏ cuộc canh tủ, hoặc thấy người chui vào).</summary>
    public void Remember(HidingSpot spot)
    {
        if (spot == null) return;
        if (memory.TryGetValue(spot, out Memory m)) m.at = Time.time;
        else memory[spot] = new Memory { at = Time.time };
    }

    /// <summary>MonsterBase.RandomRoomPoint hỏi: có ghé một tủ đã nhớ không.</summary>
    public bool TryPickVisit(out Vector3 point)
    {
        point = default;
        if (memory.Count == 0 || Random.value > VisitChance) return false;
        buffer.Clear();
        foreach (KeyValuePair<HidingSpot, Memory> kv in memory)
            if (kv.Key != null && kv.Value.leftOnce && Time.time - kv.Value.at < MemorySeconds) buffer.Add(kv.Key);
        if (buffer.Count == 0) return false;
        HidingSpot s = buffer[Random.Range(0, buffer.Count)];
        if (!NavMesh.SamplePosition(s.ExitPosition, out NavMeshHit hit, 2f, NavMesh.AllAreas)) return false;
        point = hit.position;
        return true;
    }

    private void Update()
    {
        if (monster == null || !monster.enabled || monster.IsRepelled) { standTime = 0f; return; }

        // 1. Ghi nhớ: người bị nhắm vừa chui tủ trước mặt nó (đang đuổi, hoặc ở gần và thấy được)
        PlayerTarget t = monster.Target;
        if (t != null && t.IsAlive && t.IsHidden && t.Spot != null && !memory.ContainsKey(t.Spot))
        {
            float d = Vector3.Distance(transform.position, t.Spot.transform.position);
            bool sees = d <= RememberSightRange &&
                        !Physics.Linecast(transform.position + Vector3.up * 0.8f, t.Spot.transform.position + Vector3.up, 1, QueryTriggerInteraction.Ignore);
            if (monster.ThreatLevel >= 0.5f || sees)
            {
                Remember(t.Spot);
                if (monster.LogsStates) Debug.Log($"[ClosetSearch] {monster.name} nhớ tủ {t.Spot.name}", this);
            }
        }

        scanTimer -= Time.deltaTime;
        if (scanTimer > 0f) return;
        scanTimer = 0.2f;
        float step = 0.2f;

        // 2. Đánh dấu đã rời đi / quên tủ cũ
        HidingSpot near = null;
        float nearD = float.PositiveInfinity;
        buffer.Clear();
        foreach (KeyValuePair<HidingSpot, Memory> kv in memory)
        {
            if (kv.Key == null || Time.time - kv.Value.at > MemorySeconds) { buffer.Add(kv.Key); continue; }
            float d = Flat(transform.position, kv.Key.ExitPosition); // gián bò trên tường / trần: tính theo mặt sàn
            if (d >= LeaveDistance) kv.Value.leftOnce = true;
            if (kv.Value.leftOnce && d <= RevealDistance && d < nearD) { nearD = d; near = kv.Key; }
        }
        foreach (HidingSpot s in buffer) memory.Remove(s);

        // 3. Đứng trước tủ đã nhớ mà trong tủ có người -> giật cửa
        if (near == null || !Occupied(near)) { standingAt = null; standTime = 0f; return; }
        if (standingAt != near) { standingAt = near; standTime = 0f; }
        standTime += step;
        if (standTime < RevealDelay) return;

        Reveal(near);
        standingAt = null;
        standTime = 0f;
        memory[near].at = Time.time;
        memory[near].leftOnce = false; // phải rời đi lần nữa mới lục lại
    }

    private static float Flat(Vector3 a, Vector3 b) { a.y = 0f; b.y = 0f; return Vector3.Distance(a, b); }

    private static bool Occupied(HidingSpot spot)
    {
        foreach (PlayerTarget t in PlayerTarget.All)
            if (t != null && t.IsAlive && t.IsHidden && t.Spot == spot) return true;
        return false;
    }

    /// <summary>Lôi mọi người trong tủ này ra (máy mình: trực tiếp; client: qua mạng).</summary>
    private void Reveal(HidingSpot spot)
    {
        Vector3 p = spot.transform.position + Vector3.up;
        NetSfx.Shared("Doors/Slam", "Slam", p, 1f, 22f, 0.06f);
        NoiseSystem.Emit(spot.ExitPosition, 10f, NoiseType.Impact, gameObject);
        foreach (PlayerTarget t in PlayerTarget.All.ToArray())
        {
            if (t == null || !t.IsAlive || !t.IsHidden || t.Spot != spot) continue;
            if (t.IsLocal) PlayerHiding.Local?.ForceOut();
            else NetWorld.SendUnhide(t.ClientId);
        }
        monster.Startle(RevealPause); // khựng lại sau khi giật cửa: người chơi kịp chạy
        Debug.Log($"[ClosetSearch] {monster.name} nhớ tủ {spot.name}: giật cửa lôi người chơi ra", this);
    }
}
