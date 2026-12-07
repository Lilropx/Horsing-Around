using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Điện + đèn của căn nhà. Một đèn phòng chỉ sáng khi ĐỦ cả 4 điều kiện:
///   1. Nhà có điện (PowerOn)               - mất khi nhảy cầu dao / blackout đầu màn
///   2. Công tắc phòng đang bật             - người chơi bật/tắt bằng LightSwitch
///   3. Phòng không hỏng đèn                - LightingDirector chọn vài phòng tối hẳn
///   4. Đèn chưa bị quái phá (KillLight)    - quái sợ sáng phá dần
/// Reset cầu dao (FuseBox) -> có điện lại + đèn bị phá sáng lại + mở khoá công tắc.
/// Phòng hỏng đèn KHÔNG sửa được bằng cầu dao (tối hẳn cả màn).
/// </summary>
[DefaultExecutionOrder(-60)] // đăng ký sự kiện sinh nhà trước LightingDirector / RenovationDirector
public class PowerSystem : MonoBehaviour
{
    public enum SwitchResult { TurnedOn, TurnedOff, NoPower, Broken, Locked, DeadBulbs }

    private class RoomState
    {
        public RoomModule room;
        public bool switchOn = true;
        public bool broken;
        public readonly List<Light> lights = new List<Light>();
    }

    public static PowerSystem Instance { get; private set; }

    [SerializeField] private LevelGenerator levelGenerator;

    [Header("Bóng đèn (renderer tên 'Bulb' trong đèn)")]
    [SerializeField] private Color bulbOnColor = new Color(1f, 0.92f, 0.75f);
    [SerializeField] private Color bulbOnEmission = new Color(2.4f, 2f, 1.4f);
    [SerializeField] private Color bulbOffColor = new Color(0.25f, 0.24f, 0.22f);

    public UnityEvent onPowerTripped;
    public UnityEvent onPowerRestored;
    public event Action PowerChanged;
    /// <summary>Phát khi reset cầu dao xong (quái sợ sáng lắng nghe để biến mất).</summary>
    public event Action PowerRestored;

    public bool PowerOn { get; private set; } = true;
    /// <summary>Quái sợ sáng đang hiện hình: không bật được công tắc.</summary>
    public bool SwitchesLocked { get; set; }
    public IReadOnlyList<Light> Lights => lights;
    public int KilledCount => killed.Count;

    /// <summary>Cần reset cầu dao: mất điện hoặc có đèn bị phá.</summary>
    public bool NeedsReset => !PowerOn || killed.Count > 0;

    private readonly List<Light> lights = new List<Light>();
    private readonly HashSet<Light> killed = new HashSet<Light>();
    private readonly Dictionary<Light, RoomState> lightRoom = new Dictionary<Light, RoomState>();
    private readonly Dictionary<RoomModule, RoomState> rooms = new Dictionary<RoomModule, RoomState>();
    private readonly Dictionary<Light, Renderer[]> bulbs = new Dictionary<Light, Renderer[]>();

