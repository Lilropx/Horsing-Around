using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Đồng hồ ca làm. Người chơi không được lảng vảng trong nhà mãi:
///  Running   Đếm ngược LevelPlan.TimeLimit (HUD hiện mm:ss, còn 60 giây thì đỏ + nhấp nháy).
///  Dimming   Hết giờ: đèn từng phòng chập chờn rồi tắt hẳn, phòng xa sảnh trước, sảnh (phòng an toàn) cuối cùng.
///            Phòng đã tắt = hỏng đèn: công tắc / cầu dao không cứu được nữa.
///  Dark      Tắt hết: Shade "không ngừng" săn người chơi (không ngại phòng an toàn, cầu dao không xua được).
///            Màn không có Shade thì host thả một con.
/// Host (hoặc chơi đơn) tính giờ và gửi cho client (NetWorld.SendClock); client chỉ hiển thị + chập chờn đèn cho đẹp,
/// trạng thái đèn thật đi theo đồng bộ điện của PowerSystem.
/// </summary>
public class HouseClock : MonoBehaviour
{
    public enum Phase : byte { Running, Dimming, Dark }

    public static HouseClock Instance { get; private set; }

    /// <summary>Mỗi bao nhiêu giây tắt thêm một phòng khi hết giờ.</summary>
    private const float DimInterval = 7f;
    /// <summary>Đèn chập chờn bao lâu trước khi tắt hẳn.</summary>
    private const float DimWarn = 1.6f;
    private const float SyncInterval = 3f;

    public float Limit { get; private set; }
    public float Remaining { get; private set; }
    public Phase Current { get; private set; } = Phase.Running;
    /// <summary>Số phòng đã tắt đèn.</summary>
    public int DimmedCount { get; private set; }
    public int RoomCount => order.Count;
    public bool Ticking { get; private set; }

    public event System.Action<Phase> PhaseChanged;

    private LevelGenerator level;
    private readonly List<RoomModule> order = new List<RoomModule>();
    private float dimTimer;
    private float syncTimer;
    private int flickeredIndex = -1;
    private bool warned60, warned120;

    private static bool Authority => !NetSession.IsClientOnly;

    // ================================================================ Khởi động

