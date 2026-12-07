using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// ID giống nhau trên mọi máy cho các vật thể thế giới cần đồng bộ khi chơi online.
/// Căn nhà sinh theo seed nên mọi máy có cùng cây scene: ngay sau khi sinh xong (trước khi ai kịp tương tác),
/// mỗi máy liệt kê vật thể từng loại và xếp theo ĐƯỜNG DẪN CHỈ SỐ CON trong cây (không phụ thuộc vật lý / thời gian).
/// Vật sinh lúc chạy (vd. bùn của thợ mù) được host cấp ID >= RuntimeIdBase rồi đăng ký qua Register().
/// </summary>
public static class WorldRegistry
{
    public enum Kind : byte { Dirt, Board, Nail, Wall, Repairable, Slot, Door, Battery, Hide, Item, Chore, Storage, Count }

    public const int RuntimeIdBase = 100000;

    private static readonly Type[] Types =
    {
        typeof(Dirt), typeof(WindowBoard), typeof(NailPoint), typeof(BreakableWall), typeof(Repairable),
        typeof(WallSlot), typeof(DragDoor), typeof(BatteryPickup), typeof(HidingSpot), typeof(PickableItem), typeof(ChoreTask), typeof(StorageCompartment),
    };

    private static readonly Dictionary<int, Component>[] byId = NewTables();
    private static readonly Dictionary<Component, int> idOf = new Dictionary<Component, int>();

    /// <summary>Đã liệt kê xong căn nhà hiện tại.</summary>
    public static bool Ready { get; private set; }

    /// <summary>Số vật mỗi loại lúc liệt kê (để gửi ảnh chụp trạng thái).</summary>
    public static int StaticCount(Kind k) => staticCounts[(int)k];
    private static readonly int[] staticCounts = new int[(int)Kind.Count];

    public static event Action Built;

    private static Dictionary<int, Component>[] NewTables()
    {
        var t = new Dictionary<int, Component>[(int)Kind.Count];
        for (int i = 0; i < t.Length; i++) t[i] = new Dictionary<int, Component>();
        return t;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Clear();
        Built = null;
    }

    public static void Clear()
    {
        foreach (var t in byId) t.Clear();
        idOf.Clear();
        Array.Clear(staticCounts, 0, staticCounts.Length);
        Ready = false;
    }

    /// <summary>Liệt kê mọi vật cần đồng bộ trong scene (gọi 1 lần ngay sau khi sinh nhà).</summary>
    public static void Build(Scene scene)
    {
        Clear();
        GameObject[] roots = scene.GetRootGameObjects();
        // Gốc trùng tên (vd. nhiều "Hammer(Clone)") phân biệt bằng thứ tự xuất hiện trong scene
        var rootKey = new Dictionary<Transform, string>();
        var nameCount = new Dictionary<string, int>();
        foreach (GameObject r in roots)
        {
            nameCount.TryGetValue(r.name, out int n);
            nameCount[r.name] = n + 1;
            rootKey[r.transform] = r.name + "#" + n;
        }

        for (int k = 0; k < Types.Length; k++)
        {
            var found = new List<(string key, Component c)>();
            foreach (GameObject r in roots)
            {
                foreach (Component c in r.GetComponentsInChildren(Types[k], true))
                {
                    if (c == null || IsNetworkPresentation(c.transform)) continue;
                    found.Add((PathKey(c.transform, rootKey), c));
                }
            }
            found.Sort((a, b) => string.CompareOrdinal(a.key, b.key));
            for (int i = 0; i < found.Count; i++) Add((Kind)k, i, found[i].c);
            staticCounts[k] = found.Count;
        }
        Ready = true;
        Built?.Invoke();
    }

    /// <summary>Capsule người chơi / bóng quái do NGO sinh: không thuộc căn nhà.</summary>
    private static bool IsNetworkPresentation(Transform t) =>
        t.GetComponentInParent<Unity.Netcode.NetworkObject>(true) != null;

    private static string PathKey(Transform t, Dictionary<Transform, string> rootKey)
    {
        var parts = new List<string>();
        while (t.parent != null)
        {
            parts.Add(t.GetSiblingIndex().ToString("D4"));
            t = t.parent;
        }
        parts.Add(rootKey.TryGetValue(t, out string key) ? key : t.name);
        parts.Reverse();
        return string.Join("/", parts);
    }

    private static void Add(Kind k, int id, Component c)
    {
        byId[(int)k][id] = c;
        idOf[c] = id;
    }

    /// <summary>Đăng ký vật sinh lúc chạy với ID do host cấp.</summary>
    public static void Register(Kind k, int id, Component c)
    {
        if (c == null) return;
        Add(k, id, c);
    }

    public static int IdOf(Component c) => c != null && idOf.TryGetValue(c, out int id) ? id : -1;

    public static T Get<T>(Kind k, int id) where T : Component =>
        byId[(int)k].TryGetValue(id, out Component c) && c != null ? c as T : null;

    /// <summary>Mọi (id, vật) của một loại, kể cả vật đã bị huỷ (null) - để chụp trạng thái.</summary>
    public static IEnumerable<KeyValuePair<int, Component>> All(Kind k) => byId[(int)k];

    public static bool TryKindOf(Component c, out Kind kind)
    {
        for (int i = 0; i < Types.Length; i++)
        {
            if (Types[i].IsInstanceOfType(c) && idOf.ContainsKey(c))
            {
                kind = (Kind)i;
                return true;
            }
        }
        kind = Kind.Count;
        return false;
    }
}
