using UnityEngine;

/// <summary>
/// Điểm đánh dấu trong phòng để Director (sau này) chọn đặt việc / quái / đồ vật.
/// Không tự spawn gì cả, chỉ là dữ liệu. Forward của transform = hướng "mặt" của vật được đặt
/// (vd: WallTask thì forward hướng vào trong phòng).
/// </summary>
public class RoomSpawnPoint : MonoBehaviour
{
    public enum SpawnType
    {
        FloorTask,    // vết bẩn, sàn nứt (bóng dưới sàn), ván sàn hỏng
        WallTask,     // Repairable, WallSlot, BreakableWall, vết bẩn trên tường
        CeilingTask,  // đèn trần hỏng, dây điện
        Prop,         // đồ đạc cũ cần khiêng ra container
        Memorabilia,  // đồ kỷ niệm của con ma
        MonsterSpawn,
        PlayerSpawn,
    }

    public SpawnType type = SpawnType.FloorTask;

    [Tooltip("Bán kính trống quanh điểm (để đặt vật không chồng lên nhau)")]
    [Min(0.1f)] public float radius = 0.75f;

    /// <summary>Director đánh dấu khi đã dùng điểm này.</summary>
    public bool Used { get; set; }

#if UNITY_EDITOR
    private static readonly Color[] Colors =
    {
        new Color(0.55f, 0.35f, 0.15f), // FloorTask
        new Color(0.2f, 0.6f, 1f),      // WallTask
        new Color(1f, 1f, 0.4f),        // CeilingTask
        new Color(0.7f, 0.7f, 0.7f),    // Prop
        new Color(0.8f, 0.3f, 1f),      // Memorabilia
        new Color(1f, 0.15f, 0.15f),    // MonsterSpawn
        new Color(0.2f, 1f, 0.3f),      // PlayerSpawn
    };

    private void OnDrawGizmos()
    {
        int i = Mathf.Clamp((int)type, 0, Colors.Length - 1);
        Gizmos.color = Colors[i];

        Vector3 p = transform.position;
        Gizmos.DrawWireSphere(p, radius);
        Gizmos.DrawSphere(p, 0.08f);
        Gizmos.DrawLine(p, p + transform.forward * radius);
    }
#endif
}