    private MaterialPropertyBlock mpb;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        mpb = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator != null)
        {
            levelGenerator.Populate += Prepare;     // trước LightingDirector chọn phòng tối
            levelGenerator.Generated += OnGenerated;
        }
    }

    private void OnDisable()
    {
        if (levelGenerator != null)
        {
            levelGenerator.Populate -= Prepare;
            levelGenerator.Generated -= OnGenerated;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        // Nhà đã sinh trước khi PowerSystem kịp đăng ký
        if (lights.Count == 0 && levelGenerator != null && levelGenerator.Rooms.Count > 0)
        {
            Prepare(levelGenerator);
            OnGenerated(levelGenerator);
        }
    }

    // ================================================================ Thu thập

    private RoomModule preparedFor; // StartRoom của căn nhà đã thu thập

    /// <summary>Đảm bảo đã thu thập đèn của căn nhà này (gọi nhiều lần không sao).</summary>
    public void Prepare(LevelGenerator gen)
    {
        if (gen.StartRoom != null && gen.StartRoom == preparedFor) return;
        OnPopulate(gen);
    }

    private void OnPopulate(LevelGenerator gen)
    {
        preparedFor = gen.StartRoom;
        lights.Clear();
        killed.Clear();
        lightRoom.Clear();
        brokenBulbs.Clear();
        rooms.Clear();
        bulbs.Clear();
        PowerOn = true;
        SwitchesLocked = false;

        foreach (RoomModule room in gen.Rooms)
        {
            var st = new RoomState { room = room };
            rooms[room] = st;

            foreach (Light l in room.Lights)
            {
                if (l == null) continue;
                st.lights.Add(l);
                lights.Add(l);
                lightRoom[l] = st;

                var list = new List<Renderer>();
                foreach (Renderer r in l.GetComponentsInChildren<Renderer>(true))
                    if (r.name.StartsWith("Bulb")) list.Add(r);
                bulbs[l] = list.ToArray();
            }
        }
    }

    private void OnGenerated(LevelGenerator gen)
    {
        ApplyAll();
        PowerChanged?.Invoke();
    }

    // ================================================================ Truy vấn

    /// <summary>Đèn này lẽ ra đang sáng không (theo điện, công tắc, hỏng, bị phá).</summary>
    public bool IsAlive(Light l) => l != null && lightRoom.TryGetValue(l, out RoomState st) && Desired(l, st);

    /// <summary>FlickerLight hỏi sau khi chập chờn xong. Đèn không do PowerSystem quản lý -> trả fallback.</summary>
    public bool ShouldBeOn(Light l, bool fallback) =>
        lightRoom.TryGetValue(l, out RoomState st) ? Desired(l, st) : fallback;

    public bool IsRoomBroken(RoomModule room) => room != null && rooms.TryGetValue(room, out RoomState st) && st.broken;

    public bool IsRoomSwitchOn(RoomModule room) => room != null && rooms.TryGetValue(room, out RoomState st) && st.switchOn;

    public bool IsRoomLit(RoomModule room)
    {
        if (room == null || !rooms.TryGetValue(room, out RoomState st)) return false;
        foreach (Light l in st.lights)
            if (Desired(l, st)) return true;
        return false;
    }

    /// <summary>Đèn đang sáng gần vị trí nhất trong bán kính (null nếu không có).</summary>
    public Light NearestAliveLight(Vector3 position, float maxDistance)
    {
        Light best = null;
        float bestSqr = maxDistance * maxDistance;
        foreach (Light l in lights)
        {
            if (!IsAlive(l) || SafeRoom.Contains(l.transform.position)) continue;
            float d = (l.transform.position - position).sqrMagnitude;
            if (d < bestSqr)
            {
                bestSqr = d;
                best = l;
            }
        }
        return best;
    }

    private bool Desired(Light l, RoomState st) => PowerOn && st.switchOn && !st.broken && !killed.Contains(l) && !brokenBulbs.Contains(l);

    // Bóng đèn bị vỡ (chập chờn quá nhiều): tắt VĨNH VIỄN, reset cầu dao cũng không sáng lại
    private readonly HashSet<Light> brokenBulbs = new HashSet<Light>();

    public bool IsBulbBroken(Light l) => l != null && brokenBulbs.Contains(l);

    /// <summary>Làm vỡ bóng đèn: tắt vĩnh viễn, bóng đèn tối đen. Đèn ở phòng an toàn không vỡ.</summary>
    public bool BreakBulb(Light l)
    {
        if (l == null || brokenBulbs.Contains(l) || SafeRoom.Contains(l.transform.position)) return false;
        brokenBulbs.Add(l);
        if (lightRoom.TryGetValue(l, out RoomState st)) Apply(st);
        else l.enabled = false;
        if (bulbs.TryGetValue(l, out Renderer[] rs))
        {
            foreach (Renderer r in rs) if (r != null) r.enabled = false; // vỡ mất bóng
        }
        PowerChanged?.Invoke();
        return true;
    }

    /// <summary>Lắp bóng mới (nhiệm vụ thay bóng đèn): bóng hiện lại, đèn sáng theo công tắc / điện như thường.</summary>
    public void FixBulb(Light l)
    {
        if (l == null || !brokenBulbs.Remove(l)) return;
        if (bulbs.TryGetValue(l, out Renderer[] rs))
            foreach (Renderer r in rs) if (r != null) r.enabled = true;
        if (lightRoom.TryGetValue(l, out RoomState st)) Apply(st);
        PowerChanged?.Invoke();
    }

    // ================================================================ Điều khiển

    /// <summary>Người chơi bấm công tắc của phòng.</summary>
    public SwitchResult ToggleSwitch(RoomModule room)
    {
        if (room == null || !rooms.TryGetValue(room, out RoomState st)) return SwitchResult.Broken;
        if (SwitchesLocked && !st.switchOn) return SwitchResult.Locked;
        if (st.broken) return SwitchResult.Broken;

        st.switchOn = !st.switchOn;
        Apply(st);
        PowerChanged?.Invoke();

        if (!st.switchOn) return SwitchResult.TurnedOff;
        if (!PowerOn) return SwitchResult.NoPower;
        return IsRoomLit(room) ? SwitchResult.TurnedOn : SwitchResult.DeadBulbs;
    }

    public void SetRoomBroken(RoomModule room, bool broken)
    {
        if (room == null || !rooms.TryGetValue(room, out RoomState st)) return;
        st.broken = broken;
        Apply(st);
        PowerChanged?.Invoke();
    }

    /// <summary>Quái phá 1 đèn: tắt và giữ tắt tới khi reset cầu dao.</summary>
    public void KillLight(Light l)
    {
        if (l != null && SafeRoom.Contains(l.transform.position)) return; // đèn phòng an toàn không bị phá
        KillLightInner(l);
    }

    private void KillLightInner(Light l)
    {
        if (l == null || killed.Contains(l)) return;
        killed.Add(l);
        if (lightRoom.TryGetValue(l, out RoomState st)) Apply(st);
        else l.enabled = false;
        PowerChanged?.Invoke();
    }

    public void TripBreaker()
    {
        if (!PowerOn) return;
        PowerOn = false;
        ApplyAll();
        onPowerTripped.Invoke();
        PowerChanged?.Invoke();
    }

    public void RestorePower()
    {
        PowerOn = true;
        killed.Clear();
        SwitchesLocked = false;
        ApplyAll();

        onPowerRestored.Invoke();
        PowerRestored?.Invoke();
        PowerChanged?.Invoke();
    }

    // ================================================================ Online: chụp / áp trạng thái điện (host -> client)

    /// <summary>Chỉ số đèn trong danh sách (giống nhau trên mọi máy vì nhà sinh theo seed).</summary>
    public int IndexOfLight(Light l) => l != null ? lights.IndexOf(l) : -1;
    public Light LightAt(int i) => i >= 0 && i < lights.Count ? lights[i] : null;

    public void WriteState(List<byte> roomFlags, List<int> killedIdx, List<int> brokenIdx, out bool powerOn, out bool locked)
    {
        powerOn = PowerOn;
        locked = SwitchesLocked;
        roomFlags.Clear();
        killedIdx.Clear();
        brokenIdx.Clear();
        if (levelGenerator != null)
        {
            foreach (RoomModule room in levelGenerator.Rooms)
            {
                byte f = 0;
                if (room != null && rooms.TryGetValue(room, out RoomState st))
                    f = (byte)((st.switchOn ? 1 : 0) | (st.broken ? 2 : 0));
                roomFlags.Add(f);
            }
        }
        for (int i = 0; i < lights.Count; i++)
        {
            if (killed.Contains(lights[i])) killedIdx.Add(i);
            if (brokenBulbs.Contains(lights[i])) brokenIdx.Add(i);
        }
    }

    public void ReadState(List<byte> roomFlags, List<int> killedIdx, List<int> brokenIdx, bool powerOn, bool locked)
    {
        bool wasOn = PowerOn;
        PowerOn = powerOn;
        SwitchesLocked = locked;
        if (levelGenerator != null)
        {
            for (int i = 0; i < roomFlags.Count && i < levelGenerator.Rooms.Count; i++)
            {
                RoomModule room = levelGenerator.Rooms[i];
                if (room == null || !rooms.TryGetValue(room, out RoomState st)) continue;
                st.switchOn = (roomFlags[i] & 1) != 0;
                st.broken = (roomFlags[i] & 2) != 0;
            }
        }
        killed.Clear();
        foreach (int i in killedIdx) if (LightAt(i) != null) killed.Add(LightAt(i));
        // Bóng đã được thay ở host (không còn trong danh sách vỡ) -> lắp lại
        var stillBroken = new HashSet<Light>();
        foreach (int i in brokenIdx) if (LightAt(i) != null) stillBroken.Add(LightAt(i));
        var fixedNow = new List<Light>();
        foreach (Light l in brokenBulbs) if (!stillBroken.Contains(l)) fixedNow.Add(l);
        foreach (Light l in fixedNow)
        {
            brokenBulbs.Remove(l);
            if (bulbs.TryGetValue(l, out Renderer[] rs))
                foreach (Renderer r in rs) if (r != null) r.enabled = true;
        }
        foreach (int i in brokenIdx)
        {
            Light l = LightAt(i);
            if (l == null || brokenBulbs.Contains(l)) continue;
            brokenBulbs.Add(l);
            if (bulbs.TryGetValue(l, out Renderer[] rs))
                foreach (Renderer r in rs) if (r != null) r.enabled = false;
        }
        ApplyAll();
        if (!wasOn && PowerOn) { onPowerRestored.Invoke(); PowerRestored?.Invoke(); }
        else if (wasOn && !PowerOn) onPowerTripped.Invoke();
        PowerChanged?.Invoke();
    }

    public void ApplyAll()
    {
        foreach (RoomState st in rooms.Values) Apply(st);
    }

    private void Apply(RoomState st)
    {
        foreach (Light l in st.lights)
        {
            if (l == null) continue;
            bool on = Desired(l, st);

            // Tắt FlickerLight của đèn tắt: OnDisable của nó trả về đúng trạng thái + không bị ma làm chập chờn
            if (l.TryGetComponent(out FlickerLight flicker) && flicker.enabled != on) flicker.enabled = on;
            if (l.enabled != on) l.enabled = on;

            if (bulbs.TryGetValue(l, out Renderer[] rs))
            {
                foreach (Renderer r in rs)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(mpb);
                    mpb.SetColor(BaseColorId, on ? bulbOnColor : bulbOffColor);
                    mpb.SetColor(EmissionId, on ? bulbOnEmission : Color.black);
                    r.SetPropertyBlock(mpb);
                }
            }
        }
    }
}
