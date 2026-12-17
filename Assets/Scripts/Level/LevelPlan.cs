using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tiến trình level VÔ HẠN, độ khó tăng dần (kiểu "run"): mỗi lần làm xong căn nhà thì sang level kế tiếp khó hơn;
/// cả đội gục = hết lượt, quay về level 1 (ví + đồ mua cũng mất). Xe tải giữa 2 level = trạm nghỉ + cửa hàng.
///
///  - L1–L15 (Giai đoạn "Làm quen", thiết kế tay; mỗi quái trong 9 loại có 1 nhà giới thiệu riêng): mỗi căn nhà dạy đúng 1 điều mới theo Level Design Framework
///    (Purpose, Dominant Feature, Challenge, Space, Encounter, Support, Outcome, Reward). Tài liệu: "Horsing Around —
///    Level Documentation" mục 5–6.
///  - L16+ (sinh theo công thức): độ khó, số phòng, ngân sách quái, tiền mục tiêu tăng dần theo răng cưa;
///    cứ 5 level có 1 nhà "cao trào" (mất điện cả nhà), level ngay sau đó dịu xuống một chút.
/// Nhà vẫn sinh thủ tục theo seed; công thức của level quyết định số phòng, loại việc, quái, vùng mất điện, tiền mục tiêu.
/// Online: số level đi kèm JobLevel (GameSession.NetLevelPacked) nên client sinh đúng căn nhà như host.
/// </summary>
public static class LevelPlan
{
    [Flags]
    public enum Chore
    {
        None = 0,
        Dirt = 1 << 0, Bulbs = 1 << 1, Trash = 1 << 2, Windows = 1 << 3, Boards = 1 << 4,
        Paint = 1 << 5, Panels = 1 << 6, Shapes = 1 << 7, Walls = 1 << 8, Breach = 1 << 9,
        All = (1 << 10) - 1,
    }

    /// <summary>Vùng mất điện khi vào nhà (đèn bị "phá", bật lại bằng cầu dao).</summary>
    public enum Darkness { None, FarHalf, FuseZone, Blackout }

    public class Recipe
    {
        public int number;
        public string house;        // tên căn nhà (null = tên sinh theo seed)
        public string stage;        // Tutorial / Unlock / Combine / Rest / Expand / Challenge / Run
        public string statement;    // Level statement (hiện khi vào nhà)
        public float difficulty;
        public int rooms;
        public Chore chores = Chore.All;
        public Chore newChores;     // việc mới mở ở level này (luôn có ít nhất 1, số lượng ~60%)
        public string[] monsters;   // tên prefab quái; null = bốc theo ngân sách (monsterBudget)
        public int monsterBudget;   // L11+: tổng số quái (để hiển thị roadmap); MonsterDirector xếp theo tierSlots
        /// <summary>L11+: số suất quái theo cấp [dễ, trung bình, khó] (Shade luôn có thêm, không tính). Null = dùng monsters / ngân sách.</summary>
        public int[] tierSlots;
        public string nearFuse;     // quái này neo ở phòng cầu dao
        public Darkness darkness;
        public float moneyGoal = 1f; // tỉ lệ tổng giá trị việc phải đạt; < 1 = phần còn lại là việc tùy chọn (thưởng thêm)
        public float shadeGrace = 20f;
        public int minHidingSpots;
        public int nailHazards;     // đinh gỉ trên sàn (gây chảy máu)
        public int pay;             // tiền công ước tính trên tờ hợp đồng
        public string unlocks;      // đồ mở khóa sau khi xong level này

        /// <summary>
        /// Số việc tối thiểu theo loại (playtest 15/12/2026: màn dạy một việc / một quái phải có đủ việc đó để thấy rõ).
        /// Loại có trong công thức mà không ghi ở đây: tối thiểu 1.
        /// </summary>
        public (Chore chore, int count)[] minTasks;
        /// <summary>Hệ số khối lượng việc (xác suất mỗi chỗ có việc và số lượng việc vặt). &lt; 1 = nhà nhẹ việc hơn.</summary>
        public float taskScale = 1f;

