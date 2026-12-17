using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Biến nội thất ghép khối có ngăn kéo / cánh tủ thành đồ mở được (StorageCompartment) và tìm mặt bàn để đặt đồ.
/// Nội thất model 1 khối (Nightstand_, Side_table_...) không tách được ngăn kéo -> chỉ dùng làm mặt đặt pin.
/// Chạy lúc sinh nhà (LightingDirector, trước khi đánh ID online) nên mọi máy có cùng cây đối tượng.
/// </summary>
public static class FurnitureStorage
{
    private static readonly string[] Openable = { "Desk", "Dresser", "Kitchen_Counter", "Kitchen_Sink", "Kitchen_UpperCabinet" };
    private static readonly string[] Surfaces =
        { "Desk", "Dresser", "Kitchen_Counter", "Dining_Table", "Table", "Side_table", "Nightstand", "Night_stand", "Shelf_Metal" };

    private static bool Matches(string name, string[] list)
    {
        foreach (string s in list) if (name.StartsWith(s)) return true;
        return false;
    }

    /// <summary>Tạo ngăn kéo / cánh tủ mở được cho mọi nội thất phù hợp trong các phòng. Trả về danh sách (thứ tự cố định).</summary>
    public static List<StorageCompartment> SetupAll(IReadOnlyList<RoomModule> rooms)
    {
        var result = new List<StorageCompartment>();
        foreach (RoomModule room in rooms)
        {
            if (room == null) continue;
            Transform furniture = room.transform.Find("Furniture");
            if (furniture == null) continue;
            var items = new List<Transform>();
            foreach (Transform t in furniture) items.Add(t);
            foreach (Transform t in items)
                if (Matches(t.name, Openable)) result.AddRange(Setup(t));
        }
        return result;
    }

    /// <summary>Mọi nội thất có mặt phẳng đặt đồ (bàn, tủ đầu giường...) trong phòng.</summary>
    public static List<Transform> SurfacesIn(RoomModule room)
    {
        var list = new List<Transform>();
        Transform furniture = room != null ? room.transform.Find("Furniture") : null;
        if (furniture == null) return list;
        foreach (Transform t in furniture) if (Matches(t.name, Surfaces) && !HouseDecay.Sheeted.Contains(t)) list.Add(t);
        return list;
    }

