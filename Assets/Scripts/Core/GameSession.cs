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

    /// <summary>Hết ca (về Main Menu): xoá thống kê.</summary>
    public static void EndShift()
    {
        JobsDone = JobsFailed = TotalEarned = 0;
        LevelNumber = 1;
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