        public bool Has(Chore c) => (chores & c) != 0;
        public bool IsNew(Chore c) => (newChores & c) != 0;

        /// <summary>Số việc tối thiểu của loại 'c' (0 nếu công thức không có loại này).</summary>
        public int MinTasks(Chore c)
        {
            if (!Has(c)) return 0;
            if (minTasks != null)
                foreach (var (chore, count) in minTasks)
                    if (chore == c) return Mathf.Max(1, count);
            return 1;
        }

        /// <summary>Đồng hồ ca làm (giây): hết giờ thì đèn tắt dần, tắt hết thì Shade săn (HouseClock).</summary>
        public float TimeLimit => TimeLimitFor(rooms, difficulty);
    }

    /// <summary>
    /// Thời gian ca làm: 5 phút + 1,5 phút mỗi phòng, rút ngắn tới 20% khi độ khó lên 1, làm tròn 30 giây.
    /// L1 (5 phòng) 12:30 · L10 (9 phòng, 0.45) 16:00 · L50 (12 phòng, 1.0) 18:30.
    /// </summary>
    public static float TimeLimitFor(int rooms, float difficulty)
    {
        float t = (300f + 90f * Mathf.Max(1, rooms)) * (1f - 0.2f * Mathf.Clamp01(difficulty));
        return Mathf.Round(t / 30f) * 30f;
    }

    private const Chore Basic = Chore.Dirt | Chore.Bulbs;

