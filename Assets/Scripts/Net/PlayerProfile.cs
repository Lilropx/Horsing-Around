using UnityEngine;

/// <summary>
/// Tên + màu capsule của người chơi khi chơi online (lưu trong PlayerPrefs trên máy này).
/// Chỉnh ở Main Menu > CO-OP. Màu "AUTO" = theo thứ tự vào phòng.
/// </summary>
public static class PlayerProfile
{
    private const string NameKey = "PlayerName";
    private const string ColorKey = "PlayerColor";
    public const int MaxNameLength = 16;

    public static readonly Color[] Palette =
    {
        new Color(0.95f, 0.55f, 0.15f), // cam
        new Color(0.2f, 0.65f, 0.95f),  // xanh dương
        new Color(0.45f, 0.85f, 0.3f),  // xanh lá
        new Color(0.9f, 0.3f, 0.55f),   // hồng
        new Color(0.95f, 0.85f, 0.2f),  // vàng
        new Color(0.6f, 0.4f, 0.9f),    // tím
        new Color(0.9f, 0.2f, 0.18f),   // đỏ
        new Color(0.2f, 0.85f, 0.8f),   // ngọc
        new Color(0.92f, 0.92f, 0.9f),  // trắng
        new Color(0.25f, 0.25f, 0.28f), // đen
    };

    /// <summary>Bộ màu lông ngựa: đầu, mõm, bờm (+ đuôi).</summary>
    public struct Coat
    {
        public string name;
        public Color head, muzzle, mane;
        public Coat(string n, Color h, Color m, Color mn) { name = n; head = h; muzzle = m; mane = mn; }
    }

    public static readonly Coat[] Coats =
    {
        new Coat("CHESTNUT", new Color(0.545f, 0.29f, 0.169f), new Color(0.725f, 0.522f, 0.376f), new Color(0.227f, 0.137f, 0.082f)),
        new Coat("BAY", new Color(0.42f, 0.22f, 0.12f), new Color(0.3f, 0.18f, 0.12f), new Color(0.08f, 0.06f, 0.05f)),
        new Coat("BLACK", new Color(0.13f, 0.12f, 0.12f), new Color(0.27f, 0.24f, 0.23f), new Color(0.05f, 0.05f, 0.05f)),
        new Coat("PALOMINO", new Color(0.86f, 0.66f, 0.36f), new Color(0.93f, 0.8f, 0.62f), new Color(0.97f, 0.94f, 0.84f)),
        new Coat("GREY", new Color(0.62f, 0.62f, 0.64f), new Color(0.42f, 0.4f, 0.42f), new Color(0.3f, 0.3f, 0.32f)),
        new Coat("WHITE", new Color(0.93f, 0.92f, 0.9f), new Color(0.95f, 0.75f, 0.75f), new Color(0.86f, 0.86f, 0.9f)),
        new Coat("PONY", new Color(0.96f, 0.62f, 0.78f), new Color(1f, 0.83f, 0.9f), new Color(0.56f, 0.3f, 0.82f)),
        new Coat("MINT", new Color(0.55f, 0.88f, 0.75f), new Color(0.82f, 0.97f, 0.9f), new Color(0.2f, 0.45f, 0.85f)),
    };

    public static readonly Color[] PantsColors =
    {
        new Color(0.365f, 0.498f, 0.639f), // jean
        new Color(0.66f, 0.6f, 0.42f),    // kaki
        new Color(0.95f, 0.45f, 0.1f),    // cam phản quang
        new Color(0.7f, 0.15f, 0.12f),    // đỏ
        new Color(0.15f, 0.15f, 0.17f),   // đen
        new Color(0.36f, 0.42f, 0.22f),   // ô liu
        new Color(0.9f, 0.5f, 0.65f),     // hồng
        new Color(0.9f, 0.9f, 0.86f),     // trắng thợ sơn
    };

    private const string CoatKey = "PlayerCoat", PantsKey = "PlayerPants";

    public static int CoatIndex
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(CoatKey, 0), 0, Coats.Length - 1);
        set { PlayerPrefs.SetInt(CoatKey, Mathf.Clamp(value, 0, Coats.Length - 1)); PlayerPrefs.Save(); Changed?.Invoke(); }
    }

    public static int PantsIndex
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(PantsKey, 0), 0, PantsColors.Length - 1);
        set { PlayerPrefs.SetInt(PantsKey, Mathf.Clamp(value, 0, PantsColors.Length - 1)); PlayerPrefs.Save(); Changed?.Invoke(); }
    }

    /// <summary>Đổi tên / màu (menu xem trước cập nhật).</summary>
    public static event System.Action Changed;

    /// <summary>Gói lông + quần vào 1 số để gửi qua mạng.</summary>
    public static int PackLook() => CoatIndex | (PantsIndex << 8);
    public static int CoatOf(int look) => look & 0xFF;
    public static int PantsOf(int look) => (look >> 8) & 0xFF;

    /// <summary>Tên đã đặt (rỗng = dùng "Player N").</summary>
    public static string Name
    {
        get => Clean(PlayerPrefs.GetString(NameKey, ""));
        set { PlayerPrefs.SetString(NameKey, Clean(value)); PlayerPrefs.Save(); }
    }

    /// <summary>Ô màu đã chọn trong Palette, -1 = tự động.</summary>
    public static int ColorIndex
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(ColorKey, -1), -1, Palette.Length - 1);
        set { PlayerPrefs.SetInt(ColorKey, Mathf.Clamp(value, -1, Palette.Length - 1)); PlayerPrefs.Save(); Changed?.Invoke(); }
    }

    public static string NameFor(ulong clientId) => string.IsNullOrEmpty(Name) ? "Player " + (clientId + 1) : FitBytes(Name, 29);

    /// <summary>Cắt cho vừa số byte UTF-8 (FixedString32Bytes chứa tối đa 29 byte; chữ có dấu tốn 2-3 byte).</summary>
    public static string FitBytes(string s, int maxBytes)
    {
        while (!string.IsNullOrEmpty(s) && System.Text.Encoding.UTF8.GetByteCount(s) > maxBytes) s = s.Substring(0, s.Length - 1);
        return s;
    }

    public static Color ColorFor(ulong clientId) =>
        ColorIndex >= 0 ? Palette[ColorIndex] : Palette[(int)(clientId % (ulong)Palette.Length)];

    private static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        s = s.Replace("|", "").Replace("\n", " ").Trim(); // "|" dùng làm dấu tách trong lý do chết
        return s.Length > MaxNameLength ? s.Substring(0, MaxNameLength) : s;
    }
}
