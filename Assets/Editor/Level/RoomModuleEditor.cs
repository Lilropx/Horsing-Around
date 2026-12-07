using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector cho RoomModule: nút tự tìm tham chiếu + kiểm tra phòng có đúng quy ước RoomGrid không
/// (cửa nằm trên mép, đúng tâm ô, hướng ra ngoài...). Phòng sai quy ước sẽ ghép lệch khi sinh map.
/// </summary>
[CustomEditor(typeof(RoomModule)), CanEditMultipleObjects]
public class RoomModuleEditor : Editor
{
    private const float Epsilon = 0.05f;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space();

        if (GUILayout.Button("Tự tìm Doorway / SpawnPoint / Light"))
        {
            foreach (Object o in targets)
            {
                var room = (RoomModule)o;
                Undo.RecordObject(room, "Collect Room References");
                room.EditorCollectReferences();
                EditorUtility.SetDirty(room);
            }
        }

        if (targets.Length != 1) return;

        var r = (RoomModule)target;
        var problems = new List<string>();
        Validate(r, problems);

        Vector3 s = r.Size;
        EditorGUILayout.HelpBox(
            $"Kích thước: {s.x:0.#} x {s.z:0.#} m  |  Cửa: {r.Doorways.Count}  |  Spawn point: {r.SpawnPoints.Count}  |  Đèn: {r.Lights.Count}",
            MessageType.None);

        if (problems.Count == 0)
            EditorGUILayout.HelpBox("Phòng hợp lệ.", MessageType.Info);
        else
            EditorGUILayout.HelpBox(string.Join("\n", problems), MessageType.Warning);
    }

    /// <summary>Kiểm tra quy ước. Dùng chung cho Inspector và công cụ dựng phòng.</summary>
    public static void Validate(RoomModule room, List<string> problems)
    {
        // Tham chiếu có khớp với object con không
        int doorChildren = room.GetComponentsInChildren<Doorway>(true).Length;
        int spawnChildren = room.GetComponentsInChildren<RoomSpawnPoint>(true).Length;
        int lightChildren = System.Array.FindAll(room.GetComponentsInChildren<Light>(true), l => l.GetComponent<EmergencyBeacon>() == null).Length;
        if (doorChildren != room.Doorways.Count || spawnChildren != room.SpawnPoints.Count || lightChildren != room.Lights.Count)
            problems.Add("Danh sách tham chiếu chưa cập nhật. Bấm 'Tự tìm...'.");

        if (room.Doorways.Count == 0)
            problems.Add("Phòng không có Doorway nào, sẽ không ghép được.");

        Vector3 size = room.Size;
        float halfW = size.x * 0.5f;
        float halfD = size.z * 0.5f;

        for (int i = 0; i < room.Doorways.Count; i++)
        {
            Doorway d = room.Doorways[i];
            if (d == null) { problems.Add($"Doorway #{i} bị null."); continue; }

            Vector3 p = room.transform.InverseTransformPoint(d.transform.position);
            Vector3 f = room.transform.InverseTransformDirection(d.transform.forward);

            if (Mathf.Abs(p.y) > Epsilon)
                problems.Add($"{d.name}: phải nằm sát sàn (y = 0), đang là {p.y:0.##}.");

            bool onNS = Mathf.Abs(Mathf.Abs(p.z) - halfD) < Epsilon;
            bool onEW = Mathf.Abs(Mathf.Abs(p.x) - halfW) < Epsilon;

            if (!onNS && !onEW)
            {
                problems.Add($"{d.name}: không nằm trên mép phòng.");
                continue;
            }

            Vector3 expectedOut = onNS ? new Vector3(0f, 0f, Mathf.Sign(p.z)) : new Vector3(Mathf.Sign(p.x), 0f, 0f);
            if (Vector3.Dot(f.normalized, expectedOut) < 0.99f)
                problems.Add($"{d.name}: trục Z (xanh dương) phải hướng thẳng ra ngoài phòng.");

            // Cửa phải ở tâm một ô trên cạnh
            float along = onNS ? p.x : p.z;
            float half = onNS ? halfW : halfD;
            float fromStart = along + half - RoomGrid.CellSize * 0.5f;
            float rem = Mathf.Abs(fromStart - RoomGrid.Snap(fromStart, RoomGrid.CellSize));
            if (rem > Epsilon)
                problems.Add($"{d.name}: phải nằm ở tâm một ô {RoomGrid.CellSize}m trên cạnh (lệch {rem:0.##}m).");
        }

        if (room.Category == RoomModule.RoomCategory.Start)
        {
            bool hasPlayerSpawn = false;
            for (int i = 0; i < room.SpawnPoints.Count; i++)
            {
                if (room.SpawnPoints[i] != null && room.SpawnPoints[i].type == RoomSpawnPoint.SpawnType.PlayerSpawn)
                    hasPlayerSpawn = true;
            }
            if (!hasPlayerSpawn) problems.Add("Phòng Start cần ít nhất 1 RoomSpawnPoint loại PlayerSpawn.");
        }

        if (Mathf.Abs(room.transform.localScale.x - 1f) > 0.001f
            || Mathf.Abs(room.transform.localScale.y - 1f) > 0.001f
            || Mathf.Abs(room.transform.localScale.z - 1f) > 0.001f)
            problems.Add("Scale của RoomModule phải là (1,1,1).");
    }
}