    /// <summary>Giai đoạn làm quen: 15 căn nhà thiết kế tay (Unlock = giới thiệu 1 quái / 1 việc mới, Combine = ghép 2 thứ đã học, Rest = nghỉ, Challenge = tổng hợp).</summary>
    public static readonly Recipe[] Onboarding =
    {
        new Recipe { number = 1, house = "The Baker's Cottage", stage = "Tutorial",
            statement = "Clean the little cottage and keep the Baker Cat happy - but don't overdo it.",
            difficulty = 0.05f, rooms = 5, chores = Basic,
            monsters = new[] { "BakerCat" }, pay = 130, unlocks = "Battery 3-pack",
            minTasks = new[] { (Chore.Dirt, 6), (Chore.Bulbs, 3) } }, // GDD: 6 vết bẩn + 3 bóng đèn

        new Recipe { number = 2, house = "The Blackout House", stage = "Tutorial",
            statement = "Half the house has no power. Haul the trash - and don't linger in the dark.",
            difficulty = 0.10f, rooms = 6, chores = Basic | Chore.Trash, newChores = Chore.Trash,
            monsters = new[] { "Shade" }, darkness = Darkness.FarHalf, shadeGrace = 30f, pay = 150, unlocks = "Old mop & hammer" },

        new Recipe { number = 3, house = "The Crawling Manor", stage = "Unlock",
            statement = "Fix the windows and floorboards. Something lives on the ceiling - don't shine your light on it.",
            difficulty = 0.15f, rooms = 6, chores = Chore.Dirt | Chore.Windows | Chore.Boards, newChores = Chore.Windows | Chore.Boards,
            monsters = new[] { "GiantRoach" }, pay = 170, unlocks = "Bug spray",
            minTasks = new[] { (Chore.Windows, 3), (Chore.Boards, 3) }, taskScale = 0.5f }, // màn giới thiệu cửa sổ + ván sàn: đủ 3+3 để luyện, bớt vết bẩn (playtest: $240 so với GDD ~$170)

        // MỚI: Bụi Bông (dễ) - phá việc, không giết. Nhà toàn việc lau chùi để thấy rõ vết sạch bị bôi bẩn lại; cây lau quét tan cả bầy.
        new Recipe { number = 4, house = "The Dusty Den", stage = "Unlock",
            statement = "Little dust bunnies keep undoing your cleaning. Sweep them up with the mop.",
            difficulty = 0.18f, rooms = 6, chores = Basic | Chore.Trash,
            monsters = new[] { "DustBunny" }, pay = 180, unlocks = "-",
            minTasks = new[] { (Chore.Dirt, 10) } }, // dạy Dust Bunny bôi bẩn lại: cần nhiều vết bẩn

        new Recipe { number = 5, house = "The Two-Light House", stage = "Combine",
            statement = "Shine at what hides in the dark. Never at what crawls on the ceiling.",
            difficulty = 0.22f, rooms = 7, chores = Basic | Chore.Trash | Chore.Windows | Chore.Boards,
            monsters = new[] { "Shade", "GiantRoach" }, nearFuse = "GiantRoach", darkness = Darkness.FuseZone, pay = 190, unlocks = "-",
            taskScale = 0.55f }, // màn kết hợp không có việc mới: giữ khối lượng gần L4 (playtest: 27 việc, $435 là quá tải)

        new Recipe { number = 6, house = "The Quiet Workshop", stage = "Unlock",
            statement = "Patch and paint the walls - quietly. The old worker is blind, not deaf.",
            difficulty = 0.26f, rooms = 7, chores = Chore.Dirt | Chore.Windows | Chore.Paint | Chore.Panels, newChores = Chore.Paint | Chore.Panels,
            monsters = new[] { "BlindWorker" }, minHidingSpots = 2, pay = 210, unlocks = "Air horn" },

        // MỚI: Hàng Xóm Tò Mò (dễ) đặt vào nhà nghỉ - áp lực nhẹ "đừng đứng không", nhà nhiều cửa sổ để hắn có chỗ ló mặt.
        new Recipe { number = 7, house = "The Sunny Bungalow", stage = "Rest",
            statement = "An easy day - but the neighbour hates loafers. Keep busy near the windows.",
            difficulty = 0.14f, rooms = 5, chores = Basic | Chore.Trash | Chore.Windows,
            monsters = new[] { "BakerCat", "NosyNeighbor" }, moneyGoal = 0.7f, pay = 200, unlocks = "Old sledgehammer" },

        new Recipe { number = 8, house = "The Walled-Up Villa", stage = "Expand",
            statement = "Smash through the blocking walls - every swing echoes through the house.",
            difficulty = 0.30f, rooms = 8, chores = Chore.Dirt | Chore.Panels | Chore.Shapes | Chore.Walls | Chore.Paint, newChores = Chore.Shapes | Chore.Walls,
            monsters = new[] { "BlindWorker", "Shade" }, minHidingSpots = 2, pay = 240, unlocks = "Holy water" },

        new Recipe { number = 9, house = "The Floorboard Estate", stage = "Unlock",
            statement = "Mind the rusty nails. If you bleed, stop running - something below can smell it.",
            difficulty = 0.34f, rooms = 8, chores = Basic | Chore.Trash | Chore.Windows | Chore.Boards,
            monsters = new[] { "FloorShark" }, minHidingSpots = 3, nailHazards = 4, pay = 260, unlocks = "Flashbang" },

        // MỚI: Bướm Đèn (trung bình). Nửa nhà mất điện để buộc phải bật đèn pin -> thấy bướm bị đèn hút, học cách tắt đèn / phủi.
        new Recipe { number = 10, house = "The Lantern House", stage = "Unlock",
            statement = "Half the lights are out, and the moths love your flashlight. Brush them off - or switch it off.",
            difficulty = 0.36f, rooms = 7, chores = Basic | Chore.Windows | Chore.Paint,
            monsters = new[] { "LampMoth" }, darkness = Darkness.FarHalf, pay = 270, unlocks = "-" },

        new Recipe { number = 11, house = "The Easygoing Lodge", stage = "Rest",
            statement = "Plenty of work, plenty of pay. How much you take home is up to you.",
            difficulty = 0.28f, rooms = 7, chores = Basic | Chore.Trash | Chore.Windows | Chore.Boards | Chore.Paint | Chore.Panels,
            monsters = new[] { "BakerCat", "DustBunny" }, moneyGoal = 0.65f, pay = 280, unlocks = "TurboMop & ProStrike",
            minTasks = new[] { (Chore.Dirt, 8) } }, // có Dust Bunny: đủ vết bẩn để nó có việc phá

        // MỚI: Kẻ Dưới Tấm Phủ (khó). Nhà đầy đồ phủ vải; ở chung với đồng đội thì kéo nhau ra được, đi một mình là nguy.
        new Recipe { number = 12, house = "The Dust-Sheet Mansion", stage = "Unlock",
            statement = "Every chair here is under a dust sheet. One of them is breathing. Don't linger next to them.",
            difficulty = 0.40f, rooms = 8, chores = Chore.Dirt | Chore.Windows | Chore.Paint | Chore.Panels | Chore.Trash,
            monsters = new[] { "SheetLurker" }, minHidingSpots = 2, pay = 300, unlocks = "-" },

        // MỚI: kết hợp hai quái "ánh sáng" mâu thuẫn nhau: Shade cần ánh sáng để tránh, Bướm Đèn bị ánh sáng hút tới.
        new Recipe { number = 13, house = "The Moth-Light Hall", stage = "Combine",
            statement = "Light keeps the dark at bay - and draws the moths. Choose when to shine.",
            difficulty = 0.42f, rooms = 8, chores = Basic | Chore.Trash | Chore.Windows | Chore.Boards | Chore.Panels,
            monsters = new[] { "Shade", "LampMoth" }, nearFuse = "LampMoth", darkness = Darkness.FuseZone, pay = 320, unlocks = "-" },

        // MỚI: nhà nghỉ trước thử thách - toàn quái dễ, không quái giết người.
        new Recipe { number = 14, house = "The Quiet Retreat", stage = "Rest",
            statement = "A calm house before the storm. Stock up, keep moving, finish what you like.",
            difficulty = 0.32f, rooms = 7, chores = Chore.All & ~Chore.Breach,
            monsters = new[] { "BakerCat", "NosyNeighbor", "DustBunny" }, moneyGoal = 0.7f, pay = 300, unlocks = "-",
            taskScale = 0.55f }, // màn nghỉ: playtest thấy 30 việc ($545), nặng nhất giai đoạn 1 -> giảm

        new Recipe { number = 15, house = "The Storm Night Manor", stage = "Challenge",
            statement = "The storm cut the power. Reach the fuse box in the dark - without making a sound. Mind the covered furniture.",
            difficulty = 0.48f, rooms = 9, chores = Chore.Dirt | Chore.Windows | Chore.Panels | Chore.Walls | Chore.Breach, newChores = Chore.Breach,
            monsters = new[] { "Shade", "BlindWorker", "SheetLurker" }, nearFuse = "BlindWorker", darkness = Darkness.Blackout, shadeGrace = 25f, minHidingSpots = 3,
            pay = 400, unlocks = "Blessed crucifix" },
    };