    /// <summary>LightingDirector gọi khi căn nhà sinh xong (mọi máy).</summary>
    public static void Begin(LevelGenerator gen)
    {
        if (gen == null || !Application.isPlaying) return;
        if (Instance == null)
        {
            var go = new GameObject("HouseClock");
            Instance = go.AddComponent<HouseClock>();
        }
        Instance.Setup(gen);
        HouseEvents.Begin(gen, Instance.gameObject); // sự kiện ngẫu nhiên giữa ca làm (host chạy)
        TensionDirector.Begin(gen, Instance.gameObject); // đạo diễn độ căng thẳng (host chạy)
        GoalPing.Begin(gen, Instance.gameObject); // đủ tiền mục tiêu: nhà báo vị trí người chơi cho quái (host chạy)
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Setup(LevelGenerator gen)
    {
        level = gen;
        LevelPlan.Recipe plan = LevelPlan.Active;
        Limit = plan != null ? plan.TimeLimit : LevelPlan.TimeLimitFor(CountRooms(gen), gen.Difficulty);
        Remaining = Limit;
        Current = Phase.Running;
        DimmedCount = 0;
        flickeredIndex = -1;
        dimTimer = DimInterval;
        syncTimer = 0f;
        warned60 = warned120 = false;
        Ticking = true;
        BuildOrder(gen);
        Debug.Log($"[HouseClock] Ca làm {Format(Limit)} ({order.Count} phòng sẽ tắt dần khi hết giờ)", this);
    }

    private static int CountRooms(LevelGenerator gen)
    {
        int n = 0;
        foreach (RoomModule r in gen.Rooms) if (r != null && r.Category == RoomModule.RoomCategory.Room) n++;
        return Mathf.Max(1, n);
    }

    /// <summary>Thứ tự tắt đèn: xa sảnh trước, sảnh cuối. Giống nhau trên mọi máy (nhà sinh theo seed).</summary>
    private void BuildOrder(LevelGenerator gen)
    {
        order.Clear();
        Dictionary<RoomModule, int> depth = RoomGraph.Distances(gen.StartRoom);
        var list = new List<(RoomModule room, int depth, int index)>();
        for (int i = 0; i < gen.Rooms.Count; i++)
        {
            RoomModule r = gen.Rooms[i];
            if (r == null || r == gen.StartRoom) continue;
            list.Add((r, depth.TryGetValue(r, out int d) ? d : 99, i));
        }
        list.Sort((a, b) => a.depth != b.depth ? b.depth.CompareTo(a.depth) : a.index.CompareTo(b.index));
        foreach (var e in list) order.Add(e.room);
        if (gen.StartRoom != null) order.Add(gen.StartRoom);
    }

    // ================================================================ Chạy

    /// <summary>Dừng đồng hồ (màn kết thúc).</summary>
    public void Stop() => Ticking = false;

    private void Update()
    {
        if (Ticking && TutorialDirector.Instance != null) Ticking = false; // màn hướng dẫn: không tính giờ
        if (!Ticking || level == null) return;
        float dt = Time.deltaTime;

        if (Current == Phase.Running)
        {
            Remaining = Mathf.Max(0f, Remaining - dt);
            Warnings();
            if (Authority && Remaining <= 0f) SetPhase(Phase.Dimming);
        }
        else if (Current == Phase.Dimming && Authority)
        {
            dimTimer -= dt;
            // Chập chờn báo trước phòng sắp tắt
            if (dimTimer <= DimWarn && flickeredIndex != DimmedCount) FlickerRoom(DimmedCount);
            if (dimTimer <= 0f)
            {
                dimTimer = DimInterval;
                DimRoom(DimmedCount);
                DimmedCount++;
                Sync();
                if (DimmedCount >= order.Count) SetPhase(Phase.Dark);
            }
        }

        if (Authority)
        {
            syncTimer -= dt;
            if (syncTimer <= 0f) Sync();
        }
    }

    private void Warnings()
    {
        PlayerTarget local = PlayerTarget.LocalTarget;
        if (local != null && !local.IsAlive) return;
        if (!warned120 && Remaining <= 120f && Limit > 180f)
        {
            warned120 = true;
            ScreenOverlay.Instance.Toast("2 minutes left - the house is getting restless", 4f);
        }
        if (!warned60 && Remaining <= 60f)
        {
            warned60 = true;
            ScreenOverlay.Instance.Toast("1 minute left! Then the lights start dying", 4f);
            AudioLibrary.PlayAt("Ambience/Knocks", Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.8f, 30f, null, 0.05f, 0f);
        }
    }

    private void SetPhase(Phase p)
    {
        if (Current == p) return;
        Current = p;
        if (p == Phase.Dimming)
        {
            Remaining = 0f;
            dimTimer = DimWarn + 0.2f; // phòng đầu tiên tắt gần như ngay
            ScreenOverlay.Instance.Toast("Time's up! The lights are dying - finish up and get out!", 5f);
            AudioLibrary.PlayAt("Lights/Buzz", Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.9f, 40f, () => ProceduralAudio.Buzz(), 0.03f, 0f);
        }
        else if (p == Phase.Dark)
        {
            ScreenOverlay.Instance.Toast("The house is dark. It's coming for you - RUN!", 5f);
            AudioLibrary.PlayAt("Monsters/Shade/Appear", Camera.main != null ? Camera.main.transform.position : Vector3.zero, 1f, 40f, null, 0.03f, 0f);
            if (Authority) UnleashShade();
        }
        PhaseChanged?.Invoke(p);
        if (Authority) Sync();
    }

    private void FlickerRoom(int index)
    {
        flickeredIndex = index;
        if (index < 0 || index >= order.Count || order[index] == null) return;
        RoomModule room = order[index];
        foreach (FlickerLight f in room.GetComponentsInChildren<FlickerLight>()) if (f != null && f.enabled) f.Flicker(DimWarn);
        Vector3 c = room.GetWorldBounds().center;
        AudioLibrary.PlayAt("Lights/Buzz", c, 0.7f, 18f, () => ProceduralAudio.Buzz(), 0.1f, 1f);
        if (room == level.StartRoom) SafeRoom.Instance?.FlickerLamp(DimWarn);
    }

    /// <summary>Tắt hẳn đèn phòng thứ index (host: qua PowerSystem -> tự đồng bộ; mọi máy: đèn dầu sảnh).</summary>
    private void DimRoom(int index)
    {
        if (index < 0 || index >= order.Count || order[index] == null) return;
        RoomModule room = order[index];
        if (Authority) PowerSystem.Instance?.SetRoomBroken(room, true);
        Vector3 c = room.GetWorldBounds().center;
        AudioLibrary.PlayAt("Lights/Pop", c, 0.8f, 20f, () => ProceduralAudio.Pop(), 0.1f, 1f);
        if (room == level.StartRoom) SafeRoom.Instance?.Extinguish();
    }

    private void UnleashShade()
    {
        MonsterDirector dir = FindFirstObjectByType<MonsterDirector>();
        bool found = false;
        foreach (MonsterBase m in FindObjectsByType<MonsterBase>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (m is ShadeMonster s)
            {
                found = true;
                s.Unleash();
            }
        }
        if (!found && dir != null) dir.SpawnLateShade();
    }

    // ================================================================ Mạng

    private void Sync()
    {
        syncTimer = SyncInterval;
        NetWorld.SendClock(Remaining, (byte)Current, DimmedCount);
    }

    /// <summary>Client: trạng thái từ host.</summary>
    public void ApplyNet(float remaining, byte phase, int dimmed)
    {
        if (Authority) return;
        Remaining = remaining;
        // Phòng host vừa tắt: chập chờn + tiếng ở máy này (đèn thật tắt theo đồng bộ điện)
        while (DimmedCount < dimmed && DimmedCount < order.Count)
        {
            FlickerRoom(DimmedCount);
            DimRoom(DimmedCount);
            DimmedCount++;
        }
        SetPhase((Phase)phase);
    }

    /// <summary>Host: gửi đủ trạng thái cho client vừa vào.</summary>
    public void SendTo(ulong client) => NetWorld.SendClock(Remaining, (byte)Current, DimmedCount, client);

    public static string Format(float seconds)
    {
        int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
        return $"{s / 60}:{s % 60:00}";
    }
}
