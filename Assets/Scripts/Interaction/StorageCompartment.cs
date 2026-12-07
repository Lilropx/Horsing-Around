using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ngăn kéo / cánh tủ mở được trên nội thất ghép khối (Desk, Dresser, Kitchen_Counter / Sink / UpperCabinet).
/// FurnitureStorage.Setup() tìm mặt ngăn kéo / cánh tủ trong prefab, gom tay nắm vào một khớp (pivot) và gắn component này:
///  - Ngăn kéo: trượt ra phía trước, lộ khay bên trong.
///  - Cánh tủ: xoay quanh bản lề ở mép ngoài.
/// [E] mở / đóng. Đồ bên trong (pin) chỉ nhặt được khi đã mở (collider tắt lúc đóng).
/// Online: trạng thái mở / đóng đồng bộ qua NetWorld (Op.Storage).
/// </summary>
public class StorageCompartment : Interactable
{
    public enum Kind { Drawer, Door }

    [SerializeField] private Kind kind;
    [SerializeField] private float travel = 0.3f;      // ngăn kéo: trượt ra bao xa
    [SerializeField] private float swingAngle = -100f; // cánh tủ: góc mở (dấu theo bên bản lề)

    private readonly List<Collider> contents = new List<Collider>();
    private Vector3 closedPos;
    private Quaternion closedRot;
    private float t;        // 0 = đóng, 1 = mở
    private bool open;

    public bool IsOpen => open;
    public Kind Type => kind;

    public void Configure(Kind k, float travelOrAngle)
    {
        kind = k;
        if (k == Kind.Drawer) travel = travelOrAngle;
        else swingAngle = travelOrAngle;
        closedPos = transform.localPosition;
        closedRot = transform.localRotation;
    }

    /// <summary>Thêm đồ vào trong (collider chỉ bật khi đã mở).</summary>
    public void AddContent(GameObject item)
    {
        foreach (Collider c in item.GetComponentsInChildren<Collider>(true))
        {
            contents.Add(c);
            c.enabled = t > 0.6f;
        }
    }

    /// <summary>Điểm đặt đồ bên trong (thế giới). Ngăn kéo: giữa khay; cánh tủ: nằm trên đáy tủ phía sau cánh.</summary>
    public Transform ContentParent => kind == Kind.Drawer ? transform : transform.parent;

    public override string OnLook()
    {
        string what = kind == Kind.Drawer ? "drawer" : "cabinet";
        return open ? $"[E] Close the {what}" : $"[E] Open the {what}";
    }

    protected override void Interact()
    {
        SetOpen(!open);
        NetWorld.StorageToggled(this); // online: cả phòng thấy ngăn kéo mở / đóng
    }

    public void SetOpen(bool value, bool instant = false)
    {
        if (open == value && !instant) return;
        open = value;
        if (instant) { t = open ? 1f : 0f; Apply(); }
        AudioLibrary.PlayAt(kind == Kind.Drawer ? "Furniture/Drawer" : "Furniture/Cabinet", transform.position, 0.55f, 8f,
            kind == Kind.Drawer ? ProceduralAudio.Footstep : ProceduralAudio.Creak, 0.12f);
    }

    private void Update()
    {
        float want = open ? 1f : 0f;
        if (Mathf.Approximately(t, want)) return;
        t = Mathf.MoveTowards(t, want, Time.deltaTime / 0.35f);
        Apply();
    }

    private void Apply()
    {
        float e = t * t * (3f - 2f * t); // mượt đầu cuối
        if (kind == Kind.Drawer) transform.localPosition = closedPos + Vector3.forward * (travel * e);
        else transform.localRotation = closedRot * Quaternion.Euler(0f, swingAngle * e, 0f);
        bool reachable = t > 0.6f;
        for (int i = contents.Count - 1; i >= 0; i--)
        {
            if (contents[i] == null) { contents.RemoveAt(i); continue; }
            contents[i].enabled = reachable;
        }
    }
}
