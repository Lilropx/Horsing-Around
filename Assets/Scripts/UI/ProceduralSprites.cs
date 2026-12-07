using System;
using UnityEngine;

/// <summary>
/// Sprite vẽ bằng code (không cần file ảnh) cho các màn hình Loading / Win / Lose.
/// Vẽ bằng hàm khoảng cách (SDF): âm = bên trong hình. Có khử răng cưa. Tạo một lần rồi cache.
/// </summary>
public static class ProceduralSprites
{
    private static Sprite circle, softCircle, vignette, house, hammer, stampFrame, roundRect, whiteVignette, ring, arcWedge;

    /// <summary>Viền mép màn hình màu TRẮNG (nhuộm bằng Image.color), giữa trong suốt.</summary>
    public static Sprite WhiteVignette => whiteVignette != null ? whiteVignette : whiteVignette = MakeAlpha(128, p =>
    {
        Vector2 q = (p - new Vector2(64, 64)) / 64f;
        float d = Mathf.Sqrt(q.x * q.x * 0.8f + q.y * q.y * 1.1f);
        float a = Mathf.Clamp01((d - 0.62f) / 0.5f);
        return a * a;
    });

    /// <summary>Vòng tròn mảnh (viền quanh tâm ngắm).</summary>
    public static Sprite Ring => ring != null ? ring : ring = Make(128, p => Mathf.Abs(Vector2.Distance(p, new Vector2(64, 64)) - 58f) - 3f);

    /// <summary>Cung tròn ~70 độ ở phía trên (đặt quanh tâm ngắm rồi xoay để chỉ hướng). Pivot ở tâm vòng tròn.</summary>
    public static Sprite ArcWedge => arcWedge != null ? arcWedge : arcWedge = Make(128, p =>
    {
        Vector2 c = new Vector2(64, 64);
        Vector2 v = p - c;
        float ringD = Mathf.Abs(v.magnitude - 54f) - 6f;
        float ang = Mathf.Abs(Mathf.Atan2(v.x, v.y)) * Mathf.Rad2Deg; // 0 = hướng lên
        float angD = (ang - 35f) * v.magnitude * Mathf.Deg2Rad;
        return Mathf.Max(ringD, angD);
    });

    /// <summary>Hình tròn trắng đặc.</summary>
    public static Sprite Circle => circle != null ? circle : circle = Make(64, p => Vector2.Distance(p, new Vector2(32, 32)) - 30f);

    /// <summary>Đốm tròn mờ dần ra mép (bụi, ánh sáng).</summary>
    public static Sprite SoftCircle => softCircle != null ? softCircle : softCircle = MakeAlpha(64, p =>
        Mathf.Clamp01(1f - Vector2.Distance(p, new Vector2(32, 32)) / 32f));

    /// <summary>Viền tối mép màn hình (giữa trong suốt).</summary>
    public static Sprite Vignette => vignette != null ? vignette : vignette = MakeAlpha(128, p =>
    {
        float d = Vector2.Distance(p, new Vector2(64, 64)) / 64f;
        return Mathf.Clamp01((d - 0.45f) / 0.6f);
    }, 0f);

    /// <summary>Hình chữ nhật bo góc trắng (nền nút, thanh tiến độ). Dùng 9-slice.</summary>
    public static Sprite RoundRect => roundRect != null ? roundRect : roundRect = Make(48, p => Box(p, new Vector2(24, 24), new Vector2(22, 22), 10f), new Vector4(14, 14, 14, 14));

    /// <summary>Khung con dấu "SOLD" (viền chữ nhật bo góc, giữa rỗng). Dùng 9-slice.</summary>
    public static Sprite StampFrame => stampFrame != null ? stampFrame : stampFrame = Make(64, p =>
    {
        float outer = Box(p, new Vector2(32, 32), new Vector2(30, 30), 8f);
        float inner = Box(p, new Vector2(32, 32), new Vector2(23, 23), 4f);
        return Mathf.Max(outer, -inner);
    }, new Vector4(20, 20, 20, 20));

    /// <summary>Ngôi nhà: thân + mái + cửa + cửa sổ (cửa sổ là lỗ trống).</summary>
    public static Sprite House => house != null ? house : house = Make(128, p =>
    {
        float body = Box(p, new Vector2(64, 42), new Vector2(38, 30), 2f);
        float roof = Triangle(p, new Vector2(14, 70), new Vector2(114, 70), new Vector2(64, 112));
        float chimney = Box(p, new Vector2(92, 92), new Vector2(7, 14), 1f);
        float shape = Mathf.Min(Mathf.Min(body, roof), chimney);
        float door = Box(p, new Vector2(64, 26), new Vector2(10, 16), 2f);
        float window = Box(p, new Vector2(42, 50), new Vector2(8, 8), 1f);
        return Mathf.Max(shape, Mathf.Max(-door, -window)); // khoét cửa + cửa sổ
    });

