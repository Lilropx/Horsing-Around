using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Một người chơi mà quái có thể nhắm tới. Quái (chỉ chạy ở host khi online) KHÔNG đụng trực tiếp vào component của
/// người chơi nữa mà đi qua lớp này:
///  - LocalPlayerTarget: người chơi góc nhìn thứ nhất của máy này (chơi đơn, hoặc host).
///  - RemotePlayerTarget: capsule của một client (trên máy host) - đọc trạng thái từ NetworkVariable, hành động gửi RPC.
/// </summary>
public abstract class PlayerTarget : MonoBehaviour
{
    public static readonly List<PlayerTarget> All = new List<PlayerTarget>();

    protected virtual void OnEnable() => All.Add(this);
    protected virtual void OnDisable() => All.Remove(this);

    /// <summary>Người chơi của chính máy này.</summary>
    public abstract bool IsLocal { get; }
    /// <summary>NGO client id (chơi đơn = 0).</summary>
    public abstract ulong ClientId { get; }
    public abstract bool IsAlive { get; }
    public abstract bool IsHidden { get; }
    /// <summary>Tủ đang trốn (null nếu không trốn).</summary>
    public abstract HidingSpot Spot { get; }
    public abstract bool IsBleeding { get; }
    /// <summary>Vị trí mắt + hướng nhìn (quái tàng hình chọn chỗ hiện ngoài tầm nhìn, kiểm tra bị đèn pin chiếu).</summary>
    public abstract Vector3 EyePosition { get; }
    public abstract Vector3 ViewForward { get; }
    public abstract float Sanity01 { get; }
    /// <summary>Đang ngồi / đi khẽ (tầm nhìn của quái thu hẹp, phải nhìn lâu hơn mới phát hiện - MonsterBase.Sees).</summary>
    public abstract bool IsCrouching { get; }

    /// <summary>Đang cầm cây lau (quét tan Bụi Bông).</summary>
    public bool HoldsMop
    {
        get
        {
            if (IsLocal)
            {
                PlayerInteract pi = GetComponent<PlayerInteract>();
                GameObject held = pi != null ? pi.HeldObject : null;
                return held != null && held.GetComponent<MopTool>() != null;
            }
            if (TryGetComponent(out NetPlayerAvatar a) && a.HeldItemId >= 0)
            {
                PickableItem it = WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, a.HeldItemId);
                return it != null && it.GetComponent<MopTool>() != null;
            }
            return false;
        }
    }

    /// <summary>(Host) Bướm Đèn bám / rời mặt người này: bật lớp che màn hình ở máy của họ.</summary>
    public void SetMoths(bool on)
    {
        if (IsLocal) MothCover.Set(gameObject, on);
        else if (TryGetComponent(out NetPlayerAvatar a) && a.IsSpawned) a.MothRpc(on);
    }

    public Vector3 Position => transform.position;
    public Vector3 Forward => Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
    public bool InSafeRoom => SafeRoom.Contains(Position);

    /// <summary>Gây sát thương (killer = quái gây ra; dùng cho cảnh chết riêng của người bị giết).</summary>
    public abstract void Damage(float amount, string cause, MonsterBase killer);
    public abstract void Kill(string cause, MonsterBase killer);
    /// <summary>Bị trói / đè (thanh giãy). Kết quả trả về qua callback (có thể trễ một nhịp mạng).</summary>
    public abstract bool Restrain(string message, float time, int presses, float dps, Action onEscaped, Action onFailed);

    /// <summary>Gỡ trói ngay như thể người đó vừa giãy thoát (đồ chống quái xua con quái đang giữ người).</summary>
    public abstract void FreeFromRestraint();
    public abstract bool IsIlluminating(Vector3 point, LayerMask occluders);
    public abstract void DrainFlashlight(float amount);
    public abstract void DamageSanity(float amount);
    /// <summary>Thông báo trên màn hình của người chơi này.</summary>
    public abstract void Toast(string message, float duration = 3f);
    /// <summary>Choáng (trúng đồ ném): sao xoay trên đầu, camera lắc, đi chậm.</summary>
    public abstract void Stun(float duration);

    /// <summary>Người chơi gần điểm này nhất (null nếu không có ai sống).</summary>
    public static PlayerTarget Nearest(Vector3 p, bool aliveOnly = true, bool preferVisible = false)
    {
        if (preferVisible)
        {
            // Ưu tiên người không trốn trong tủ; ai cũng trốn thì mới tính người trốn
            PlayerTarget v = NearestCore(p, aliveOnly, true);
            if (v != null) return v;
        }
        return NearestCore(p, aliveOnly, false);
    }

    private static PlayerTarget NearestCore(Vector3 p, bool aliveOnly, bool visibleOnly)
    {
        PlayerTarget best = null;
        float bestD = float.PositiveInfinity;
        foreach (PlayerTarget t in All)
        {
            if (t == null || (aliveOnly && !t.IsAlive) || (visibleOnly && t.IsHidden)) continue;
            float d = (t.Position - p).sqrMagnitude;
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }

    public static PlayerTarget ForClient(ulong clientId)
    {
        foreach (PlayerTarget t in All)
            if (t != null && t.ClientId == clientId) return t;
        return null;
    }

    public static PlayerTarget LocalTarget
    {
        get
        {
            foreach (PlayerTarget t in All) if (t != null && t.IsLocal) return t;
            return null;
        }
    }
}
