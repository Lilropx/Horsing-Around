using UnityEngine;

/// <summary>
/// Kích thước chuẩn dùng chung cho mọi RoomModule. Giữ mọi phòng theo cùng một lưới
/// thì các cửa luôn khớp nhau và việc kiểm tra chồng lấn chính xác.
///
/// Quy ước:
/// - Gốc (pivot) của phòng = tâm sàn, y = 0.
/// - Kích thước phòng là bội số của CellSize (4m).
/// - Cửa nằm ở TÂM của một ô trên cạnh phòng, trục Z (forward) của Doorway hướng RA NGOÀI.
/// - Tường dày WallThickness, nằm PHÍA TRONG đường biên của phòng.
/// </summary>
public static class RoomGrid
{
    public const float CellSize = 4f;
    public const float WallHeight = 3f;
    public const float WallThickness = 0.2f;

    public const float DoorWidth = 1.6f;
    public const float DoorHeight = 2.3f;

    /// <summary>Làm tròn một toạ độ về bội số gần nhất của step.</summary>
    public static float Snap(float value, float step) => Mathf.Round(value / step) * step;

    public static Vector3 SnapXZ(Vector3 v, float step) =>
        new Vector3(Snap(v.x, step), v.y, Snap(v.z, step));
}
