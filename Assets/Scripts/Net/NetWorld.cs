using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Đồng bộ THẾ GIỚI khi chơi online (Docs/NETWORKING.md, mục 5b). Host là nguồn sự thật:
///  - Client gửi YÊU CẦU (đóng đinh, cạy ván, lau, lắp kính, nhặt đồ...) -> host áp dụng -> PHÁT cho mọi client,
///    client áp dụng lại trong Replay() (cờ Replaying chặn gửi ngược). Nhiệm vụ / tiền tự cộng giống nhau trên mọi máy.
///  - Vật thể được gọi bằng ID của WorldRegistry (giống nhau trên mọi máy).
///  - Client vào sau / vừa sinh nhà xong: gửi Hello, host trả ảnh chụp toàn bộ trạng thái.
/// Một kênh NGO named message "HA.World", byte đầu là loại sự kiện (Op).
/// Chơi đơn: mọi hàm tĩnh ở đây chạy thẳng hành động gốc.
/// </summary>
public class NetWorld : MonoBehaviour
{
    private const string Msg = "HA.World";
    private const ulong NoHolder = ulong.MaxValue;

    private enum Op : byte
    {
        Hello, Snapshot, NailHit, Damage, Clean, DirtState, Repair, Place, BreakAgain, Door, Power, SwitchReq, RestoreReq,
        Flicker, Bulb, Battery, PickReq, Held, Drop, Poses, ItemGone, SpawnDirt, Win, WinReq, Noise, Blood,
        LobbyState, LobbySelect, Contract, ChoreReq, ChoreState, Storage,
        ShopBuy, Repel, ItemUse, ItemFx,
        Sfx, RadioReq, RadioState, // tiếng do người chơi gây ra (NetSfx), radio xe tải (LobbyRadio)
        Clock, Unhide,             // đồng hồ ca làm (HouseClock), quái nhớ tủ lôi người chơi ra (ClosetSearch)
    }

    public static NetWorld Instance { get; private set; }
    /// <summary>Đang áp dụng sự kiện từ host (không gửi ngược, không chuyển tiếp tiếng ồn).</summary>
    public static bool Replaying { get; private set; }
    /// <summary>Host đang xử lý yêu cầu của 1 client (code gameplay chạy thay client): NetSfx im, client đã tự gửi tiếng.</summary>
    public static bool HandlingRequest { get; private set; }

    private static NetworkManager NM => NetworkManager.Singleton;
    public static bool Online => NetSession.InSession && NM != null && NM.IsListening;
    /// <summary>Đang online và căn nhà đã được đánh ID (sẵn sàng đồng bộ).</summary>
    public static bool Active => Online && WorldRegistry.Ready && Instance != null;
    public static bool IsHost => Online && NM.IsServer;
    public static bool IsClient => Online && !NM.IsServer;
    public static ulong LocalClientId => Online ? NM.LocalClientId : 0UL;

    private CustomMessagingManager registeredOn;
    private NetworkManager hookedNm;
    private LevelGenerator level;
    private bool clientHelloSent;
    private bool snapshotReceived;

    // ---------------- Host
    private readonly HashSet<ulong> readyClients = new HashSet<ulong>();
    private readonly Dictionary<int, float> dirtOut = new Dictionary<int, float>();
    private readonly Dictionary<int, (Vector3 p, Quaternion r)> lastPose = new Dictionary<int, (Vector3, Quaternion)>();
    private readonly List<(int id, Vector3 pos, int room)> runtimeDirts = new List<(int, Vector3, int)>();
    private int nextRuntimeId = WorldRegistry.RuntimeIdBase;
    private bool powerDirty;
    private float poseTimer, dirtTimer;
    private PowerSystem hookedPower;

    // ---------------- Cả hai
    /// <summary>Ai đang cầm món nào (host quyết, client giữ bản sao để hiện đồ trên tay capsule).</summary>
    private readonly Dictionary<int, ulong> holders = new Dictionary<int, ulong>();
    /// <summary>Tấm tường đã lắp vào lỗ nào (slot id -> item id).</summary>
    private readonly Dictionary<int, int> slotItems = new Dictionary<int, int>();
    private readonly Dictionary<DragDoor, (float angle, float time)> doorSent = new Dictionary<DragDoor, (float, float)>();

