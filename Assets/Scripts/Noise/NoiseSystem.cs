using System;
using System.Collections.Generic;
using UnityEngine;

public enum NoiseType
{
    Footstep,
    Landing,
    Impact,   // đồ vật va chạm, bị ném
    Tool,     // búa, đóng đinh
    Break,    // đập tường
    Machine,  // cầu dao, máy móc
    CatYowl,
}

public struct NoiseEvent
{
    public Vector3 position;
    public float radius;      // nghe được trong bán kính này (mét)
    public NoiseType type;
    public GameObject source;
    public float time;
}

/// <summary>
/// Kênh tiếng ồn toàn cục. Mọi thứ gây ồn gọi Emit(); quái (MonsterBase) lắng nghe NoiseMade.
/// radius = khoảng cách nghe được. Tường chắn sẽ làm giảm (MonsterBase tự xử lý).
/// </summary>
public static class NoiseSystem
{
    public static event Action<NoiseEvent> NoiseMade;

    /// <summary>Các tiếng ồn gần đây (để vẽ gizmo debug).</summary>
    public static readonly List<NoiseEvent> Recent = new List<NoiseEvent>();
    private const int MaxRecent = 32;

    public static void Emit(Vector3 position, float radius, NoiseType type, GameObject source = null)
    {
        if (radius <= 0f) return;

        var e = new NoiseEvent
        {
            position = position,
            radius = radius,
            type = type,
            source = source,
            time = Time.time,
        };

        Recent.Add(e);
        if (Recent.Count > MaxRecent) Recent.RemoveAt(0);

        NoiseMade?.Invoke(e);
        NetWorld.ForwardNoise(position, radius, type); // online (client): quái ở host cũng nghe
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        NoiseMade = null;
        Recent.Clear();
    }
}
