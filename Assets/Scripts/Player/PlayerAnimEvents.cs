using System;
using UnityEngine;

/// <summary>Hành động một lần của nhân vật mà người khác cần thấy (gửi qua mạng thành animation trên model ngựa).</summary>
public enum AvatarAction : byte { None, Hammer, Pickup, Interact, Throw, Eat, Hit, Emote, Land }

/// <summary>
/// Cầu nối giữa code gameplay (búa, lau, nhặt, ném, bị đánh...) và hình đại diện trên mạng:
/// gameplay chỉ gọi Fire(...), NetPlayerAvatar của máy này nghe và gửi cho mọi người.
/// </summary>
public static class PlayerAnimEvents
{
    /// <summary>(hành động, chạm đích sau bao lâu, cả cú dài bao lâu) - 2 số sau chỉ dùng cho dụng cụ vung.</summary>
    public static event Action<AvatarAction, float, float> Fired;

    /// <summary>Lần cuối đang lau sàn (giữ chuột với cây lau) - để người khác thấy động tác cọ liên tục.</summary>
    public static float LastScrubTime = -10f;

    private static float lastHit = -10f;

    public static void Fire(AvatarAction a, float impactDelay = 0f, float duration = 0f)
    {
        if (a == AvatarAction.Hit)
        {
            // Mèo nhào bột gây sát thương liên tục: không giật người mỗi tick
            if (Time.time - lastHit < 0.8f) return;
            lastHit = Time.time;
        }
        Fired?.Invoke(a, impactDelay, duration);
    }

    public static void Scrubbing() => LastScrubTime = Time.time;
}