    /// <summary>Ô cửa sổ của ngôi nhà (để chồng lên và nhấp nháy ánh đèn).</summary>
    public static Rect HouseWindowRect => new Rect(34f / 128f, 42f / 128f, 16f / 128f, 16f / 128f);

    /// <summary>Cây búa, cán dựng đứng, gốc (pivot) ở đuôi cán để xoay như đang vung.</summary>
    public static Sprite Hammer => hammer != null ? hammer : hammer = Make(128, p =>
    {
        float handle = Capsule(p, new Vector2(64, 8), new Vector2(64, 92), 6f);
        float head = Box(p, new Vector2(64, 102), new Vector2(30, 12), 3f);
        float claw = Triangle(p, new Vector2(30, 92), new Vector2(30, 114), new Vector2(14, 118));
        return Mathf.Min(Mathf.Min(handle, head), claw);
    }, Vector4.zero, new Vector2(0.5f, 0.06f));

    // ================================================================ Cảnh xe chạy (màn hình chuyển level)

    private static Sprite van, wheel, hill, tree, hauntedHouse, beam;

    /// <summary>Xe tải sửa nhà nhìn ngang, đầu xe bên PHẢI, có thang trên nóc. Không có bánh (bánh vẽ riêng để quay).</summary>
    public static Sprite Van => van != null ? van : van = Make(256, p =>
    {
        float box = Box(p, new Vector2(98, 92), new Vector2(78, 42), 6f);               // thùng xe
        float cab = Box(p, new Vector2(206, 78), new Vector2(34, 28), 8f);              // cabin
        float hood = Box(p, new Vector2(234, 62), new Vector2(14, 12), 4f);             // mũi xe
        float rack = Box(p, new Vector2(98, 140), new Vector2(70, 3f), 1f);             // giá nóc
        float ladder = Box(p, new Vector2(90, 148), new Vector2(66, 3f), 1f);           // thang
        float rungs = 999f;
        for (int i = 0; i < 9; i++) rungs = Mathf.Min(rungs, Box(p, new Vector2(30 + i * 15, 148), new Vector2(1.5f, 6f), 0.5f));
        float legs = Mathf.Min(Box(p, new Vector2(40, 137), new Vector2(3, 4), 0.5f), Box(p, new Vector2(156, 137), new Vector2(3, 4), 0.5f));
        float shape = Mathf.Min(Mathf.Min(Mathf.Min(box, cab), Mathf.Min(hood, rack)), Mathf.Min(Mathf.Min(ladder, rungs), legs));
        float window = Box(p, new Vector2(214, 90), new Vector2(16, 12), 3f);           // kính cabin (lỗ)
        float stripe = Box(p, new Vector2(98, 84), new Vector2(66, 4f), 1f);            // sọc thân xe (lỗ)
        float wheelL = Vector2.Distance(p, new Vector2(60, 48)) - 24f;                  // hốc bánh (lỗ)
        float wheelR = Vector2.Distance(p, new Vector2(200, 48)) - 24f;
        return Mathf.Max(shape, Mathf.Max(Mathf.Max(-window, -stripe), Mathf.Max(-wheelL, -wheelR)));
    });

    /// <summary>Vị trí tâm 2 bánh trên sprite xe (toạ độ 0..1).</summary>
    public static readonly Vector2[] VanWheels = { new Vector2(60f / 256f, 48f / 256f), new Vector2(200f / 256f, 48f / 256f) };

    /// <summary>Bánh xe có nan (thấy được bánh quay).</summary>
    public static Sprite Wheel => wheel != null ? wheel : wheel = Make(64, p =>
    {
        Vector2 c = new Vector2(32, 32);
        float tire = Vector2.Distance(p, c) - 29f;
        float rim = Vector2.Distance(p, c) - 17f;
        float hub = Vector2.Distance(p, c) - 5f;
        float spokes = Mathf.Min(Capsule(p, c + new Vector2(-15, 0), c + new Vector2(15, 0), 2.2f), Capsule(p, c + new Vector2(0, -15), c + new Vector2(0, 15), 2.2f));
        float ring = Mathf.Max(tire, -rim);
        return Mathf.Min(ring, Mathf.Min(hub, spokes));
    });

    /// <summary>Ngọn đồi (nửa hình tròn dẹt).</summary>
    public static Sprite Hill => hill != null ? hill : hill = Make(128, p =>
    {
        float d = new Vector2((p.x - 64f) / 64f, p.y / 60f).magnitude - 1f;
        return d * 50f;
    }, Vector4.zero, new Vector2(0.5f, 0f));

