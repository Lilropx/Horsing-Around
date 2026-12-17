using UnityEngine;

/// <summary>
/// Danh mục cửa hàng "HauntMart" (máy tính trong xe tải). Thứ tự mảng = mã gửi qua mạng: chỉ THÊM vào cuối.
///  - Dụng cụ (cũ / mới): mua 1 lần, dùng cả ca - căn nhà nào cũng được giao tới (thùng hàng ở sảnh).
///  - Đồ chống quái + vật tư: dùng 1 lần, giao tới căn nhà kế tiếp rồi hết.
/// Tiền dùng chung cả đội: tiền tạm ứng đầu ca + tiền công các căn nhà - đã tiêu.
/// </summary>
public static class ShopCatalog
{
    public enum Category { OldTool, NewTool, Defense, Supply }

    public class Item
    {
        public string id, name, blurb;
        public int price;
        public Category category;
        /// <summary>Dụng cụ giữ cả ca (true) hay đồ dùng 1 lần cho căn nhà kế (false).</summary>
        public bool permanent;
        /// <summary>Resources path của prefab giao tới nhà ("" = đặc biệt, vd pin).</summary>
        public string prefab;
        /// <summary>Mỗi lần mua được bao nhiêu cái.</summary>
        public int amount = 1;
        public int maxOwned;
    }

    public const int StartingFunds = 150;

    public static readonly Item[] Items =
    {
        new Item { id = "used_hammer", name = "Second-hand Hammer", price = 35, category = Category.OldTool, permanent = true, maxOwned = 3,
            prefab = "Shop/UsedHammer", blurb = "Wobbly head, sticky grip. Swings slow but it's a hammer. An extra one so two people can nail at once." },
        new Item { id = "used_mop", name = "Hand-me-down Mop", price = 30, category = Category.OldTool, permanent = true, maxOwned = 3,
            prefab = "Shop/UsedMop", blurb = "Smells like 1987. Cleans a bit slower than the company mop." },
        new Item { id = "used_sledge", name = "Dented Sledgehammer", price = 60, category = Category.OldTool, permanent = true, maxOwned = 2,
            prefab = "Shop/UsedSledgehammer", blurb = "Heavy, slow, and a little bent. Still knocks walls down." },
        new Item { id = "pro_hammer", name = "ProStrike Hammer", price = 180, category = Category.NewTool, permanent = true, maxOwned = 2,
            prefab = "Shop/ProHammer", blurb = "Fibreglass handle, magnetic head. Swings fast and sinks nails TWO notches per hit." },
        new Item { id = "turbo_mop", name = "TurboMop 3000", price = 160, category = Category.NewTool, permanent = true, maxOwned = 2,
            prefab = "Shop/TurboMop", blurb = "Wider head, microfibre strands. Scrubs stains more than twice as fast." },
        new Item { id = "batteries", name = "Battery 3-pack", price = 25, category = Category.Supply, amount = 3, maxOwned = 9,
            prefab = "", blurb = "Three flashlight batteries waiting in the delivery crate." },
        new Item { id = "flashbang", name = "Flashbang", price = 70, category = Category.Defense, maxOwned = 4,
            prefab = "Shop/Flashbang", blurb = "Throw it, look away. Blinds and stuns every monster that sees the flash. Banishes shadows. VERY loud." },
        new Item { id = "holy_water", name = "Holy Water", price = 55, category = Category.Defense, maxOwned = 4,
            prefab = "Shop/HolyWater", blurb = "Smash it at a monster's feet. Anything in the splash runs away for a while." },
        new Item { id = "crucifix", name = "Blessed Crucifix", price = 120, category = Category.Defense, maxOwned = 2,
            prefab = "Shop/Crucifix", blurb = "Hold [Left Click] to raise it: monsters in front of you back off. Its faith runs out after ~10 s of use." },
        new Item { id = "air_horn", name = "Air Horn", price = 45, category = Category.Defense, maxOwned = 4,
            prefab = "Shop/AirHorn", blurb = "3 blasts. Scares nearby monsters off for a few seconds... and tells the whole house where you are." },
        new Item { id = "bug_spray", name = "KILL-IT Bug Spray", price = 60, category = Category.Defense, maxOwned = 4,
            prefab = "Shop/BugSpray", blurb = "Hold [Left Click] to spray. Knocks bugs off walls and flips them on their backs. Spray long enough and they stay down. Useless on anything without six legs." },
    };

    public static int IndexOf(string id)
    {
        for (int i = 0; i < Items.Length; i++) if (Items[i].id == id) return i;
        return -1;
    }

    public static string CategoryName(Category c)
    {
        switch (c)
        {
            case Category.OldTool: return "USED TOOLS";
            case Category.NewTool: return "NEW TOOLS";
            case Category.Defense: return "MONSTER DEFENSE";
            default: return "SUPPLIES";
        }
    }
}

/// <summary>
/// Ví + kho của đội trong 1 ca làm (static, sống qua đổi scene). Online: HOST giữ bản gốc, client nhận bản sao qua
/// trạng thái xe tải (NetWorld LobbyState) - mọi máy có cùng danh sách trước khi sinh nhà -> thùng hàng giống hệt nhau.
/// </summary>
public static class CrewStore
{
    public static int Spent;
    /// <summary>Số dụng cụ đã sở hữu (permanent) hoặc đang chờ giao (dùng 1 lần), theo chỉ số trong ShopCatalog.</summary>
    public static readonly int[] Counts = new int[ShopCatalog.Items.Length];
    /// <summary>Client: số tiền host báo về (-1 = chưa có, tự tính).</summary>
    public static int NetWallet = -1;

    public static event System.Action Changed;

    public static int Wallet => NetWorld.IsClient && NetWallet >= 0 ? NetWallet : ShopCatalog.StartingFunds + GameSession.TotalEarned - Spent;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => Reset();

    public static void Reset()
    {
        Spent = 0;
        NetWallet = -1;
        System.Array.Clear(Counts, 0, Counts.Length);
        Changed?.Invoke();
    }

    /// <summary>Lý do không mua được (null = mua được).</summary>
    public static string CannotBuy(int index)
    {
        if (index < 0 || index >= ShopCatalog.Items.Length) return "Unknown item";
        ShopCatalog.Item it = ShopCatalog.Items[index];
        int unlock = LevelPlan.ShopUnlockLevel(it.id);
        if (GameSession.RunCleared < unlock) return $"Unlocks after level {unlock}";
        if (Counts[index] >= it.maxOwned) return it.permanent ? "Already own the max" : "Crate is full of these";
        if (Wallet < it.price) return "Not enough money";
        return null;
    }

    /// <summary>Host / chơi đơn: trừ tiền, thêm vào kho. Trả về lý do lỗi hoặc null.</summary>
    public static string Buy(int index)
    {
        string err = CannotBuy(index);
        if (err != null) return err;
        Spent += ShopCatalog.Items[index].price;
        Counts[index] += 1;
        Changed?.Invoke();
        return null;
    }

    /// <summary>Đồ dùng 1 lần đã được giao vào nhà: xoá khỏi kho (mọi máy làm giống nhau lúc sinh nhà).</summary>
    public static void ClearConsumables()
    {
        for (int i = 0; i < Counts.Length; i++) if (!ShopCatalog.Items[i].permanent) Counts[i] = 0;
        Changed?.Invoke();
    }

    public static void ReadNet(int wallet, int[] counts)
    {
        NetWallet = wallet;
        for (int i = 0; i < Counts.Length && i < counts.Length; i++) Counts[i] = counts[i];
        Changed?.Invoke();
    }

    public static void RaiseChanged() => Changed?.Invoke();
}
