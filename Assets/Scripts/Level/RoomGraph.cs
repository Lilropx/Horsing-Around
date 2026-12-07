using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tiện ích đồ thị phòng của căn nhà đã sinh: hai phòng kề nhau khi có Doorway nối với nhau.
/// Dùng để đo "cách bao nhiêu phòng" (BFS) và tìm phòng chứa một điểm.
/// </summary>
public static class RoomGraph
{
    private static readonly Queue<RoomModule> Queue = new Queue<RoomModule>();

    /// <summary>Số phòng phải đi qua từ 'from' tới mọi phòng tới được (from = 0).</summary>
    public static Dictionary<RoomModule, int> Distances(RoomModule from)
    {
        var dist = new Dictionary<RoomModule, int>();
        if (from == null) return dist;

        dist[from] = 0;
        Queue.Clear();
        Queue.Enqueue(from);
        while (Queue.Count > 0)
        {
            RoomModule room = Queue.Dequeue();
            int d = dist[room];
            foreach (Doorway door in room.Doorways)
            {
                if (door == null || !door.IsConnected) continue;
                RoomModule next = door.ConnectedTo.Room;
                if (next == null || dist.ContainsKey(next)) continue;
                dist[next] = d + 1;
                Queue.Enqueue(next);
            }
        }
        return dist;
    }

    /// <summary>Phòng chứa điểm (null nếu ở ngoài mọi phòng).</summary>
    public static RoomModule RoomAt(IReadOnlyList<RoomModule> rooms, Vector3 position)
    {
        if (rooms == null) return null;
        RoomModule best = null;
        float bestSqr = float.PositiveInfinity;
        foreach (RoomModule room in rooms)
        {
            if (room == null) continue;
            Bounds b = room.GetWorldBounds();
            b.Expand(new Vector3(0.1f, 2f, 0.1f));
            if (b.Contains(position)) return room;

            // Đứng ngay ngưỡng cửa (giữa 2 phòng): lấy phòng gần nhất
            float sqr = b.SqrDistance(position);
            if (sqr < bestSqr) { bestSqr = sqr; best = room; }
        }
        return bestSqr < 0.5f ? best : null;
    }
}