    /// <summary>
    /// Điểm ngẫu nhiên trên mặt trên của nội thất (bắn tia từ trên xuống: phải trúng chính món đó, mặt phẳng, không vướng đồ khác).
    /// </summary>
    public static bool TryTopSpot(Transform furniture, System.Random rng, out Vector3 point)
    {
        point = default;
        var b = new Bounds(furniture.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in furniture.GetComponentsInChildren<Renderer>())
        {
            if (!any) { b = r.bounds; any = true; }
            else b.Encapsulate(r.bounds);
        }
        if (!any || b.size.y < 0.3f || b.size.y > 1.3f) return false; // quá thấp (thảm) / quá cao (tủ sách)
        for (int i = 0; i < 8; i++)
        {
            float x = Mathf.Lerp(b.min.x + 0.12f, b.max.x - 0.12f, (float)rng.NextDouble());
            float z = Mathf.Lerp(b.min.z + 0.12f, b.max.z - 0.12f, (float)rng.NextDouble());
            var from = new Vector3(x, b.max.y + 0.5f, z);
            if (!Physics.Raycast(from, Vector3.down, out RaycastHit hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (!hit.transform.IsChildOf(furniture) || hit.normal.y < 0.9f) continue;
            if (Physics.CheckBox(hit.point + Vector3.up * 0.08f, new Vector3(0.07f, 0.05f, 0.07f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                continue; // vướng đèn ngủ, đồ trang trí...
            point = hit.point;
            return true;
        }
        return false;
    }

    // ================================================================ Tách ngăn kéo / cánh tủ

    private static List<StorageCompartment> Setup(Transform f)
    {
        var made = new List<StorageCompartment>();
        if (f.GetComponentInChildren<StorageCompartment>() != null) return made;

        var parts = new List<Transform>();
        foreach (Transform c in f) if (c.GetComponent<MeshRenderer>() != null) parts.Add(c);

        // Độ sâu thân tủ (để làm khay ngăn kéo vừa khít)
        float body = 0f;
        foreach (Transform c in parts) if (c.localScale.y > 0.3f && c.localScale.z > 0.2f) body = Mathf.Max(body, c.localScale.z);
        float depth = Mathf.Clamp((body > 0f ? body : 0.45f) * 0.8f, 0.2f, 0.5f);

        // Mặt trước của món đồ (z lớn nhất của các phần đủ lớn - bỏ tay nắm, vòi nước nhỏ). Ngăn kéo / cánh tủ phải nằm ở đó:
        // trước đây vách kim loại của chậu rửa (bên trong mặt bếp, sau tấm ốp) bị nhận nhầm là ngăn kéo -> không bấm được.
        float frontFace = float.NegativeInfinity;
        foreach (Transform c in parts)
            if (c.localScale.x >= 0.2f && c.localScale.y >= 0.06f) frontFace = Mathf.Max(frontFace, c.localPosition.z + c.localScale.z * 0.5f);

        int interact = LayerMask.NameToLayer("Interactable");
        foreach (Transform front in parts.ToArray())
        {
            if (front.parent != f) continue; // đã gom vào ngăn khác (tay nắm)
            Vector3 s = front.localScale, p = front.localPosition;
            // Mặt ngăn kéo / cánh tủ: tấm mỏng ở mặt trước (+Z), đủ to để là ngăn kéo (bỏ nẹp trang trí, vách sau)
            if (s.z > 0.03f || p.z < 0.12f || s.y < 0.12f || s.x < 0.2f) continue;
            if (p.z + s.z * 0.5f < frontFace - 0.03f) continue; // nằm lùi sau mặt trước (vách chậu rửa...): không phải ngăn kéo

            // Tay nắm thuộc mặt này
            var handles = new List<Transform>();
            foreach (Transform h in parts)
            {
                if (h == front || h.parent != f || h.localScale.x > 0.15f || h.localScale.y > 0.15f) continue;
                Vector3 hp = h.localPosition;
                if (hp.z >= p.z - 0.005f && Mathf.Abs(hp.x - p.x) < s.x * 0.5f && Mathf.Abs(hp.y - p.y) < s.y * 0.5f && h.localScale.z < 0.06f)
                    handles.Add(h);
            }

            bool drawer = s.y <= 0.25f;
            var pivot = new GameObject(drawer ? "Drawer" : "CabinetDoor").transform;
            pivot.SetParent(f, false);
            if (drawer) pivot.localPosition = p;
            else
            {
                bool hingeLeft = p.x < 0f;
                pivot.localPosition = new Vector3(p.x + (hingeLeft ? -s.x * 0.5f : s.x * 0.5f), p.y, p.z);
            }
            pivot.localRotation = Quaternion.identity;
            front.SetParent(pivot, true);
            foreach (Transform h in handles) h.SetParent(pivot, true);

            // Collider bấm được trên mặt ngăn kéo / cánh tủ
            front.gameObject.layer = interact;
            if (!front.TryGetComponent(out BoxCollider bc)) bc = front.gameObject.AddComponent<BoxCollider>();

            if (drawer) BuildTray(pivot, front, s, depth);

            var comp = pivot.gameObject.AddComponent<StorageCompartment>();
            comp.Configure(drawer ? StorageCompartment.Kind.Drawer : StorageCompartment.Kind.Door,
                drawer ? depth * 0.85f : (p.x < 0f ? -100f : 100f));
            made.Add(comp);
        }
        foreach (StorageCompartment c in made)
            if (c.Type == StorageCompartment.Kind.Door) { Hollow(f, parts); break; }
        return made;
    }

    /// <summary>
    /// Thân tủ có cánh là 1 khối đặc -> thay bằng vỏ rỗng (nóc, đáy, 2 hông, lưng, 1 đợt giữa) cùng vật liệu,
    /// để mở cánh ra thấy được bên trong (và đồ cất trong đó).
    /// </summary>
    private static void Hollow(Transform f, List<Transform> parts)
    {
        Transform bodyT = null;
        float best = 0f;
        foreach (Transform c in parts)
        {
            if (c == null || c.parent != f) continue;
            Vector3 s = c.localScale;
            if (s.y < 0.3f || s.z < 0.2f || s.x < 0.4f) continue;
            float v = s.x * s.y * s.z;
            if (v > best) { best = v; bodyT = c; }
        }
        if (bodyT == null || !bodyT.TryGetComponent(out MeshRenderer mr) || !bodyT.TryGetComponent(out MeshFilter mf)) return;
        Vector3 bs = bodyT.localScale, bp = bodyT.localPosition;
        const float t = 0.02f;
        void Panel(string name, Vector3 pos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(f, false);
            go.transform.localPosition = bp + pos;
            go.transform.localRotation = bodyT.localRotation;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mr.sharedMaterial;
        }
        Panel("ShellTop", new Vector3(0f, bs.y * 0.5f - t * 0.5f, 0f), new Vector3(bs.x, t, bs.z));
        Panel("ShellBottom", new Vector3(0f, -bs.y * 0.5f + t * 0.5f, 0f), new Vector3(bs.x, t, bs.z));
        Panel("ShellLeft", new Vector3(-bs.x * 0.5f + t * 0.5f, 0f, 0f), new Vector3(t, bs.y, bs.z));
        Panel("ShellRight", new Vector3(bs.x * 0.5f - t * 0.5f, 0f, 0f), new Vector3(t, bs.y, bs.z));
        Panel("ShellBack", new Vector3(0f, 0f, -bs.z * 0.5f + t * 0.5f), new Vector3(bs.x, bs.y, t));
        Panel("ShellShelf", new Vector3(0f, 0f, 0f), new Vector3(bs.x - 2f * t, t, bs.z - t));
        mr.enabled = false; // khối đặc cũ (collider gốc của món đồ vẫn giữ cho vật lý)
    }

    /// <summary>Khay bên trong ngăn kéo (đáy + 2 vách + vách sau), không collider - lộ ra khi kéo.</summary>
    private static void BuildTray(Transform pivot, Transform front, Vector3 frontScale, float depth)
    {
        Renderer fr = front.GetComponent<Renderer>();
        Mesh mesh = front.GetComponent<MeshFilter>().sharedMesh;
        float w = frontScale.x * 0.88f, h = frontScale.y * 0.7f;
        void Part(string name, Vector3 pos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(pivot, false);
            go.transform.localPosition = pos;
            go.transform.localScale = size;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = fr.sharedMaterial;
        }
        float bottom = -frontScale.y * 0.5f + 0.02f;
        Part("TrayBottom", new Vector3(0f, bottom, -depth * 0.5f), new Vector3(w, 0.012f, depth));
        Part("TraySideL", new Vector3(-w * 0.5f, bottom + h * 0.5f, -depth * 0.5f), new Vector3(0.012f, h, depth));
        Part("TraySideR", new Vector3(w * 0.5f, bottom + h * 0.5f, -depth * 0.5f), new Vector3(0.012f, h, depth));
        Part("TrayBack", new Vector3(0f, bottom + h * 0.5f, -depth), new Vector3(w, h, 0.012f));
    }

    /// <summary>Đặt món đồ vào trong ngăn: ngăn kéo -> nằm trên đáy khay; cánh tủ -> nằm trên đáy tủ sau cánh.</summary>
    public static void PutInside(StorageCompartment comp, GameObject item, System.Random rng)
    {
        Transform pivot = comp.transform;
        Transform front = null;
        foreach (Transform c in pivot) if (c.GetComponent<BoxCollider>() != null) { front = c; break; }
        Vector3 fs = front != null ? front.localScale : new Vector3(0.4f, 0.2f, 0.02f);
        float x = ((float)rng.NextDouble() - 0.5f) * fs.x * 0.4f;
        if (comp.Type == StorageCompartment.Kind.Drawer)
        {
            item.transform.SetParent(pivot, false);
            item.transform.localPosition = new Vector3(x, -fs.y * 0.5f + 0.03f, -0.12f);
        }
        else
        {
            // Cánh tủ: đặt vào thân tủ (không xoay theo cánh). Bản lề ở mép -> tâm cánh lệch nửa bề rộng
            Transform f = pivot.parent;
            Vector3 frontCenter = front != null ? front.position : pivot.position;
            item.transform.SetParent(f, true);
            item.transform.position = frontCenter + f.TransformDirection(new Vector3(x, -fs.y * 0.5f + 0.06f, -0.22f));
        }
        item.transform.localRotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
        comp.AddContent(item);
    }
}