    // ---------------- Client
    private readonly Dictionary<int, float> cleanOut = new Dictionary<int, float>();
    private float cleanTimer;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        Replaying = false;
    }

    private void Awake()
    {
        Instance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        Unregister();
        if (Instance == this) Instance = null;
    }

    // ================================================================ Vòng đời căn nhà

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Xe tải: cảnh dựng sẵn (không sinh ngẫu nhiên) -> đánh ID đồ vật ngay khung sau để đồ ném / dụng cụ cũng đồng bộ
        if (NetSession.IsLobbyScene(scene))
        {
            ResetLevelState();
            level = null;
            StartCoroutine(BuildLobbyWhenOnline(scene));
            return;
        }
        if (!NetSession.IsLevelScene(scene)) return;
        ResetLevelState();
        level = FindFirstObjectByType<LevelGenerator>();
        if (level != null) level.Generated += OnGenerated;
    }

    private void OnSceneUnloaded(Scene scene)
    {
        if (!NetSession.IsGameScene(scene)) return;
        if (level != null) level.Generated -= OnGenerated;
        level = null;
        ResetLevelState();
    }

    private void ResetLevelState()
    {
        WorldRegistry.Clear();
        readyClients.Clear();
        dirtOut.Clear();
        lastPose.Clear();
        runtimeDirts.Clear();
        nextRuntimeId = WorldRegistry.RuntimeIdBase;
        holders.Clear();
        slotItems.Clear();
        doorSent.Clear();
        cleanOut.Clear();
        clientHelloSent = false;
        snapshotReceived = false;
        powerDirty = false;
        if (hookedPower != null) hookedPower.PowerChanged -= OnPowerChanged;
        hookedPower = null;
    }

    private void OnGenerated(LevelGenerator gen)
    {
        if (!Online) return;
        StartCoroutine(BuildNextFrame(gen.gameObject.scene));
    }

    /// <summary>Client vào phòng: scene xe tải được nạp TRONG lúc bắt tay kết nối (phiên chưa bật) -> chờ online rồi mới dựng.</summary>
    private IEnumerator BuildLobbyWhenOnline(Scene scene)
    {
        for (float t = 0f; t < 30f && !Online; t += Time.unscaledDeltaTime)
        {
            if (!scene.isLoaded) yield break;
            yield return null;
        }
        if (Online) yield return BuildNextFrame(scene);
    }

    private IEnumerator BuildNextFrame(Scene scene)
    {
        yield return null; // để mọi director khác xử lý xong Generated (và các object bị huỷ ở lần sinh hỏng biến mất)
        if (!Online || !scene.isLoaded) yield break;
        WorldRegistry.Build(scene);

        PlayerMotor me = FindFirstObjectByType<PlayerMotor>();
        if (me != null) LocalPlayerTarget.For(me.transform);

        if (IsHost)
        {
            foreach (var kv in WorldRegistry.All(WorldRegistry.Kind.Item))
            {
                if (kv.Value == null) continue;
                var tag = kv.Value.gameObject.AddComponent<NetItemTag>();
                tag.itemId = kv.Key;
                lastPose[kv.Key] = (kv.Value.transform.position, kv.Value.transform.rotation);
            }
            hookedPower = PowerSystem.Instance;
            if (hookedPower != null) hookedPower.PowerChanged += OnPowerChanged;
        }
        else
        {
            // Đồ nằm tự do do host mô phỏng
            foreach (var kv in WorldRegistry.All(WorldRegistry.Kind.Item))
            {
                if (kv.Value == null) continue;
                if (!kv.Value.TryGetComponent(out NetItemFollower f)) f = kv.Value.gameObject.AddComponent<NetItemFollower>();
                f.SetTarget(kv.Value.transform.position, kv.Value.transform.rotation, true);
            }
            using var w = Begin(Op.Hello);
            ToHost(w);
            clientHelloSent = true;
        }
    }

    private void OnPowerChanged() => powerDirty = true;

    // ================================================================ Đăng ký kênh tin

    private void Update()
    {
        NetworkManager nm = NM;
        if (nm != null && nm.IsListening && nm.CustomMessagingManager != null && nm.CustomMessagingManager != registeredOn)
        {
            Unregister();
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, OnMessage);
            registeredOn = nm.CustomMessagingManager;
        }
        if (nm != hookedNm)
        {
            if (hookedNm != null) hookedNm.OnClientDisconnectCallback -= OnClientDisconnect;
            hookedNm = nm;
            if (nm != null) nm.OnClientDisconnectCallback += OnClientDisconnect;
        }
        if (!Active) return;

        UpdateHeldVisuals();
        if (IsHost) HostTick();
        else ClientTick();
    }

    private void Unregister()
    {
        if (registeredOn != null)
        {
            try { registeredOn.UnregisterNamedMessageHandler(Msg); } catch { }
        }
        registeredOn = null;
    }

    private void OnClientDisconnect(ulong clientId)
    {
        if (NM == null || !NM.IsServer) return;
        readyClients.Remove(clientId);
    }

    // ================================================================ Gửi / nhận

    private static FastBufferWriter Begin(Op op, int size = 64)
    {
        var w = new FastBufferWriter(size, Allocator.Temp, 1 << 20);
        w.WriteValueSafe((byte)op);
        return w;
    }

    private static void ToHost(FastBufferWriter w, NetworkDelivery d = NetworkDelivery.ReliableSequenced)
    {
        if (NM == null || NM.IsServer) return;
        NM.CustomMessagingManager.SendNamedMessage(Msg, NetworkManager.ServerClientId, w, d);
    }

    private readonly List<ulong> sendList = new List<ulong>();

    /// <summary>Host -> các client đã sẵn sàng (trừ 'except').</summary>
    private void ToClients(FastBufferWriter w, ulong except = NoHolder, NetworkDelivery d = NetworkDelivery.ReliableSequenced)
    {
        if (NM == null || !NM.IsServer) return;
        sendList.Clear();
        foreach (ulong id in readyClients)
            if (id != NM.LocalClientId && id != except && NM.ConnectedClients.ContainsKey(id)) sendList.Add(id);
        if (sendList.Count > 0) NM.CustomMessagingManager.SendNamedMessage(Msg, sendList, w, d);
    }

    private static void Replay(Action a)
    {
        bool was = Replaying;
        Replaying = true;
        try { a(); }
        catch (Exception e) { Debug.LogWarning("[NetWorld] Replay: " + e); }
        finally { Replaying = was; }
    }

    private void OnMessage(ulong sender, FastBufferReader r)
    {
        r.ReadValueSafe(out byte b);
        var op = (Op)b;
        bool host = NM.IsServer;
        // Hợp đồng host vừa chốt: nhận ngay cả khi chưa đánh ID (sắp chuyển scene)
        if (!host && op == Op.Contract)
        {
            r.ReadValueSafe(out int seed);
            r.ReadValueSafe(out float diff);
            r.ReadValueSafe(out int level);
            GameSession.ApplyNetLevel(Mathf.Max(1, level));
            NetSession.ApplyHouseFromHost(seed, diff);
            DriveCutscene.Begin(seed, diff, NetSession.LevelSceneName); // phim xe chạy tới căn nhà trong lúc nạp
            return;
        }
        if (!WorldRegistry.Ready) return; // nhà chưa sinh xong: ảnh chụp trạng thái sẽ bù lại
        if (!host && op != Op.Snapshot && !snapshotReceived && clientHelloSent) return;
        try
        {
            if (host) { HandlingRequest = true; try { HostReceive(sender, op, ref r); } finally { HandlingRequest = false; } }
            else Replay(ClientReceive(op, r));
        }
        catch (Exception e) { Debug.LogWarning($"[NetWorld] {op} từ {sender}: {e.Message}"); }
    }

    // ================================================================ API cho gameplay (tĩnh)

    public static int ItemId(GameObject obj)
    {
        if (obj == null || !obj.TryGetComponent(out PickableItem p)) return -1;
        return WorldRegistry.IdOf(p);
    }

    // ---------- Đóng đinh / đập

    public static void HitNail(NailPoint nail)
    {
        int id = WorldRegistry.IdOf(nail);
        if (!Active || Replaying || id < 0) { nail.Hit(); return; }
        if (IsHost)
        {
            nail.Hit();
            using var w = Begin(Op.NailHit);
            w.WriteValueSafe(id);
            Instance.ToClients(w);
        }
        else
        {
            using var w = Begin(Op.NailHit);
            w.WriteValueSafe(id);
            ToHost(w);
        }
    }

    public static void Damage(IDamageable target, float amount, Vector3 point, Vector3 dir)
    {
        var c = target as Component;
        if (!Active || Replaying || c == null || !WorldRegistry.TryKindOf(c, out WorldRegistry.Kind kind))
        {
            target.TakeDamage(amount, point, dir);
            return;
        }
        int id = WorldRegistry.IdOf(c);
        using var w = Begin(Op.Damage);
        w.WriteValueSafe((byte)kind);
        w.WriteValueSafe(id);
        w.WriteValueSafe(amount);
        w.WriteValueSafe(point);
        w.WriteValueSafe(dir);
        if (IsHost)
        {
            target.TakeDamage(amount, point, dir);
            Instance.ToClients(w);
        }
        else ToHost(w);
    }

    // ---------- Lau

    public static void Clean(Dirt d, float amount)
    {
        if (d == null) return;
        int id = WorldRegistry.IdOf(d);
        if (!Active || Replaying || id < 0) { d.Clean(amount); return; }
        if (IsHost)
        {
            d.Clean(amount);
            Instance.dirtOut[id] = d.Dirtiness;
        }
        else
        {
            d.PredictClean(amount);
            Instance.cleanOut.TryGetValue(id, out float acc);
            Instance.cleanOut[id] = acc + amount;
        }
    }

    // ---------- Lắp kính / tấm tường

    public static void RequestRepair(Repairable rep, PickableItem item)
    {
        int rid = WorldRegistry.IdOf(rep), iid = WorldRegistry.IdOf(item);
        if (rid < 0 || iid < 0) return;
        if (IsHost) Instance.HostRepair(rid, iid);
        else
        {
            using var w = Begin(Op.Repair);
            w.WriteValueSafe(rid);
            w.WriteValueSafe(iid);
            ToHost(w);
        }
    }

    public static void RequestPlace(WallSlot slot, PickableItem item)
    {
        int sid = WorldRegistry.IdOf(slot), iid = WorldRegistry.IdOf(item);
        if (sid < 0 || iid < 0) return;
        if (IsHost) Instance.HostPlace(sid, iid);
        else
        {
            using var w = Begin(Op.Place);
            w.WriteValueSafe(sid);
            w.WriteValueSafe(iid);
            ToHost(w);
        }
    }

    public static void OnBrokenAgain(Repairable rep)
    {
        if (!Active || Replaying || !IsHost) return;
        int id = WorldRegistry.IdOf(rep);
        if (id < 0) return;
        using var w = Begin(Op.BreakAgain);
        w.WriteValueSafe(id);
        Instance.ToClients(w);
    }

    // ---------- Việc vặt (bóng đèn, ván sàn, rác, sơn)

    /// <summary>Tiến 1 bước việc vặt. consume = món đồ bị tiêu hao (bóng đèn, túi rác) hoặc null.</summary>
    public static void ChoreStep(ChoreTask chore, PickableItem consume)
    {
        if (chore == null || Replaying) return; // đang phát lại từ host: host sẽ gửi State tuyệt đối
        int id = WorldRegistry.IdOf(chore);
        if (!Active || id < 0)
        {
            if (consume != null)
            {
                PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
                if (pi != null && pi.HeldObject == consume.gameObject) pi.ConsumeHeld();
                else
                {
                    consume.gameObject.SetActive(false);
                    Destroy(consume.gameObject);
                }
            }
            chore.ApplyState(chore.State + 1);
            return;
        }
        int iid = consume != null ? WorldRegistry.IdOf(consume) : -1;
        if (IsHost) Instance.HostChore(id, iid);
        else
        {
            using var w = Begin(Op.ChoreReq);
            w.WriteValueSafe(id);
            w.WriteValueSafe(iid);
            ToHost(w);
        }
    }

    // ---------- Cửa

    public static void DoorTick(DragDoor door)
    {
        if (!Active || Replaying) return;
        int id = WorldRegistry.IdOf(door);
        if (id < 0) return;
        bool moving = door.IsGrabbed || door.Velocity != 0f;
        Instance.doorSent.TryGetValue(door, out var last);
        bool changed = Mathf.Abs(Mathf.DeltaAngle(last.angle, door.Angle)) > 0.25f;
        if (!changed) return;
        if (moving && Time.time - last.time < 1f / 15f) return; // ~15 lần / giây khi đang chuyển động; lúc dừng gửi ngay góc cuối
        Instance.doorSent[door] = (door.Angle, Time.time);
        using var w = Begin(Op.Door);
        w.WriteValueSafe(id);
        w.WriteValueSafe(door.Angle);
        if (IsHost) Instance.ToClients(w);
        else ToHost(w);
    }

    // ---------- Điện

    public static void RequestSwitch(RoomModule room)
    {
        if (!Active || Replaying || !IsClient || Instance.level == null) return;
        int idx = IndexIn(Instance.level.Rooms, room);
        if (idx < 0) return;
        using var w = Begin(Op.SwitchReq);
        w.WriteValueSafe(idx);
        ToHost(w);
    }

    public static void RequestRestorePower()
    {
        if (!Active || Replaying || !IsClient) return;
        using var w = Begin(Op.RestoreReq);
        ToHost(w);
    }

    public static void OnFlicker(FlickerLight f, float duration)
    {
        if (!Active || Replaying || !IsHost || PowerSystem.Instance == null) return;
        int idx = PowerSystem.Instance.IndexOfLight(f.LightComponent);
        if (idx < 0) return;
        using var w = Begin(Op.Flicker);
        w.WriteValueSafe(idx);
        w.WriteValueSafe(duration);
        Instance.ToClients(w, NoHolder, NetworkDelivery.Unreliable);
    }

    public static void OnBulbBroken(FlickerLight f)
    {
        if (!Active || Replaying || !IsHost || PowerSystem.Instance == null) return;
        int idx = PowerSystem.Instance.IndexOfLight(f.LightComponent);
        if (idx < 0) return;
        using var w = Begin(Op.Bulb);
        w.WriteValueSafe(idx);
        Instance.ToClients(w);
    }

    // ---------- Pin

    public static void BatteryTaken(BatteryPickup b)
    {
        if (!Active || Replaying) return;
        int id = WorldRegistry.IdOf(b);
        if (id < 0) return;
        using var w = Begin(Op.Battery);
        w.WriteValueSafe(id);
        if (IsHost) Instance.ToClients(w);
        else ToHost(w);
    }

    // ---------- Ngăn kéo / tủ

    /// <summary>Vừa mở / đóng ngăn kéo ở máy này: báo cả phòng (host chuyển tiếp).</summary>
    public static void StorageToggled(StorageCompartment s)
    {
        if (!Active || Replaying || s == null) return;
        int id = WorldRegistry.IdOf(s);
        if (id < 0) return;
        using var w = Begin(Op.Storage);
        w.WriteValueSafe(id);
        w.WriteValueSafe(s.IsOpen);
        if (IsHost) Instance.ToClients(w);
        else ToHost(w);
    }

    // ---------- Đồ nhặt được

    public static void RequestPickup(PickableItem item)
    {
        int id = WorldRegistry.IdOf(item);
        if (id < 0)
        {
            // Món không có trong danh sách (hiếm): nhặt như chơi đơn
            PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
            if (pi != null) pi.GrantPickup(item);
            return;
        }
        if (IsHost) Instance.HostPick(id, LocalClientId);
        else
        {
            using var w = Begin(Op.PickReq);
            w.WriteValueSafe(id);
            ToHost(w);
        }
    }

    /// <summary>Vừa thả / ném khỏi tay mình.</summary>
    public static void OnLocalRelease(GameObject obj, Rigidbody rb, Vector3 throwVel)
    {
        if (!Active || obj == null) return;
        int id = ItemId(obj);
        if (id < 0) return;
        Vector3 vel = (rb != null ? rb.linearVelocity : Vector3.zero) + throwVel;
        Vector3 ang = rb != null ? rb.angularVelocity : Vector3.zero;
        Instance.holders.Remove(id);
        using var w = Begin(Op.Drop);
        w.WriteValueSafe(id);
        w.WriteValueSafe(obj.transform.position);
        w.WriteValueSafe(obj.transform.rotation);
        w.WriteValueSafe(vel);
        w.WriteValueSafe(ang);
        if (IsHost)
        {
            Instance.lastPose.Remove(id); // gửi tư thế mới ngay nhịp tới
            Instance.ToClients(w);
        }
        else
        {
            if (obj.TryGetComponent(out NetItemFollower f)) { f.Suspended = false; f.BeginLocalSim(); }
            ToHost(w);
        }
    }

    public static void OnHostItemDestroyed(int id)
    {
        if (!Active || !IsHost || Instance == null) return;
        Instance.holders.Remove(id);
        using var w = Begin(Op.ItemGone);
        w.WriteValueSafe(id);
        Instance.ToClients(w);
    }

    /// <summary>Capsule của một người chơi biến mất (rời phòng): đồ họ cầm rơi xuống.</summary>
    public static void OnAvatarGone(ulong clientId)
    {
        if (Instance == null || !Active) return;
        var dropped = new List<int>();
        foreach (var kv in Instance.holders) if (kv.Value == clientId) dropped.Add(kv.Key);
        foreach (int id in dropped)
        {
            Instance.holders.Remove(id);
            PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
            if (item == null) continue;
            Instance.DetachFromAvatar(item);
            if (IsHost)
            {
                Instance.MakeHostPhysical(item, item.transform.position, item.transform.rotation, Vector3.zero, Vector3.zero);
                Instance.lastPose.Remove(id);
            }
        }
    }

    // ---------- Cửa hàng + đồ chống quái

    /// <summary>Client: xin host mua món 'index' (tiền chung của đội, host kiểm tra).</summary>
    public static void RequestBuy(int index)
    {
        if (!IsClient) return;
        using var w = Begin(Op.ShopBuy);
        w.WriteValueSafe(index);
        ToHost(w);
    }

    /// <summary>Client: quái chỉ chạy ở host -> nhờ host xua quái quanh điểm này.</summary>
    public static void RequestRepel(Vector3 pos, float radius, float duration, MonsterBase.RepelKind kind, bool needSight, Vector3 dir, float cone)
    {
        if (!IsClient) return;
        using var w = Begin(Op.Repel);
        w.WriteValueSafe(pos);
        w.WriteValueSafe(radius);
        w.WriteValueSafe(duration);
        w.WriteValueSafe((byte)kind);
        w.WriteValueSafe(needSight);
        w.WriteValueSafe(dir);
        w.WriteValueSafe(cone);
        ToHost(w);
    }

    public const byte UseArm = 0, UseConsume = 1;

    /// <summary>Client: món đồ vừa được ném (kích nổ) hoặc dùng hết - host xử lý (host giữ vật lý + quyền huỷ đồ).</summary>
    public static bool RequestItemUse(GameObject obj, byte action)
    {
        if (!IsClient || obj == null) return false;
        int id = ItemId(obj);
        if (id < 0) return false;
        using var w = Begin(Op.ItemUse);
        w.WriteValueSafe(id);
        w.WriteValueSafe(action);
        ToHost(w);
        return true;
    }

    /// <summary>Hiệu ứng đồ chống quái cho cả phòng (máy gọi đã tự phát; host chuyển tiếp).</summary>
    public static void ShareItemFx(ShopFx.Kind kind, Vector3 pos)
    {
        if (!Online || Instance == null || Replaying) return;
        using var w = Begin(Op.ItemFx);
        w.WriteValueSafe((byte)kind);
        w.WriteValueSafe(pos);
        if (IsHost) Instance.ToClients(w);
        else ToHost(w);
    }

    // ---------- Thắng

    // ---------- Xe tải (phòng chờ)

    /// <summary>Host: gửi bảng hợp đồng (đang chọn cái nào) cho mọi client.</summary>
    public static void BroadcastLobbyState()
    {
        if (!Active || !IsHost || LobbyDirector.Instance == null) return;
        using var w = Begin(Op.LobbyState);
        LobbyDirector.Instance.WriteNet(w);
        Instance.ToClients(w);
    }

    private void SendLobbyState(ulong client)
    {
        using var w = Begin(Op.LobbyState);
        LobbyDirector.Instance.WriteNet(w);
        NM.CustomMessagingManager.SendNamedMessage(Msg, client, w);
    }

    // ---------- Tiếng do người chơi gây ra (NetSfx) + radio xe tải

    /// <summary>Gửi 1 tiếng cho các máy khác. Client -> host (host phát + chuyển tiếp); host -> mọi client. Tiếng mất gói thì thôi (Unreliable).</summary>
    public static void SendSfx(string folder, string proc, Vector3 pos, float vol, float dist, float pitch, float spatial)
    {
        if (!Active || string.IsNullOrEmpty(folder)) return;
        using var w = Begin(Op.Sfx, 96);
        WriteSfx(w, folder, proc, pos, vol, dist, pitch, spatial);
        if (IsHost) Instance.ToClients(w, NoHolder, NetworkDelivery.Unreliable);
        else ToHost(w, NetworkDelivery.Unreliable);
    }

    private static void WriteSfx(FastBufferWriter w, string folder, string proc, Vector3 pos, float vol, float dist, float pitch, float spatial)
    {
        w.WriteValueSafe(folder);
        w.WriteValueSafe(proc ?? "");
        w.WriteValueSafe(pos);
        w.WriteValueSafe(vol);
        w.WriteValueSafe(dist);
        w.WriteValueSafe(pitch);
        w.WriteValueSafe(spatial);
    }

    private static void ReadSfx(ref FastBufferReader r, out string folder, out string proc, out Vector3 pos, out float vol, out float dist, out float pitch, out float spatial)
    {
        r.ReadValueSafe(out folder);
        r.ReadValueSafe(out proc);
        r.ReadValueSafe(out pos);
        r.ReadValueSafe(out vol);
        r.ReadValueSafe(out dist);
        r.ReadValueSafe(out pitch);
        r.ReadValueSafe(out spatial);
        if (proc.Length == 0) proc = null;
    }

    /// <summary>Client bấm radio (0 = phát / tạm dừng, 1 = bài sau, -1 = bài trước): nhờ host làm.</summary>
    public static void RequestRadio(int action)
    {
        if (!IsClient) return;
        using var w = Begin(Op.RadioReq);
        w.WriteValueSafe(action);
        ToHost(w);
    }

    /// <summary>Host: trạng thái radio (bài, tạm dừng, đang ở giây thứ mấy) cho 1 client hoặc mọi client.</summary>
    public static void SendRadioState(int index, bool paused, float time, ulong toClient = NoHolder)
    {
        if (!Active || !IsHost) return;
        using var w = Begin(Op.RadioState);
        w.WriteValueSafe(index);
        w.WriteValueSafe(paused);
        w.WriteValueSafe(time);
        if (toClient == NoHolder) Instance.ToClients(w);
        else NM.CustomMessagingManager.SendNamedMessage(Msg, toClient, w);
    }

    /// <summary>Host: đồng hồ ca làm (còn bao nhiêu giây, giai đoạn, số phòng đã tắt đèn) cho mọi client hoặc 1 client.</summary>
    public static void SendClock(float remaining, byte phase, int dimmed, ulong toClient = NoHolder)
    {
        if (!Active || !IsHost) return;
        using var w = Begin(Op.Clock);
        w.WriteValueSafe(remaining);
        w.WriteValueSafe(phase);
        w.WriteValueSafe(dimmed);
        if (toClient == NoHolder) Instance.ToClients(w);
        else NM.CustomMessagingManager.SendNamedMessage(Msg, toClient, w);
    }

    /// <summary>Host: quái giật cửa cái tủ client này đang trốn -> client tự bước ra.</summary>
    public static void SendUnhide(ulong client)
    {
        if (!Active || !IsHost) return;
        using var w = Begin(Op.Unhide);
        NM.CustomMessagingManager.SendNamedMessage(Msg, client, w);
    }

    public static void RequestLobbySelect(int index)
    {
        if (!IsClient) return;
        using var w = Begin(Op.LobbySelect);
        w.WriteValueSafe(index);
        ToHost(w);
    }

    /// <summary>Host: hợp đồng đã chốt -> mọi client biết căn nhà trước khi chuyển scene.</summary>
    public static void BroadcastContract(int seed, float difficulty, int level)
    {
        if (!IsHost || Instance == null || NM == null) return;
        using var w = Begin(Op.Contract);
        w.WriteValueSafe(seed);
        w.WriteValueSafe(difficulty);
        w.WriteValueSafe(level); // cấp đội: mọi máy mở cùng loại việc -> cùng căn nhà
        // Gửi cho MỌI client đang kết nối (kể cả người chưa sẵn sàng)
        Instance.sendList.Clear();
        foreach (ulong id in NM.ConnectedClientsIds) if (id != NM.LocalClientId) Instance.sendList.Add(id);
        if (Instance.sendList.Count > 0) NM.CustomMessagingManager.SendNamedMessage(Msg, Instance.sendList, w);
    }

    public static void RequestWin()
    {
        if (IsHost) Instance.HostWin();
        else
        {
            using var w = Begin(Op.WinReq);
            ToHost(w);
        }
    }

    // ---------- Tiếng ồn / máu / bùn

    public static void ForwardNoise(Vector3 pos, float radius, NoiseType type)
    {
        if (!Active || Replaying || !IsClient) return;
        using var w = Begin(Op.Noise);
        w.WriteValueSafe(pos);
        w.WriteValueSafe(radius);
        w.WriteValueSafe((byte)type);
        ToHost(w, NetworkDelivery.Unreliable);
    }

    public static void ShareBlood(Vector3 floor, bool big)
    {
        if (!Active || Replaying) return;
        using var w = Begin(Op.Blood);
        w.WriteValueSafe(floor);
        w.WriteValueSafe(big);
        w.WriteValueSafe(LocalClientId);
        if (IsHost) Instance.ToClients(w);
        else ToHost(w);
    }

    public static void OnRuntimeDirt(GameObject dirt, Vector3 position, Transform parent)
    {
        if (!Active || Replaying || !IsHost || dirt == null || !dirt.TryGetComponent(out Dirt d)) return;
        int id = Instance.nextRuntimeId++;
        WorldRegistry.Register(WorldRegistry.Kind.Dirt, id, d);
        int room = Instance.RoomIndex(parent);
        Instance.runtimeDirts.Add((id, position, room));
        using var w = Begin(Op.SpawnDirt);
        w.WriteValueSafe(id);
        w.WriteValueSafe(position);
        w.WriteValueSafe(room);
        Instance.ToClients(w);
    }

    private static int IndexIn(IReadOnlyList<RoomModule> rooms, RoomModule room)
    {
        for (int i = 0; i < rooms.Count; i++) if (rooms[i] == room) return i;
        return -1;
    }

    private int RoomIndex(Transform t)
    {
        if (level == null || t == null) return -1;
        RoomModule r = t.GetComponentInParent<RoomModule>();
        return r != null ? IndexIn(level.Rooms, r) : -1;
    }

    // ================================================================ HOST

    private void HostReceive(ulong sender, Op op, ref FastBufferReader r)
    {
        switch (op)
        {
            case Op.Hello:
                SendSnapshot(sender);
                if (LobbyDirector.Instance != null) SendLobbyState(sender);
                LobbyRadio.Instance?.SendStateTo(sender);
                HouseClock.Instance?.SendTo(sender);
                readyClients.Add(sender);
                break;

            case Op.NailHit:
            {
                r.ReadValueSafe(out int id);
                NailPoint nail = WorldRegistry.Get<NailPoint>(WorldRegistry.Kind.Nail, id);
                if (nail == null || nail.IsDriven) break;
                nail.Hit();
                using var w = Begin(Op.NailHit);
                w.WriteValueSafe(id);
                ToClients(w);
                break;
            }

            case Op.Damage:
            {
                r.ReadValueSafe(out byte k);
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out float amount);
                r.ReadValueSafe(out Vector3 point);
                r.ReadValueSafe(out Vector3 dir);
                if (!(WorldRegistry.Get<Component>((WorldRegistry.Kind)k, id) is IDamageable d)) break;
                d.TakeDamage(amount, point, dir);
                using var w = Begin(Op.Damage);
                w.WriteValueSafe(k);
                w.WriteValueSafe(id);
                w.WriteValueSafe(amount);
                w.WriteValueSafe(point);
                w.WriteValueSafe(dir);
                ToClients(w);
                break;
            }

            case Op.Clean:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out float amount);
                Dirt dirt = WorldRegistry.Get<Dirt>(WorldRegistry.Kind.Dirt, id);
                if (dirt == null) { dirtOut[id] = 0f; break; } // đã sạch: nhắc lại cho client
                dirt.Clean(amount);
                dirtOut[id] = dirt.Dirtiness;
                break;
            }

            case Op.Repair:
            {
                r.ReadValueSafe(out int rid);
                r.ReadValueSafe(out int iid);
                HostRepair(rid, iid);
                break;
            }

            case Op.Place:
            {
                r.ReadValueSafe(out int sid);
                r.ReadValueSafe(out int iid);
                HostPlace(sid, iid);
                break;
            }

            case Op.Door:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out float angle);
                DragDoor door = WorldRegistry.Get<DragDoor>(WorldRegistry.Kind.Door, id);
                if (door == null) break;
                door.ApplyNetAngle(angle);
                doorSent[door] = (angle, Time.time);
                using var w = Begin(Op.Door);
                w.WriteValueSafe(id);
                w.WriteValueSafe(angle);
                ToClients(w, sender);
                break;
            }

            case Op.SwitchReq:
            {
                r.ReadValueSafe(out int idx);
                if (level != null && idx >= 0 && idx < level.Rooms.Count && PowerSystem.Instance != null)
                    PowerSystem.Instance.ToggleSwitch(level.Rooms[idx]);
                powerDirty = true; // kể cả không đổi: gửi lại để client bỏ phần đoán sai
                break;
            }

            case Op.RestoreReq:
                if (PowerSystem.Instance != null && PowerSystem.Instance.NeedsReset) PowerSystem.Instance.RestorePower();
                powerDirty = true;
                break;

            case Op.Battery:
            {
                r.ReadValueSafe(out int id);
                BatteryPickup b = WorldRegistry.Get<BatteryPickup>(WorldRegistry.Kind.Battery, id);
                if (b != null) Destroy(b.gameObject);
                using var w = Begin(Op.Battery);
                w.WriteValueSafe(id);
                ToClients(w, sender);
                break;
            }

            case Op.PickReq:
            {
                r.ReadValueSafe(out int id);
                HostPick(id, sender);
                break;
            }

            case Op.Drop:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out Vector3 pos);
                r.ReadValueSafe(out Quaternion rot);
                r.ReadValueSafe(out Vector3 vel);
                r.ReadValueSafe(out Vector3 ang);
                if (!holders.TryGetValue(id, out ulong h) || h != sender) break; // không phải người đang cầm
                holders.Remove(id);
                PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
                if (item == null) break;
                DetachFromAvatar(item);
                MakeHostPhysical(item, pos, rot, vel, ang);
                if (item.TryGetComponent(out StunThrowable stun)) stun.MarkThrown(sender);
                lastPose.Remove(id);
                using var w = Begin(Op.Drop);
                w.WriteValueSafe(id);
                w.WriteValueSafe(pos);
                w.WriteValueSafe(rot);
                w.WriteValueSafe(vel);
                w.WriteValueSafe(ang);
                ToClients(w, sender);
                break;
            }

            case Op.ChoreReq:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out int iid);
                HostChore(id, iid);
                break;
            }

            case Op.Storage:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out bool open);
                WorldRegistry.Get<StorageCompartment>(WorldRegistry.Kind.Storage, id)?.SetOpen(open);
                using var w = Begin(Op.Storage);
                w.WriteValueSafe(id);
                w.WriteValueSafe(open);
                ToClients(w, sender);
                break;
            }

            case Op.ShopBuy:
            {
                r.ReadValueSafe(out int idx);
                NetPlayerAvatar buyer = NetPlayerAvatar.ForClient(sender);
                ShopService.HostBuy(idx, buyer != null ? buyer.PlayerName : "Someone");
                break;
            }

            case Op.Repel:
            {
                r.ReadValueSafe(out Vector3 pos);
                r.ReadValueSafe(out float radius);
                r.ReadValueSafe(out float duration);
                r.ReadValueSafe(out byte kind);
                r.ReadValueSafe(out bool sight);
                r.ReadValueSafe(out Vector3 dir);
                r.ReadValueSafe(out float cone);
                MonsterBase.RepelArea(pos, radius, duration, (MonsterBase.RepelKind)kind, sight, dir, cone);
                break;
            }

            case Op.ItemUse:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out byte action);
                PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
                if (item == null) break;
                if (action == UseArm) { if (item.TryGetComponent(out IArmable arm)) arm.Arm(sender); }
                else if (action == UseConsume) { holders.Remove(id); Destroy(item.gameObject); } // NetItemTag báo ItemGone cho mọi người
                break;
            }

            case Op.ItemFx:
            {
                r.ReadValueSafe(out byte kind);
                r.ReadValueSafe(out Vector3 pos);
                ShopFx.Play((ShopFx.Kind)kind, pos);
                using var w = Begin(Op.ItemFx);
                w.WriteValueSafe(kind);
                w.WriteValueSafe(pos);
                ToClients(w, sender);
                break;
            }

            case Op.Sfx:
            {
                ReadSfx(ref r, out string folder, out string proc, out Vector3 pos, out float vol, out float dist, out float pitch, out float spatial);
                NetSfx.FromNet(folder, proc, pos, vol, dist, pitch, spatial);
                using var w = Begin(Op.Sfx, 96);
                WriteSfx(w, folder, proc, pos, vol, dist, pitch, spatial);
                ToClients(w, sender, NetworkDelivery.Unreliable);
                break;
            }

            case Op.RadioReq:
            {
                r.ReadValueSafe(out int action);
                LobbyRadio.Instance?.HostAction(action);
                break;
            }

            case Op.LobbySelect:
            {
                r.ReadValueSafe(out int idx);
                LobbyDirector.Instance?.Select(idx); // host áp dụng rồi phát lại cho mọi người
                break;
            }

            case Op.WinReq:
                HostWin();
                break;

            case Op.Noise:
            {
                r.ReadValueSafe(out Vector3 pos);
                r.ReadValueSafe(out float radius);
                r.ReadValueSafe(out byte type);
                NetPlayerAvatar a = NetPlayerAvatar.ForClient(sender);
                Replay(() => NoiseSystem.Emit(pos, radius, (NoiseType)type, a != null ? a.gameObject : null));
                break;
            }

            case Op.Blood:
            {
                r.ReadValueSafe(out Vector3 floor);
                r.ReadValueSafe(out bool big);
                r.ReadValueSafe(out ulong _);
                BloodTrail.AddRemoteDrop(floor, big, sender, true);
                using var w = Begin(Op.Blood);
                w.WriteValueSafe(floor);
                w.WriteValueSafe(big);
                w.WriteValueSafe(sender);
                ToClients(w, sender);
                break;
            }
        }
    }

    private void HostRepair(int rid, int iid)
    {
        Repairable rep = WorldRegistry.Get<Repairable>(WorldRegistry.Kind.Repairable, rid);
        if (rep == null || rep.IsRepaired || rep.IsBoarded) return;
        if (WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, iid) == null) return;
        ConsumeItem(iid);
        rep.ApplyRepair();
        using var w = Begin(Op.Repair);
        w.WriteValueSafe(rid);
        w.WriteValueSafe(iid);
        ToClients(w);
    }

    private void HostPlace(int sid, int iid)
    {
        WallSlot slot = WorldRegistry.Get<WallSlot>(WorldRegistry.Kind.Slot, sid);
        PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, iid);
        if (slot == null || item == null || !slot.CanAccept(item)) return;
        ApplyPlace(slot, sid, iid);
        using var w = Begin(Op.Place);
        w.WriteValueSafe(sid);
        w.WriteValueSafe(iid);
        ToClients(w);
    }

    private void HostChore(int id, int iid)
    {
        ChoreTask chore = WorldRegistry.Get<ChoreTask>(WorldRegistry.Kind.Chore, id);
        if (chore == null || chore.IsDone) return;
        PickableItem item = iid >= 0 ? WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, iid) : null;
        if (iid >= 0 && (item == null || !item.gameObject.activeInHierarchy && !holders.ContainsKey(iid))) return; // đã bị dùng / mất
        if (!chore.HostCanAdvance(item)) return;
        if (iid >= 0)
        {
            ConsumeItem(iid);
            if (item != null) item.gameObject.SetActive(false); // Destroy chạy cuối khung: chặn bị tính 2 lần
        }
        chore.ApplyState(chore.State + 1);
        using var w = Begin(Op.ChoreState);
        w.WriteValueSafe(id);
        w.WriteValueSafe(chore.State);
        w.WriteValueSafe(iid);
        ToClients(w);
    }

    private void HostPick(int id, ulong client)
    {
        PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
        if (item == null || holders.ContainsKey(id) || slotItems.ContainsValue(id)) return; // người khác đang cầm / đã lắp
        holders[id] = client;
        ApplyHeld(id, client);
        using var w = Begin(Op.Held);
        w.WriteValueSafe(id);
        w.WriteValueSafe(client);
        ToClients(w);
    }

    private void HostWin()
    {
        GameFlow flow = FindFirstObjectByType<GameFlow>();
        if (flow == null || !flow.CanLeave) return;
        using (var w = Begin(Op.Win)) ToClients(w);
        flow.Win();
    }

    private void HostTick()
    {
        float dt = Time.unscaledDeltaTime;

        // Độ bẩn còn lại (10 lần / giây)
        dirtTimer -= dt;
        if (dirtTimer <= 0f && dirtOut.Count > 0)
        {
            dirtTimer = 0.1f;
            using var w = Begin(Op.DirtState, 16 + dirtOut.Count * 8);
            w.WriteValueSafe(dirtOut.Count);
            foreach (var kv in dirtOut)
            {
                w.WriteValueSafe(kv.Key);
                w.WriteValueSafe(kv.Value);
            }
            dirtOut.Clear();
            ToClients(w);
        }

        // Trạng thái điện
        if (powerDirty && PowerSystem.Instance != null)
        {
            powerDirty = false;
            using var w = Begin(Op.Power, 256);
            WritePower(w);
            ToClients(w);
        }

        // Tư thế đồ nằm tự do đang chuyển động (10 lần / giây)
        poseTimer -= dt;
        if (poseTimer > 0f) return;
        poseTimer = 0.1f;
        var moved = new List<(int id, Vector3 p, Quaternion r)>();
        foreach (var kv in WorldRegistry.All(WorldRegistry.Kind.Item))
        {
            if (kv.Value == null || holders.ContainsKey(kv.Key) || slotItems.ContainsValue(kv.Key)) continue;
            Transform t = kv.Value.transform;
            if (lastPose.TryGetValue(kv.Key, out var last) &&
                (last.p - t.position).sqrMagnitude < 0.00004f && Quaternion.Angle(last.r, t.rotation) < 0.8f) continue;
            lastPose[kv.Key] = (t.position, t.rotation);
            moved.Add((kv.Key, t.position, t.rotation));
        }
        if (moved.Count == 0) return;
        using (var w = Begin(Op.Poses, 16 + moved.Count * 32))
        {
            w.WriteValueSafe(moved.Count);
            foreach (var m in moved)
            {
                w.WriteValueSafe(m.id);
                w.WriteValueSafe(m.p);
                w.WriteValueSafe(m.r);
            }
            ToClients(w);
        }
    }

    private void WritePower(FastBufferWriter w)
    {
        var flags = new List<byte>();
        var killed = new List<int>();
        var broken = new List<int>();
        PowerSystem.Instance.WriteState(flags, killed, broken, out bool on, out bool locked);
        w.WriteValueSafe(on);
        w.WriteValueSafe(locked);
        w.WriteValueSafe(flags.Count);
        foreach (byte f in flags) w.WriteValueSafe(f);
        w.WriteValueSafe(killed.Count);
        foreach (int i in killed) w.WriteValueSafe(i);
        w.WriteValueSafe(broken.Count);
        foreach (int i in broken) w.WriteValueSafe(i);
    }

    private static void ReadPower(FastBufferReader r)
    {
        r.ReadValueSafe(out bool on);
        r.ReadValueSafe(out bool locked);
        r.ReadValueSafe(out int nf);
        var flags = new List<byte>(nf);
        for (int i = 0; i < nf; i++) { r.ReadValueSafe(out byte f); flags.Add(f); }
        r.ReadValueSafe(out int nk);
        var killed = new List<int>(nk);
        for (int i = 0; i < nk; i++) { r.ReadValueSafe(out int k); killed.Add(k); }
        r.ReadValueSafe(out int nb);
        var broken = new List<int>(nb);
        for (int i = 0; i < nb; i++) { r.ReadValueSafe(out int k); broken.Add(k); }
        PowerSystem.Instance?.ReadState(flags, killed, broken, on, locked);
    }

    private void MakeHostPhysical(PickableItem item, Vector3 pos, Quaternion rot, Vector3 vel, Vector3 ang)
    {
        item.transform.SetParent(null, true);
        item.gameObject.SetActive(true);
        if (!item.TryGetComponent(out Rigidbody rb)) return;
        rb.isKinematic = false;
        rb.useGravity = true;
        rb.position = pos;
        rb.rotation = rot;
        item.transform.SetPositionAndRotation(pos, rot);
        rb.linearVelocity = vel;
        rb.angularVelocity = ang;
    }

    // ================================================================ CLIENT

    private Action ClientReceive(Op op, FastBufferReader r)
    {
        // Đọc hết dữ liệu NGAY (reader chỉ sống trong lời gọi), rồi trả về hành động để chạy trong Replay
        switch (op)
        {
            case Op.Snapshot:
                ReadSnapshot(r);
                snapshotReceived = true;
                return () => { };

            case Op.NailHit:
            {
                r.ReadValueSafe(out int id);
                return () => WorldRegistry.Get<NailPoint>(WorldRegistry.Kind.Nail, id)?.Hit();
            }

            case Op.Damage:
            {
                r.ReadValueSafe(out byte k);
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out float amount);
                r.ReadValueSafe(out Vector3 point);
                r.ReadValueSafe(out Vector3 dir);
                return () =>
                {
                    if (WorldRegistry.Get<Component>((WorldRegistry.Kind)k, id) is IDamageable d) d.TakeDamage(amount, point, dir);
                };
            }

            case Op.DirtState:
            {
                r.ReadValueSafe(out int n);
                var list = new List<(int, float)>(n);
                for (int i = 0; i < n; i++)
                {
                    r.ReadValueSafe(out int id);
                    r.ReadValueSafe(out float v);
                    list.Add((id, v));
                }
                return () =>
                {
                    foreach (var (id, v) in list)
                    {
                        Dirt d = WorldRegistry.Get<Dirt>(WorldRegistry.Kind.Dirt, id);
                        if (d == null) continue;
                        // Mình đang lau vết này: giữ phần đã đoán trước nếu sạch hơn
                        if (cleanOut.ContainsKey(id) && v > 0f && d.Dirtiness < v) continue;
                        d.SetDirtiness(v);
                    }
                };
            }

            case Op.Repair:
            {
                r.ReadValueSafe(out int rid);
                r.ReadValueSafe(out int iid);
                return () =>
                {
                    ConsumeItem(iid);
                    WorldRegistry.Get<Repairable>(WorldRegistry.Kind.Repairable, rid)?.ApplyRepair();
                };
            }

            case Op.Place:
            {
                r.ReadValueSafe(out int sid);
                r.ReadValueSafe(out int iid);
                return () =>
                {
                    WallSlot slot = WorldRegistry.Get<WallSlot>(WorldRegistry.Kind.Slot, sid);
                    if (slot != null) ApplyPlace(slot, sid, iid);
                };
            }

            case Op.Storage:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out bool open);
                return () => WorldRegistry.Get<StorageCompartment>(WorldRegistry.Kind.Storage, id)?.SetOpen(open);
            }

            case Op.ChoreState:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out int state);
                r.ReadValueSafe(out int iid);
                return () =>
                {
                    if (iid >= 0) ConsumeItem(iid);
                    WorldRegistry.Get<ChoreTask>(WorldRegistry.Kind.Chore, id)?.ApplyState(state);
                };
            }

            case Op.BreakAgain:
            {
                r.ReadValueSafe(out int id);
                return () => WorldRegistry.Get<Repairable>(WorldRegistry.Kind.Repairable, id)?.BreakAgain();
            }

            case Op.Door:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out float angle);
                return () =>
                {
                    DragDoor door = WorldRegistry.Get<DragDoor>(WorldRegistry.Kind.Door, id);
                    if (door == null) return;
                    door.ApplyNetAngle(angle);
                    doorSent[door] = (angle, Time.time);
                };
            }

            case Op.Power:
            {
                ReadPower(r);
                return () => { };
            }

            case Op.Flicker:
            {
                r.ReadValueSafe(out int idx);
                r.ReadValueSafe(out float dur);
                return () =>
                {
                    Light l = PowerSystem.Instance != null ? PowerSystem.Instance.LightAt(idx) : null;
                    if (l != null && l.TryGetComponent(out FlickerLight f) && f.isActiveAndEnabled) f.Flicker(dur);
                };
            }

            case Op.Bulb:
            {
                r.ReadValueSafe(out int idx);
                return () =>
                {
                    Light l = PowerSystem.Instance != null ? PowerSystem.Instance.LightAt(idx) : null;
                    if (l == null) return;
                    PowerSystem.Instance.BreakBulb(l);
                    if (l.TryGetComponent(out FlickerLight f)) f.ShatterEffects();
                };
            }

            case Op.Battery:
            {
                r.ReadValueSafe(out int id);
                return () =>
                {
                    BatteryPickup b = WorldRegistry.Get<BatteryPickup>(WorldRegistry.Kind.Battery, id);
                    if (b != null) Destroy(b.gameObject);
                };
            }

            case Op.Held:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out ulong client);
                return () =>
                {
                    holders[id] = client;
                    ApplyHeld(id, client);
                };
            }

            case Op.Drop:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out Vector3 pos);
                r.ReadValueSafe(out Quaternion rot);
                r.ReadValueSafe(out Vector3 _);
                r.ReadValueSafe(out Vector3 _);
                return () =>
                {
                    holders.Remove(id);
                    PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
                    if (item == null) return;
                    DetachFromAvatar(item);
                    Follower(item).SetTarget(pos, rot, true);
                };
            }

            case Op.Poses:
            {
                r.ReadValueSafe(out int n);
                var list = new List<(int, Vector3, Quaternion)>(n);
                for (int i = 0; i < n; i++)
                {
                    r.ReadValueSafe(out int id);
                    r.ReadValueSafe(out Vector3 p);
                    r.ReadValueSafe(out Quaternion q);
                    list.Add((id, p, q));
                }
                return () =>
                {
                    foreach (var (id, p, q) in list)
                    {
                        if (holders.ContainsKey(id)) continue;
                        PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
                        if (item != null && !HeldLocally(item.gameObject)) Follower(item).SetTarget(p, q, false);
                    }
                };
            }

            case Op.ItemGone:
            {
                r.ReadValueSafe(out int id);
                return () =>
                {
                    holders.Remove(id);
                    if (slotItems.ContainsValue(id)) return;
                    PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
                    if (item == null) return;
                    PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
                    if (pi != null) pi.RemoveFromInventory(item.gameObject);
                    Destroy(item.gameObject);
                };
            }

            case Op.SpawnDirt:
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out Vector3 pos);
                r.ReadValueSafe(out int room);
                return () => SpawnRuntimeDirt(id, pos, room, 1f);
            }

            case Op.ItemFx:
            {
                r.ReadValueSafe(out byte kind);
                r.ReadValueSafe(out Vector3 pos);
                return () => ShopFx.Play((ShopFx.Kind)kind, pos);
            }

            case Op.Sfx:
            {
                ReadSfx(ref r, out string folder, out string proc, out Vector3 pos, out float vol, out float dist, out float pitch, out float spatial);
                return () => NetSfx.FromNet(folder, proc, pos, vol, dist, pitch, spatial);
            }

            case Op.Clock:
            {
                r.ReadValueSafe(out float remaining);
                r.ReadValueSafe(out byte phase);
                r.ReadValueSafe(out int dimmed);
                return () => HouseClock.Instance?.ApplyNet(remaining, phase, dimmed);
            }

            case Op.Unhide:
                return () => PlayerHiding.Local?.ForceOut();

            case Op.RadioState:
            {
                r.ReadValueSafe(out int index);
                r.ReadValueSafe(out bool paused);
                r.ReadValueSafe(out float time);
                return () => LobbyRadio.Instance?.ApplyNet(index, paused, time);
            }

            case Op.LobbyState:
            {
                r.ReadValueSafe(out int selected);
                var seeds = new int[3];
                var diffs = new float[3];
                for (int i = 0; i < 3; i++)
                {
                    r.ReadValueSafe(out seeds[i]);
                    r.ReadValueSafe(out diffs[i]);
                }
                // Ví + kho của đội (cửa hàng)
                r.ReadValueSafe(out int wallet);
                r.ReadValueSafe(out int n);
                var counts = new int[n];
                for (int i = 0; i < n; i++) r.ReadValueSafe(out counts[i]);
                r.ReadValueSafe(out string lastBuy);
                return () =>
                {
                    CrewStore.ReadNet(wallet, counts);
                    ShopService.OnNetPurchase(lastBuy);
                    LobbyDirector.Instance?.ReadNet(selected, seeds, diffs);
                };
            }

            case Op.Win:
                return () => FindFirstObjectByType<GameFlow>()?.Win();

            case Op.Blood:
            {
                r.ReadValueSafe(out Vector3 floor);
                r.ReadValueSafe(out bool big);
                r.ReadValueSafe(out ulong owner);
                return () => BloodTrail.AddRemoteDrop(floor, big, owner, false);
            }
        }
        return () => { };
    }

    private void ClientTick()
    {
        cleanTimer -= Time.unscaledDeltaTime;
        if (cleanTimer > 0f || cleanOut.Count == 0) return;
        cleanTimer = 0.15f;
        foreach (var kv in cleanOut)
        {
            using var w = Begin(Op.Clean);
            w.WriteValueSafe(kv.Key);
            w.WriteValueSafe(kv.Value);
            ToHost(w);
        }
        cleanOut.Clear();
    }

    private void SpawnRuntimeDirt(int id, Vector3 pos, int room, float dirtiness)
    {
        if (WorldRegistry.Get<Dirt>(WorldRegistry.Kind.Dirt, id) != null) return;
        RenovationDirector rd = RenovationDirector.Instance;
        if (rd == null || level == null) return;
        Transform parent = room >= 0 && room < level.Rooms.Count ? level.Rooms[room].transform : null;
        GameObject go = rd.AddExtraDirt(pos, parent);
        if (go == null || !go.TryGetComponent(out Dirt d)) return;
        WorldRegistry.Register(WorldRegistry.Kind.Dirt, id, d);
        if (dirtiness < 1f) d.SetDirtiness(dirtiness);
    }

    // ================================================================ Đồ vật (chung)

    private static NetItemFollower Follower(PickableItem item) =>
        item.TryGetComponent(out NetItemFollower f) ? f : item.gameObject.AddComponent<NetItemFollower>();

    private static bool HeldLocally(GameObject obj)
    {
        PlayerInventory inv = FindFirstObjectByType<PlayerInventory>();
        if (inv == null) return false;
        for (int i = 0; i < inv.Count; i++) if (inv[i].obj == obj) return true;
        return false;
    }

    /// <summary>Món 'id' vừa thuộc về người chơi 'client'.</summary>
    private void ApplyHeld(int id, ulong client)
    {
        PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
        if (item == null) return;
        if (client == LocalClientId)
        {
            if (item.TryGetComponent(out NetItemFollower f)) f.Suspended = true;
            PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
            if (pi == null || !pi.GrantPickup(item))
            {
                // Không cầm được nữa (túi đầy): trả lại ngay
                if (item.TryGetComponent(out Rigidbody rb)) OnLocalRelease(item.gameObject, rb, Vector3.zero);
            }
            return;
        }
        AttachToAvatar(item, client);
    }

    private void AttachToAvatar(PickableItem item, ulong client)
    {
        if (item.TryGetComponent(out NetItemFollower f)) f.Suspended = true;
        if (item.TryGetComponent(out Rigidbody rb))
        {
            if (!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
        }
        foreach (Collider c in item.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        NetPlayerAvatar a = NetPlayerAvatar.ForClient(client);
        if (a != null)
        {
            a.AttachHeld(item); // đúng kiểu cầm theo loại đồ (búa trong tay, ván 2 tay, cây lau...)
        }
    }

    private void DetachFromAvatar(PickableItem item)
    {
        if (item.transform.parent != null && item.transform.parent.GetComponentInParent<NetPlayerAvatar>() != null)
            item.transform.SetParent(null, true);
        HorseAvatarRig.RestoreScale(item.transform);
        item.gameObject.SetActive(true);
        foreach (Collider c in item.GetComponentsInChildren<Collider>(true)) c.enabled = true;
        if (item.TryGetComponent(out NetItemFollower f)) f.Suspended = false;
    }

    /// <summary>Đồ trên tay capsule chỉ hiện khi đó là món đang chọn của người đó.</summary>
    private void UpdateHeldVisuals()
    {
        foreach (var kv in holders)
        {
            if (kv.Value == LocalClientId) continue;
            PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, kv.Key);
            if (item == null) continue;
            NetPlayerAvatar a = NetPlayerAvatar.ForClient(kv.Value);
            if (a == null) continue;
            if (!a.IsHolding(item.transform)) AttachToAvatar(item, kv.Value);
            bool show = a.HeldItemId == kv.Key && !a.IsHidden && !a.IsDead;
            if (item.gameObject.activeSelf != show) item.gameObject.SetActive(show);
        }
    }

    /// <summary>Huỷ món đồ đã dùng (lắp kính): gỡ khỏi túi nếu mình đang cầm.</summary>
    private void ConsumeItem(int id)
    {
        holders.Remove(id);
        PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, id);
        if (item == null) return;
        if (item.TryGetComponent(out NetItemTag tag)) tag.itemId = -1; // không báo "mất đồ" thêm lần nữa
        PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
        if (pi != null) pi.RemoveFromInventory(item.gameObject);
        DetachFromAvatar(item);
        Destroy(item.gameObject);
    }

    private void ApplyPlace(WallSlot slot, int sid, int iid)
    {
        PickableItem item = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, iid);
        if (item == null || slot.State != WallSlot.SlotState.Empty) return;
        holders.Remove(iid);
        slotItems[sid] = iid;
        GameObject obj = item.gameObject;
        PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
        if (pi != null) pi.RemoveFromInventory(obj);
        DetachFromAvatar(item);
        if (obj.TryGetComponent(out NetItemFollower f)) Destroy(f);
        if (obj.TryGetComponent(out NetItemTag tag)) tag.itemId = -1;
        slot.Place(obj);
    }

    // ================================================================ Ảnh chụp trạng thái (vào sau)

    private void SendSnapshot(ulong client)
    {
        using var w = Begin(Op.Snapshot, 4096);

        // Bùn sinh lúc chạy
        w.WriteValueSafe(runtimeDirts.Count);
        foreach (var d in runtimeDirts)
        {
            w.WriteValueSafe(d.id);
            w.WriteValueSafe(d.pos);
            w.WriteValueSafe(d.room);
        }

        WriteKind(w, WorldRegistry.Kind.Dirt, c => { var d = c as Dirt; w.WriteValueSafe(d != null ? d.Dirtiness : 0f); });
        WriteKind(w, WorldRegistry.Kind.Board, c => { var b = c as WindowBoard; w.WriteValueSafe(b == null || b.Removed); });
        WriteKind(w, WorldRegistry.Kind.Wall, c => { var b = c as BreakableWall; w.WriteValueSafe(b != null && !b.IsBroken ? b.Health : 0f); });
        WriteKind(w, WorldRegistry.Kind.Repairable, c => { var rp = c as Repairable; w.WriteValueSafe(rp != null && rp.IsRepaired); });

        w.WriteValueSafe(slotItems.Count);
        foreach (var kv in slotItems)
        {
            w.WriteValueSafe(kv.Key);
            w.WriteValueSafe(kv.Value);
        }

        WriteKind(w, WorldRegistry.Kind.Nail, c => { var n = c as NailPoint; w.WriteValueSafe(n != null ? n.Hits : 0); });
        WriteKind(w, WorldRegistry.Kind.Door, c => { var d = c as DragDoor; w.WriteValueSafe(d != null ? d.Angle : 0f); });
        WriteKind(w, WorldRegistry.Kind.Battery, c => w.WriteValueSafe(c != null));
        WriteKind(w, WorldRegistry.Kind.Item, c =>
        {
            int id = WorldRegistry.IdOf(c);
            bool alive = c != null;
            w.WriteValueSafe(alive);
            if (!alive) return;
            w.WriteValueSafe(holders.TryGetValue(id, out ulong h) ? h : NoHolder);
            w.WriteValueSafe(c.transform.position);
            w.WriteValueSafe(c.transform.rotation);
        });

        WriteKind(w, WorldRegistry.Kind.Chore, c => { var ch = c as ChoreTask; w.WriteValueSafe(ch != null ? ch.State : 0); });
        WriteKind(w, WorldRegistry.Kind.Storage, c => { var st = c as StorageCompartment; w.WriteValueSafe(st != null && st.IsOpen); });

        bool hasPower = PowerSystem.Instance != null;
        w.WriteValueSafe(hasPower);
        if (hasPower) WritePower(w);

        NM.CustomMessagingManager.SendNamedMessage(Msg, client, w, NetworkDelivery.ReliableFragmentedSequenced);
    }

    /// <summary>Ghi mọi ID tĩnh của một loại (kể cả vật đã bị huỷ = null).</summary>
    private static void WriteKind(FastBufferWriter w, WorldRegistry.Kind k, Action<Component> write)
    {
        int n = WorldRegistry.StaticCount(k);
        w.WriteValueSafe(n);
        for (int id = 0; id < n; id++)
        {
            Component c = WorldRegistry.Get<Component>(k, id);
            write(c);
        }
    }

    private void ReadSnapshot(FastBufferReader r)
    {
        bool was = Replaying;
        Replaying = true;
        try
        {
            r.ReadValueSafe(out int nr);
            for (int i = 0; i < nr; i++)
            {
                r.ReadValueSafe(out int id);
                r.ReadValueSafe(out Vector3 pos);
                r.ReadValueSafe(out int room);
                SpawnRuntimeDirt(id, pos, room, 1f);
            }

            ReadKind(r, WorldRegistry.Kind.Dirt, (id, c) =>
            {
                r.ReadValueSafe(out float v);
                if (c is Dirt d && v < 0.999f) d.SetDirtiness(v);
            });
            ReadKind(r, WorldRegistry.Kind.Board, (id, c) =>
            {
                r.ReadValueSafe(out bool removed);
                if (removed && c is WindowBoard b)
                    for (int i = 0; i < 12 && !b.Removed; i++) b.TakeDamage(1f, b.transform.position, -b.transform.forward);
            });
            ReadKind(r, WorldRegistry.Kind.Wall, (id, c) =>
            {
                r.ReadValueSafe(out float health);
                if (c is BreakableWall wall && health < wall.Health)
                    wall.TakeDamage(health <= 0f ? wall.MaxHealth * 2f : wall.Health - health, wall.transform.position, wall.transform.forward);
            });
            ReadKind(r, WorldRegistry.Kind.Repairable, (id, c) =>
            {
                r.ReadValueSafe(out bool repaired);
                if (repaired && c is Repairable rp) rp.ApplyRepair();
            });

            r.ReadValueSafe(out int ns);
            for (int i = 0; i < ns; i++)
            {
                r.ReadValueSafe(out int sid);
                r.ReadValueSafe(out int iid);
                WallSlot slot = WorldRegistry.Get<WallSlot>(WorldRegistry.Kind.Slot, sid);
                if (slot != null) ApplyPlace(slot, sid, iid);
            }

            ReadKind(r, WorldRegistry.Kind.Nail, (id, c) =>
            {
                r.ReadValueSafe(out int hits);
                if (c is NailPoint n) for (int i = n.Hits; i < hits && !n.IsDriven; i++) n.Hit();
            });
            ReadKind(r, WorldRegistry.Kind.Door, (id, c) =>
            {
                r.ReadValueSafe(out float angle);
                if (c is DragDoor d) d.ApplyNetAngle(angle);
            });
            ReadKind(r, WorldRegistry.Kind.Battery, (id, c) =>
            {
                r.ReadValueSafe(out bool exists);
                if (!exists && c != null) Destroy(c.gameObject);
            });
            ReadKind(r, WorldRegistry.Kind.Item, (id, c) =>
            {
                r.ReadValueSafe(out bool alive);
                if (!alive)
                {
                    if (c != null && !slotItems.ContainsValue(id)) Destroy(c.gameObject);
                    return;
                }
                r.ReadValueSafe(out ulong holder);
                r.ReadValueSafe(out Vector3 pos);
                r.ReadValueSafe(out Quaternion rot);
                if (!(c is PickableItem item)) return;
                if (holder != NoHolder)
                {
                    holders[id] = holder;
                    AttachToAvatar(item, holder);
                }
                else Follower(item).SetTarget(pos, rot, true);
            });

            ReadKind(r, WorldRegistry.Kind.Chore, (id, c) =>
            {
                r.ReadValueSafe(out int state);
                if (c is ChoreTask ch) ch.ApplyState(state);
            });
            ReadKind(r, WorldRegistry.Kind.Storage, (id, c) =>
            {
                r.ReadValueSafe(out bool open);
                if (open && c is StorageCompartment st) st.SetOpen(true, instant: true);
            });

            r.ReadValueSafe(out bool hasPower);
            if (hasPower) ReadPower(r);
        }
        finally { Replaying = was; }
    }

    private static void ReadKind(FastBufferReader r, WorldRegistry.Kind k, Action<int, Component> read)
    {
        r.ReadValueSafe(out int n);
        for (int id = 0; id < n; id++) read(id, WorldRegistry.Get<Component>(k, id));
    }
}