    public static int OnboardingCount => Onboarding.Length;

    private static readonly Dictionary<int, Recipe> generated = new Dictionary<int, Recipe>();

    /// <summary>Công thức của level n (1 = căn nhà đầu tiên của lượt chơi). Vô hạn.</summary>
    public static Recipe Get(int n)
    {
        if (n < 1) return null;
        if (n <= Onboarding.Length) return Onboarding[n - 1];
        if (!generated.TryGetValue(n, out Recipe r)) generated[n] = r = Generate(n);
        return r;
    }

    /// <summary>
    /// L16+: tăng dần theo răng cưa, kéo dài suốt 50 level (không chạm trần sớm). k = level - 15.
    ///  - Độ khó nền tiệm cận: 0.45 + 0.55 * (1 - e^(-k/18)) (L20 ~0.69, L30 ~0.82, L50 ~0.94); level chia hết cho 5 = cao trào
    ///    (+0.06, mất điện cả nhà), level ngay sau dịu (-0.05).
    ///  - Phòng 8 + k/8 (tối đa 12 ở L42), ngân sách quái 3 + k/5 (+1 cao trào, tối đa 10), tiền mục tiêu 85% + 0.4%k (100% ở L48).
    /// </summary>
    public static float BaseDifficulty(int k) => 0.45f + 0.55f * (1f - Mathf.Exp(-k / 18f));

