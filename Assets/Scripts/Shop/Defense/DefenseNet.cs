using UnityEngine;

/// <summary>Đồ ném có ngòi (flashbang, nước thánh): kích hoạt khi rời tay người ném.</summary>
public interface IArmable
{
    /// <summary>Host / chơi đơn: bắt đầu đếm ngòi / chờ va chạm.</summary>
    void Arm(ulong thrower);
}

/// <summary>
/// Định tuyến tác dụng của đồ chống quái: quái chỉ chạy ở HOST (chơi đơn = máy này), hiệu ứng chạy ở mọi máy.
/// </summary>
public static class DefenseNet
{
    /// <summary>Xua quái quanh 'pos' (client nhờ host).</summary>
    public static void Repel(Vector3 pos, float radius, float duration, MonsterBase.RepelKind kind, bool needSight, Vector3 dir = default, float cone = 0f)
    {
        if (NetWorld.IsClient) NetWorld.RequestRepel(pos, radius, duration, kind, needSight, dir, cone);
        else MonsterBase.RepelArea(pos, radius, duration, kind, needSight, dir, cone);
    }

    /// <summary>Phát hiệu ứng ở máy này + cả phòng.</summary>
    public static void Fx(ShopFx.Kind kind, Vector3 pos)
    {
        ShopFx.Play(kind, pos);
        NetWorld.ShareItemFx(kind, pos);
    }

    /// <summary>Món đồ vừa rời tay (thả / ném): có ngòi thì kích hoạt ở máy giữ vật lý.</summary>
    public static void OnReleased(GameObject obj, bool thrown)
    {
        if (obj == null || !thrown || !obj.TryGetComponent(out IArmable arm)) return;
        if (NetWorld.IsClient) NetWorld.RequestItemUse(obj, NetWorld.UseArm);
        else arm.Arm(NetWorld.LocalClientId);
    }

    /// <summary>Dùng hết món đồ đang cầm: huỷ ở mọi máy (online qua host).</summary>
    public static void Consume(GameObject obj)
    {
        if (obj == null) return;
        PlayerInteract pi = Object.FindFirstObjectByType<PlayerInteract>();
        if (NetWorld.IsClient && NetWorld.RequestItemUse(obj, NetWorld.UseConsume))
        {
            if (pi != null) pi.RemoveFromInventory(obj);
            obj.SetActive(false); // host huỷ rồi báo ItemGone
            return;
        }
        if (pi != null) pi.RemoveFromInventory(obj);
        Object.Destroy(obj);
    }

    /// <summary>Huỷ món đồ nằm ngoài tay (đã nổ) - host / chơi đơn.</summary>
    public static void DestroyLoose(GameObject obj)
    {
        if (obj == null || NetWorld.IsClient) return;
        PlayerInteract pi = Object.FindFirstObjectByType<PlayerInteract>();
        if (pi != null) pi.RemoveFromInventory(obj);
        Object.Destroy(obj);
    }
}
