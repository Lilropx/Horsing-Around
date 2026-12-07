using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Neo quái đứng yên (ngủ) trong một phòng cho tới khi người chơi tới đủ gần TÍNH THEO SỐ PHÒNG.
/// Lúc ngủ: script AI của quái bị tắt (không đi, không nghe, không săn), chỉ chạy animation đứng yên.
///
/// Thức dậy khi:
///   - người chơi bước vào phòng cách phòng neo &lt;= activationRooms phòng, hoặc
///   - người chơi lại gần trong bán kính wakeDistance (m) — phòng hờ khi tường không chắn, hoặc
///   - quá maxDormantTime giây (0 = không bao giờ), để căn nhà không "chết" mãi.
/// MonsterDirector gắn component này khi thả quái.
/// </summary>
[DisallowMultipleComponent]
public class MonsterAnchor : MonoBehaviour
{
    [SerializeField] private int activationRooms = 1;
    [SerializeField] private float wakeDistance = 4f;
    [SerializeField] private float maxDormantTime;
    [SerializeField] private float checkInterval = 0.25f;

    public RoomModule AnchorRoom { get; private set; }
    public bool IsDormant { get; private set; }
    public float DormantTime { get; private set; }

    /// <summary>Phát khi quái thức dậy.</summary>
    public event System.Action<MonsterBase> Woke;

    private MonsterBase monster;
    private LevelGenerator level;
    private Transform player;
    private Dictionary<RoomModule, int> distances;
    private float checkTimer;
    private RoomModule lastPlayerRoom;

    public void Setup(MonsterBase target, LevelGenerator gen, Transform playerTransform, RoomModule room,
        int roomsToWake, float wakeMeters, float maxDormantSeconds)
    {
        monster = target;
        level = gen;
        player = playerTransform;
        AnchorRoom = room;
        activationRooms = Mathf.Max(0, roomsToWake);
        wakeDistance = Mathf.Max(0f, wakeMeters);
        maxDormantTime = Mathf.Max(0f, maxDormantSeconds);
        distances = RoomGraph.Distances(room);

        IsDormant = true;
        DormantTime = 0f;
        monster.enabled = false; // tắt AI: Update / nghe tiếng ồn / Start chưa chạy
        monster.OnDormant();
        if (monster.TryGetComponent(out NavMeshAgent agent) && agent.isOnNavMesh)
        {
            agent.ResetPath();
            agent.velocity = Vector3.zero;
        }
    }

    /// <summary>Số phòng giữa người chơi và phòng neo (-1 nếu không xác định).</summary>
    public int RoomsFromPlayer
    {
        get
        {
            if (player == null || level == null) return -1;
            RoomModule r = RoomGraph.RoomAt(level.Rooms, player.position);
            if (r == null) r = lastPlayerRoom;
            if (r == null || distances == null || !distances.TryGetValue(r, out int d)) return -1;
            return d;
        }
    }

    private void Update()
    {
        if (!IsDormant) return;

        DormantTime += Time.deltaTime;
        checkTimer -= Time.deltaTime;
        if (checkTimer > 0f) return;
        checkTimer = checkInterval;

        if (player == null)
        {
            PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
            if (motor == null) return;
            player = motor.transform;
        }

        if (maxDormantTime > 0f && DormantTime >= maxDormantTime) { Wake("hết thời gian ngủ"); return; }

        // Co-op: người chơi NÀO tới gần cũng đánh thức (chơi đơn chỉ có người chơi của máy này)
        if (PlayerTarget.All.Count > 0)
        {
            foreach (PlayerTarget t in PlayerTarget.All)
                if (t != null && t.IsAlive && CheckWake(t.Position)) return;
        }
        else CheckWake(player.position);
    }

    private bool CheckWake(Vector3 playerPos)
    {
        Vector3 d = playerPos - transform.position;
        d.y = 0f;
        if (wakeDistance > 0f && d.sqrMagnitude <= wakeDistance * wakeDistance) { Wake("người chơi quá gần"); return true; }

        if (level == null) return false;
        RoomModule room = RoomGraph.RoomAt(level.Rooms, playerPos);
        if (room == null) return false; // đang đứng giữa ngưỡng cửa: giữ phòng cũ
        lastPlayerRoom = room;
        if (distances != null && distances.TryGetValue(room, out int rooms) && rooms <= activationRooms)
        {
            Wake($"người chơi vào {room.name} (cách {rooms} phòng)");
            return true;
        }
        return false;
    }

    /// <summary>Đánh thức ngay (vd. quái khác kêu gọi, sự kiện kịch bản).</summary>
    public void Wake(string reason = "")
    {
        if (!IsDormant) return;
        IsDormant = false;
        if (monster != null)
        {
            monster.enabled = true; // OnEnable + Start của quái chạy lúc này
            Debug.Log($"[MonsterAnchor] {monster.name} thức dậy sau {DormantTime:0}s: {reason}", monster);
            Woke?.Invoke(monster);
        }
        enabled = false;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!IsDormant) return;
        Gizmos.color = new Color(0.4f, 0.6f, 1f, 0.8f);
        Gizmos.DrawWireSphere(transform.position + Vector3.up, 0.6f);
        if (wakeDistance > 0f) Gizmos.DrawWireSphere(transform.position, wakeDistance);
        UnityEditor.Handles.Label(transform.position + Vector3.up * 2f,
            $"Ngủ ({activationRooms} phòng / {DormantTime:0}s)");
    }
#endif
}