    private static Recipe Generate(int n)
    {
        int k = n - Onboarding.Length;
        bool climax = n % 5 == 0, breather = n % 5 == 1;
        float d = Mathf.Clamp01(BaseDifficulty(k) + (climax ? 0.06f : 0f) - (breather ? 0.05f : 0f));
        return new Recipe
        {
            number = n,
            stage = climax ? "Climax" : breather ? "Breather" : "Run",
            statement = climax ? "Storm night: the whole house is dark. Find the fuse box first."
                      : breather ? "A calmer house - stock up and catch your breath."
                      : "The deeper the job, the worse the house.",
            difficulty = d,
            rooms = Mathf.Min(12, 8 + k / 8),
            chores = Chore.All,
            monsters = null,
            tierSlots = TierSlots(n, climax),
            monsterBudget = Total(TierSlots(n, climax)) + 1, // + Shade
            darkness = climax ? Darkness.Blackout : Darkness.None,
            moneyGoal = Mathf.Min(1f, 0.85f + 0.004f * k),
            minHidingSpots = 3,
            nailHazards = k >= 5 && n % 3 == 0 ? 2 : 0,
            pay = Mathf.RoundToInt((400f + 30f * k) / 10f) * 10,
            unlocks = "-",
        };
    }

    /// <summary>
    /// Suất quái theo cấp kiểu R.E.P.O. (dễ / trung bình / khó), không tính Shade (luật môi trường, luôn có):
    ///  L16-20: 1/1/1 · L21-30: 2/1/1 · L31-40: 2/2/1 · L41-50: 2/2/2 · L51+: 3/2/2 · level cao trào (chia hết cho 5): +1 dễ.
    /// </summary>
    public static int[] TierSlots(int n, bool climax)
    {
        int[] s = n <= 20 ? new[] { 1, 1, 1 } : n <= 30 ? new[] { 2, 1, 1 } : n <= 40 ? new[] { 2, 2, 1 } : n <= 50 ? new[] { 2, 2, 2 } : new[] { 3, 2, 2 };
        if (climax) s[0]++;
        return s;
    }

    private static int Total(int[] s) => s[0] + s[1] + s[2];

    /// <summary>Căn nhà đang chơi (null = không theo tiến trình, vd. mở scene thẳng trong Editor).</summary>
    public static Recipe Active => Application.isPlaying ? Get(GameSession.ActiveLevel) : null;

    /// <summary>Cấp đội cho RenovationDirector (chỉ còn dùng cho thông báo): L1..L15 theo level, sau đó mở hết.</summary>
    public static int JobLevelFor(int n) => n >= 15 ? 6 : n >= 8 ? 5 : n >= 6 ? 4 : n >= 3 ? 3 : n >= 2 ? 2 : 1;

    // ================================================================ Cửa hàng mở dần theo level đã xong trong lượt

    public static int ShopUnlockLevel(string itemId)
    {
        switch (itemId)
        {
            case "batteries": return 1;
            case "used_mop": case "used_hammer": return 2;
            case "bug_spray": return 3;
            case "air_horn": return 6;
            case "used_sledge": return 7;
            case "holy_water": return 8;
            case "flashbang": return 9;
            case "turbo_mop": case "pro_hammer": return 11;
            case "crucifix": return 15;
            default: return 0;
        }
    }

    public static bool ShopUnlocked(string itemId) => GameSession.RunCleared >= ShopUnlockLevel(itemId);
}