    /// <summary>Cây thông 3 tầng, gốc ở đáy.</summary>
    public static Sprite Tree => tree != null ? tree : tree = Make(64, p =>
    {
        float t1 = Triangle(p, new Vector2(10, 14), new Vector2(54, 14), new Vector2(32, 40));
        float t2 = Triangle(p, new Vector2(14, 28), new Vector2(50, 28), new Vector2(32, 52));
        float t3 = Triangle(p, new Vector2(19, 41), new Vector2(45, 41), new Vector2(32, 62));
        float trunk = Box(p, new Vector2(32, 7), new Vector2(3, 7), 0.5f);
        return Mathf.Min(Mathf.Min(t1, t2), Mathf.Min(t3, trunk));
    }, Vector4.zero, new Vector2(0.5f, 0f));

    /// <summary>Căn nhà ma: thân nhà + mái dốc + tháp nhọn + ống khói nghiêng, cửa sổ / cửa là lỗ trống.</summary>
    public static Sprite HauntedHouse => hauntedHouse != null ? hauntedHouse : hauntedHouse = Make(256, p =>
    {
        float body = Box(p, new Vector2(150, 70), new Vector2(80, 60), 2f);
        float roof = Triangle(p, new Vector2(60, 128), new Vector2(240, 128), new Vector2(160, 196));
        float tower = Box(p, new Vector2(62, 100), new Vector2(26, 92), 2f);
        float spire = Triangle(p, new Vector2(28, 190), new Vector2(96, 190), new Vector2(62, 250));
        float chimney = Capsule(p, new Vector2(205, 150), new Vector2(212, 190), 7f);
        float porch = Box(p, new Vector2(150, 18), new Vector2(40, 8), 1f);
        float shape = Mathf.Min(Mathf.Min(Mathf.Min(body, roof), Mathf.Min(tower, spire)), Mathf.Min(chimney, porch));
        float holes = 999f;
        foreach (Rect r in HauntedWindowsPx) holes = Mathf.Min(holes, Box(p, r.center, r.size * 0.5f, 1.5f));
        return Mathf.Max(shape, -holes);
    }, Vector4.zero, new Vector2(0.5f, 0f));

    private static readonly Rect[] HauntedWindowsPx =
    {
        new Rect(50, 140, 24, 30),   // cửa sổ tháp
        new Rect(50, 60, 24, 30),    // cửa sổ tháp dưới
        new Rect(100, 70, 30, 34),   // cửa sổ trái
        new Rect(180, 70, 30, 34),   // cửa sổ phải
        new Rect(148, 145, 24, 24),  // cửa sổ áp mái
        new Rect(140, 26, 20, 40),   // cửa chính
    };

    /// <summary>Các ô cửa sổ / cửa của căn nhà ma (toạ độ 0..1) để đặt ánh đèn phía sau.</summary>
    public static Rect[] HauntedWindows
    {
        get
        {
            var list = new Rect[HauntedWindowsPx.Length];
            for (int i = 0; i < list.Length; i++)
            {
                Rect r = HauntedWindowsPx[i];
                list[i] = new Rect(r.x / 256f, r.y / 256f, r.width / 256f, r.height / 256f);
            }
            return list;
        }
    }

    /// <summary>Luồng sáng đèn pha (hình nón mờ dần), gốc ở mép TRÁI giữa.</summary>
    public static Sprite Beam => beam != null ? beam : beam = MakeAlpha(128, p =>
    {
        float x = p.x / 128f;
        float half = Mathf.Lerp(0.08f, 0.5f, x);
        float y = Mathf.Abs(p.y / 128f - 0.5f);
        float edge = Mathf.Clamp01((half - y) / 0.08f);
        return edge * (1f - x) * 0.9f;
    });

    // ================================================================ Raster

    private static Sprite Make(int size, Func<Vector2, float> sdf, Vector4 border = default, Vector2? pivot = null)
    {
        var tex = NewTex(size);
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = sdf(new Vector2(x + 0.5f, y + 0.5f));
                byte a = (byte)(255f * Mathf.Clamp01(0.5f - d));
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), pivot ?? new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    private static Sprite MakeAlpha(int size, Func<Vector2, float> alpha, float gray = 1f)
    {
        var tex = NewTex(size);
        var px = new Color32[size * size];
        byte c = (byte)(255f * gray);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                px[y * size + x] = new Color32(c, c, c, (byte)(255f * alpha(new Vector2(x + 0.5f, y + 0.5f))));
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Texture2D NewTex(int size) =>
        new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };

    private static float Box(Vector2 p, Vector2 c, Vector2 half, float r)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(r, r);
        return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }

    private static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        Vector2 pa = p - a, ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
        return (pa - ba * h).magnitude - r;
    }

    private static float Triangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        // Khoảng cách có dấu tới tam giác (Inigo Quilez)
        Vector2 e0 = b - a, e1 = c - b, e2 = a - c;
        Vector2 v0 = p - a, v1 = p - b, v2 = p - c;
        Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
        Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
        Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
        float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
        Vector2 d = Vector2.Min(Vector2.Min(
            new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
            new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
            new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
        return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
    }
}
