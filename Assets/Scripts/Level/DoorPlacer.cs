using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Gắn cửa bản lề (DragDoor) vào một số lối thông giữa hai phòng sau khi LevelGenerator sinh nhà.
/// Mỗi cặp cửa nối chỉ có 1 cánh. Phòng riêng tư (ngủ, tắm, làm việc, kho, kỹ thuật, bếp) hay có cửa;
/// sảnh vào (phòng an toàn) luôn có cửa để người chơi đóng lại khi trốn vào.
/// Cánh cửa ở layer Interactable -> không bake vào NavMesh (quái đi tới thì phá bật cửa ra).
/// </summary>
public class DoorPlacer : MonoBehaviour
{
    [SerializeField] private LevelGenerator levelGenerator;
    [SerializeField, Range(0f, 1f)] private float privateRoomChance = 0.75f;
    [SerializeField, Range(0f, 1f)] private float otherRoomChance = 0.15f;
    [SerializeField] private bool alwaysOnSafeRoom = true;

    [Header("Trạng thái ban đầu")]
    [SerializeField, Range(0f, 1f)] private float closedChance = 0.4f;
    [SerializeField, Range(0f, 1f)] private float ajarChance = 0.4f;

    [Header("Hình (để trống = khối xám)")]
    [SerializeField] private Mesh boxMesh;
    [SerializeField] private Material leafMaterial;
    [SerializeField] private Material panelMaterial;
    [SerializeField] private Material knobMaterial;

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator != null) levelGenerator.Populate += Place;
    }

    private void OnDisable()
    {
        if (levelGenerator != null) levelGenerator.Populate -= Place;
    }

    private static bool IsPrivate(RoomModule r) => r != null && (r.Theme == RoomModule.RoomTheme.Bedroom ||
        r.Theme == RoomModule.RoomTheme.Bathroom || r.Theme == RoomModule.RoomTheme.Study ||
        r.Theme == RoomModule.RoomTheme.Storage || r.Theme == RoomModule.RoomTheme.Utility ||
        r.Theme == RoomModule.RoomTheme.Kitchen);

    private void Place(LevelGenerator gen)
    {
        if (!Application.isPlaying) return;
        var rng = new Random(gen.Seed ^ 0xD00);
        var done = new HashSet<Doorway>();
        int count = 0;

        foreach (RoomModule room in gen.Rooms)
        {
            if (room == null) continue;
            foreach (Doorway d in room.Doorways)
            {
                if (d == null || !d.IsConnected || done.Contains(d)) continue;
                done.Add(d);
                done.Add(d.ConnectedTo);
                // Lối đã bị Breakable Wall chắn (hoặc đã có cửa) thì không gắn cửa
                if (d.Blocked || d.ConnectedTo.Blocked || d.Door != null) continue;

                RoomModule a = d.Room, b = d.ConnectedTo.Room;
                bool safe = alwaysOnSafeRoom && (a == gen.StartRoom || b == gen.StartRoom);
                float chance = safe ? 1f : (IsPrivate(a) || IsPrivate(b)) ? privateRoomChance : otherRoomChance;
                if (rng.NextDouble() >= chance) continue;

                // Cửa mở vào phòng riêng tư (hoặc vào sảnh); bản lề phía trái/phải ngẫu nhiên
                Doorway host = (IsPrivate(b) && !IsPrivate(a)) || b == gen.StartRoom ? d.ConnectedTo : d;
                double roll = rng.NextDouble();
                float start = safe ? 95f : roll < closedChance ? 0f : roll < closedChance + ajarChance ? (float)(15 + rng.NextDouble() * 30) : 92f;
                if (rng.Next(2) == 0) start = -start;
                BuildDoor(host, rng.Next(2) == 0, start, boxMesh, leafMaterial, panelMaterial, knobMaterial);
                count++;
            }
        }
        Debug.Log($"[DoorPlacer] Đã gắn {count} cửa.", this);
    }

    /// <summary>Dựng 1 cánh cửa DragDoor tại doorway (dùng chung cho DoorPlacer và level tutorial).</summary>
    public static DragDoor BuildDoor(Doorway doorway, bool hingeLeft, float startAngle, Mesh boxMesh, Material leafMaterial, Material panelMaterial, Material knobMaterial)
    {
        float dw = RoomGrid.DoorWidth, dh = RoomGrid.DoorHeight;
        const float gap = 0.04f, thick = 0.05f;
        float leafW = dw - gap * 2f, leafH = dh - 0.03f;
        int layer = LayerMask.NameToLayer("Interactable");

        var root = new GameObject("Door").transform;
        root.SetParent(doorway.transform.parent, false);
        root.SetPositionAndRotation(doorway.transform.position, doorway.transform.rotation);
        if (!hingeLeft) root.Rotate(0f, 180f, 0f); // bản lề bên kia = xoay cả khung 180 độ

        var hinge = new GameObject("Hinge").transform;
        hinge.SetParent(root, false);
        hinge.localPosition = new Vector3(-dw * 0.5f + gap, 0f, 0f);

        var leaf = new GameObject("Leaf").transform;
        leaf.SetParent(hinge, false);
        leaf.localPosition = new Vector3(leafW * 0.5f, 0.015f + leafH * 0.5f, 0f);
        leaf.gameObject.layer = layer;
        var col = leaf.gameObject.AddComponent<BoxCollider>();
        col.size = new Vector3(leafW, leafH, thick);

        Part(leaf, Vector3.zero, new Vector3(leafW, leafH, thick), leafMaterial, layer, boxMesh);
        foreach (float z in new[] { -1f, 1f })
        {
            float fz = z * (thick * 0.5f + 0.006f);
            Part(leaf, new Vector3(0f, leafH * 0.22f, fz), new Vector3(leafW * 0.7f, leafH * 0.36f, 0.012f), panelMaterial, layer, boxMesh);
            Part(leaf, new Vector3(0f, -leafH * 0.24f, fz), new Vector3(leafW * 0.7f, leafH * 0.36f, 0.012f), panelMaterial, layer, boxMesh);
            Part(leaf, new Vector3(leafW * 0.5f - 0.12f, -leafH * 0.5f + 1.0f, z * (thick * 0.5f + 0.035f)), new Vector3(0.06f, 0.06f, 0.06f), knobMaterial, layer, boxMesh);
        }

        DragDoor door = hinge.gameObject.AddComponent<DragDoor>();
        door.Setup(leaf, startAngle);
        doorway.SetDoor(root.gameObject);
        return door;
    }

    private static void Part(Transform parent, Vector3 pos, Vector3 size, Material mat, int layer, Mesh boxMesh)
    {
        var go = new GameObject("Part");
        go.layer = layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = boxMesh != null ? boxMesh : Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        var mr = go.AddComponent<MeshRenderer>();
        if (mat != null) mr.sharedMaterial = mat;
    }
}
