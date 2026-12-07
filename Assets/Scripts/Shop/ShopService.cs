using UnityEngine;

/// <summary>
/// Mua hàng: chơi đơn / host trừ tiền ngay; client xin host (NetWorld ShopBuy), host trừ tiền rồi phát trạng thái xe tải
/// (ví + kho + dòng "ai vừa mua gì") cho cả phòng.
/// </summary>
public static class ShopService
{
    private static int seq;
    private static string lastSeen = "";

    /// <summary>Dòng "X bought Y" mới nhất (để ô mua hàng hiện nhật ký).</summary>
    public static string LastPurchase { get; private set; } = "";
    /// <summary>"seq|X bought Y" - gửi qua mạng.</summary>
    public static string LastPurchaseNet { get; private set; } = "";
    public static event System.Action<string> Purchased;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        seq = 0;
        lastSeen = LastPurchase = LastPurchaseNet = "";
        Purchased = null;
    }

    /// <summary>Người chơi máy này bấm MUA. Trả về lỗi (hiện ngay) hoặc null.</summary>
    public static string Buy(int index)
    {
        string err = CrewStore.CannotBuy(index);
        if (err != null) return err;
        if (NetWorld.IsClient)
        {
            NetWorld.RequestBuy(index);
            return null;
        }
        NetPlayerAvatar me = NetPlayerAvatar.Local;
        return HostBuy(index, me != null ? me.PlayerName : "You");
    }

    /// <summary>Host / chơi đơn: mua thật.</summary>
    public static string HostBuy(int index, string buyer)
    {
        string err = CrewStore.Buy(index);
        if (err != null) return err;
        ShopCatalog.Item it = ShopCatalog.Items[index];
        LastPurchase = $"{buyer} bought {it.name} (-${it.price})";
        LastPurchaseNet = (++seq) + "|" + LastPurchase;
        lastSeen = LastPurchaseNet;
        Purchased?.Invoke(LastPurchase);
        NetWorld.BroadcastLobbyState();
        return null;
    }

    /// <summary>Client: trạng thái xe tải mới tới - có giao dịch mới thì báo.</summary>
    public static void OnNetPurchase(string net)
    {
        if (string.IsNullOrEmpty(net) || net == lastSeen) return;
        lastSeen = net;
        int bar = net.IndexOf('|');
        LastPurchase = bar >= 0 ? net.Substring(bar + 1) : net;
        LastPurchaseNet = net;
        Purchased?.Invoke(LastPurchase);
    }
}
