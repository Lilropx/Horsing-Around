using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bộ phòng dùng cho một "theme" nhà (vd: nhà gỗ, biệt thự, chung cư cũ).
/// Generator lấy phòng từ đây. Tạo bằng: Create > Horsing Around > Room Module Set.
/// </summary>
[CreateAssetMenu(fileName = "RoomModuleSet", menuName = "Horsing Around/Room Module Set")]
public class RoomModuleSet : ScriptableObject
{
    [SerializeField] private List<RoomModule> rooms = new List<RoomModule>();

    public IReadOnlyList<RoomModule> Rooms => rooms;

    public void GetByCategory(RoomModule.RoomCategory category, List<RoomModule> result)
    {
        result.Clear();
        for (int i = 0; i < rooms.Count; i++)
        {
            if (rooms[i] != null && rooms[i].Category == category) result.Add(rooms[i]);
        }
    }

#if UNITY_EDITOR
    public void EditorSetRooms(List<RoomModule> list) => rooms = new List<RoomModule>(list);
#endif
}
