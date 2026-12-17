using UnityEngine;

/// <summary>
/// Dữ liệu sống qua lần load scene (static). Dùng cho Restart: chơi lại đúng căn nhà vừa chết.
/// </summary>
public static class GameSession
{
    /// <summary>Seed mà LevelGenerator phải dùng ở lần sinh tới (null = theo cài đặt của generator).</summary>
    public static int? PendingSeed;
    public static float? PendingDifficulty;

    /// <summary>Nguyên nhân chết gần nhất (quái gán trước khi gây sát thương).</summary>
    public static string LastDeathCause;

    /// <summary>Số lần chết ở căn nhà hiện tại (Restart giữ nguyên, nhà mới thì về 0).</summary>
    public static int DeathsThisHouse;

    /// <summary>Màn (căn nhà) thứ mấy trong lượt chơi: bắt đầu từ 1, Next House +1, về Main Menu thì reset.</summary>
    public static int LevelNumber = 1;

    /// <summary>Cấp đội: 1 + số căn nhà đã làm xong. Quyết định loại việc được mở (RenovationDirector). Online: lấy theo host.</summary>
    public static int JobLevel = 1;

    /// <summary>Thống kê cả ca làm (từ lúc vào xe tải tới khi về Main Menu) - bảng trắng trong xe hiện.</summary>
    public static int JobsDone, JobsFailed, TotalEarned;

    // ================================================================ Cốt truyện 10 căn nhà đầu (LevelPlan)

    // ================================================================ Lượt chơi vô hạn (LevelPlan)

    /// <summary>Level đang chơi trong lượt (1, 2, 3...); 0 = không theo tiến trình (mở scene thẳng). Online: host gửi kèm JobLevel.</summary>
    public static int ActiveLevel;

    /// <summary>Số level đã xong trong lượt hiện tại. Thua (cả đội gục) hoặc về Main Menu = lượt mới từ level 1.</summary>
    public static int RunCleared;

    /// <summary>Level kế tiếp của lượt.</summary>
    public static int NextLevel => RunCleared + 1;

    /// <summary>JobLevel + level gói trong 1 số nguyên (gửi qua mạng / lưu vào phòng online).</summary>
    public static int NetLevelPacked => Mathf.Clamp(JobLevel, 1, 999) + ActiveLevel * 1000;

    public static void ApplyNetLevel(int packed)
    {
        ActiveLevel = Mathf.Max(0, packed / 1000);
        JobLevel = Mathf.Max(1, packed % 1000);
        if (ActiveLevel > 0) RunCleared = ActiveLevel - 1; // client: cửa hàng mở khóa theo cùng tiến trình với host
    }

    /// <summary>Xong căn nhà: lượt tiến thêm 1 level.</summary>
    public static void OnJobWon()
    {
        if (ActiveLevel > 0) RunCleared = Mathf.Max(RunCleared, ActiveLevel);
    }

    /// <summary>Cả đội gục: hết lượt - về level 1, mất ví và đồ đã mua.</summary>
    public static void OnRunFailed()
    {
        RunCleared = 0;
        CrewStore.Reset();
    }

    /// <summary>Hết ca (về Main Menu): xoá thống kê.</summary>
    public static void EndShift()
    {
        JobsDone = JobsFailed = TotalEarned = 0;
        LevelNumber = 1;
        ActiveLevel = 0;
        RunCleared = 0;
        CrewStore.Reset(); // ví + đồ mua ở cửa hàng chỉ sống trong 1 ca
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        PendingSeed = null;
        PendingDifficulty = null;
        LastDeathCause = null;
        DeathsThisHouse = 0;
        LevelNumber = 1;
        JobsDone = JobsFailed = TotalEarned = 0;
        ActiveLevel = 0;
        RunCleared = 0;
    }

    private static readonly string[] Adjectives =
        { "Whispering", "Crooked", "Hollow", "Rotting", "Silent", "Weeping", "Forgotten", "Crimson", "Creaking", "Sunken", "Shuttered", "Lonely" };
    private static readonly string[] Nouns =
        { "Manor", "Cottage", "Farmhouse", "Villa", "Bungalow", "Townhouse", "Lodge", "Parsonage", "Estate", "Duplex", "Cabin", "Homestead" };

    /// <summary>Tên căn nhà sinh theo seed (cùng seed -> cùng tên), vd "The Crooked Cottage".</summary>
    public static string HouseName(int seed)
    {
        var rng = new System.Random(seed ^ 0x4A11);
        return $"The {Adjectives[rng.Next(Adjectives.Length)]} {Nouns[rng.Next(Nouns.Length)]}";
    }
}
