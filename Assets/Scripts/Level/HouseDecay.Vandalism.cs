using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lớp "phá hoại" (vandalism) thêm vào HouseDecay - dấu vết của người phá chứ không chỉ thời gian:
///   tường: chữ phun sơn ("GET OUT", "HE SEES U"...), hình vẽ bậy (mặt cười, mắt, ngôi sao, mũi tên, vạch đếm ngày,
///          hình người que...), chữ ký nguệch ngoạc, lỗ đấm / đá thủng tường, vệt khói cháy;
///   sàn: lon, chai, bình xịt sơn, mảnh kính, hộp pizza, tàn lửa cháy sém.
/// Chỉ là hình ảnh (không collider), sinh theo seed nên mọi máy online giống nhau.
/// </summary>
public partial class HouseDecay
{
    [Header("Phá hoại (vandalism)")]
    [Tooltip("Hệ số phá hoại chung (0 = tắt). Cũng tăng xác suất đồ đạc bị xô ngã / lật")]
    [SerializeField, Range(0f, 3f)] private float vandalism = 1.5f;
    [SerializeField] private float graffitiPerRoom = 1.4f;
    [SerializeField] private float fistHolesPerRoom = 0.7f;
    [SerializeField] private float litterPerCell = 0.8f;
    [SerializeField, Range(0f, 1f)] private float scorchChance = 0.22f;

    private float FurnitureBoost => 1f + 0.35f * vandalism;

    private static readonly Color[] SprayColors =
    {
        new Color(0.75f, 0.05f, 0.05f), // đỏ
        new Color(0.08f, 0.2f, 0.75f),  // xanh dương
        new Color(0.1f, 0.55f, 0.15f),  // xanh lá
        new Color(0.85f, 0.7f, 0.05f),  // vàng
        new Color(0.06f, 0.06f, 0.06f), // đen
        new Color(0.88f, 0.88f, 0.86f), // trắng
        new Color(0.85f, 0.25f, 0.55f), // hồng
        new Color(0.9f, 0.4f, 0.05f),   // cam
    };

    private static readonly string[] Phrases =
    {
        "GET OUT", "KEEP OUT", "HELP", "RIP", "NO EXIT", "HE SEES U", "DONT LOOK", "LEAVE", "WE R HERE",
        "BURN IT", "RUN", "STAY OUT", "HAHA", "BEWARE", "WAKE UP", "NOT ALONE", "BEHIND U", "NO", "WHY",
    };

    // Nét chữ trong ô 1x1 (x phải, y lên)
    private static readonly Dictionary<char, float[]> Glyphs = new Dictionary<char, float[]>
    {
        ['A'] = new[] { 0f, 0f, .5f, 1f, .5f, 1f, 1f, 0f, .2f, .4f, .8f, .4f },
        ['B'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, .75f, .95f, .75f, .95f, .75f, .55f, 0f, .5f, .85f, .5f, .85f, .5f, .85f, .05f, .85f, .05f, 0f, 0f },
        ['C'] = new[] { 1f, 1f, 0f, 1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f },
        ['D'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, .7f, .9f, .7f, .9f, 1f, .5f, 1f, .5f, .7f, .1f, .7f, .1f, 0f, 0f },
        ['E'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f, 0f, .5f, .7f, .5f, 0f, 0f, 1f, 0f },
        ['G'] = new[] { 1f, 1f, 0f, 1f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 1f, 0f, 1f, .45f, 1f, .45f, .5f, .45f },
        ['H'] = new[] { 0f, 0f, 0f, 1f, 1f, 0f, 1f, 1f, 0f, .5f, 1f, .5f },
        ['I'] = new[] { .5f, 0f, .5f, 1f, .15f, 1f, .85f, 1f, .15f, 0f, .85f, 0f },
        ['K'] = new[] { 0f, 0f, 0f, 1f, 1f, 1f, 0f, .45f, .3f, .6f, 1f, 0f },
        ['L'] = new[] { 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f },
        ['M'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, .5f, .45f, .5f, .45f, 1f, 1f, 1f, 1f, 1f, 0f },
        ['N'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, 1f, 0f, 1f, 0f, 1f, 1f },
        ['O'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f, 1f, 1f, 1f, 0f, 1f, 0f, 0f, 0f },
        ['P'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f, 1f, 1f, 1f, .5f, 1f, .5f, 0f, .5f },
        ['R'] = new[] { 0f, 0f, 0f, 1f, 0f, 1f, 1f, 1f, 1f, 1f, 1f, .5f, 1f, .5f, 0f, .5f, .3f, .5f, 1f, 0f },
        ['S'] = new[] { 1f, 1f, 0f, 1f, 0f, 1f, 0f, .5f, 0f, .5f, 1f, .5f, 1f, .5f, 1f, 0f, 1f, 0f, 0f, 0f },
        ['T'] = new[] { 0f, 1f, 1f, 1f, .5f, 1f, .5f, 0f },
        ['U'] = new[] { 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 1f, 0f, 1f, 1f },
        ['V'] = new[] { 0f, 1f, .5f, 0f, .5f, 0f, 1f, 1f },
        ['W'] = new[] { 0f, 1f, .25f, 0f, .25f, 0f, .5f, .6f, .5f, .6f, .75f, 0f, .75f, 0f, 1f, 1f },
        ['X'] = new[] { 0f, 0f, 1f, 1f, 0f, 1f, 1f, 0f },
        ['Y'] = new[] { 0f, 1f, .5f, .5f, 1f, 1f, .5f, .5f, .5f, .5f, .5f, 0f },
        ['!'] = new[] { .5f, 1f, .5f, .3f, .5f, .1f, .5f, 0f },
    };

    // ================================================================ Gọi từ OnGenerated

    private void Vandalize(Transform decay, RoomModule room, float k, bool corridor, int cells)
    {
        float v = vandalism * k;
        if (v <= 0f) return;

        // Tường: chữ / hình vẽ bậy
        int tags = Count(graffitiPerRoom * v * (corridor ? 0.8f : 1f));
        for (int i = 0; i < tags; i++)
        {
            if (!TryWallPoint(room, out RaycastHit h, 0.55f, 1.85f)) continue;
            int kind = rng.Next(100);
            if (kind < 45) SprayWords(decay, h);
            else if (kind < 85) SprayShape(decay, h);
            else SprayScribble(decay, h);
        }

        // Lỗ đấm / đá thủng tường
        int holes = Count(fistHolesPerRoom * v);
        for (int i = 0; i < holes; i++)
            if (TryWallPoint(room, out RaycastHit h, 0.2f, 1.4f)) FistHoles(decay, room, h);

        // Rác của kẻ phá hoại
        int litter = Count(litterPerCell * cells * v);
        for (int i = 0; i < litter; i++)
        {
            if (!TryFloorPoint(room, 0.2f, out Vector3 p)) continue;
            int kind = rng.Next(100);
            if (kind < 30) Cans(decay, room, p);
            else if (kind < 50) Bottles(decay, room, p);
            else if (kind < 65) SprayCans(decay, room, p);
            else if (kind < 85) GlassShards(decay, room, p);
            else PizzaBox(decay, room, p);
        }

        if (!corridor && Roll(scorchChance * v) && TryFloorPoint(room, 0.5f, out Vector3 sp)) Scorch(decay, room, sp);
    }

    // ================================================================ Phun sơn

    /// <summary>Mảng tường quanh h đủ rộng (không lòi ra góc phòng / cửa): mọi tia ngược vào tường trúng vật liệu tường, cùng khoảng cách.</summary>
    private bool WallSpan(RaycastHit h, float halfW, float halfH)
    {
        Quaternion r = WallRot(h);
        Vector3 right = r * Vector3.right;
        foreach (float x in new[] { -halfW, halfW })
        {
            foreach (float y in new[] { -halfH, halfH })
            {
                Vector3 o = h.point + h.normal * 0.3f + right * x + Vector3.up * y;
                if (!Physics.Raycast(o, -h.normal, out RaycastHit hit, 0.4f, 1, QueryTriggerInteraction.Ignore)) return false;
                if (Mathf.Abs(hit.distance - 0.3f) > 0.04f) return false;
                Renderer rr = hit.collider.GetComponent<Renderer>();
                if (rr == null || rr.sharedMaterial == null || rr.sharedMaterial.name != RoomPainter.WallMaterialName) return false;
            }
        }
        return true;
    }

    /// <summary>1 nét sơn từ a tới b (toạ độ mét trên mặt tường quanh origin).</summary>
    private void Stroke(Transform p, RaycastHit h, Quaternion r, Vector2 a, Vector2 b, float th, Color c, float z)
    {
        Vector2 d = b - a;
        float len = d.magnitude;
        Vector2 mid = (a + b) * 0.5f;
        float ang = len > 0.0001f ? Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg : 0f;
        Box(p, h.point + r * new Vector3(mid.x, mid.y, 0f) + h.normal * z, new Vector3(len + th, th, 0.003f), r * Quaternion.Euler(0f, 0f, ang), c).name = "Spray";
    }

    private void Polyline(Transform p, RaycastHit h, Quaternion r, List<Vector2> pts, float th, Color c, float z, bool closed = false)
    {
        for (int i = 0; i + 1 < pts.Count; i++) Stroke(p, h, r, pts[i], pts[i + 1], th, c, z);
        if (closed && pts.Count > 2) Stroke(p, h, r, pts[pts.Count - 1], pts[0], th, c, z);
    }

    private void Drip(Transform p, RaycastHit h, Quaternion r, Vector2 at, float th, Color c, float z)
    {
        float len = Range(0.05f, 0.28f);
        Box(p, h.point + r * new Vector3(at.x, at.y - len * 0.5f, 0f) + h.normal * z, new Vector3(th * 0.55f, len, 0.003f), r, c);
    }

    private Color SprayColor() => SprayColors[rng.Next(SprayColors.Length)] * Range(0.85f, 1.05f);

    private void SprayWords(Transform p, RaycastHit h)
    {
        string text = Phrases[rng.Next(Phrases.Length)];
        float height = Range(0.16f, 0.32f);
        float width = height * Range(0.55f, 0.7f), gap = width * 0.3f, th = height * Range(0.1f, 0.15f);
        float total = text.Length * (width + gap) - gap;
        if (!WallSpan(h, total * 0.5f + 0.1f, height * 0.6f + 0.05f)) return;

        Quaternion r = WallRot(h) * Quaternion.Euler(0f, 0f, Range(-9f, 9f));
        Color c = SprayColor();
        float shear = Range(-0.25f, 0.25f), z = 0.005f + (float)rng.NextDouble() * 0.002f;
        float x0 = -total * 0.5f;
        foreach (char ch in text)
        {
            if (Glyphs.TryGetValue(ch, out float[] g))
            {
                float jy = Range(-0.03f, 0.03f) * height;
                Vector2 P(float gx, float gy) =>
                    new Vector2(x0 + (gx + gy * shear) * width + Range(-0.06f, 0.06f) * width, (gy - 0.5f) * height + jy + Range(-0.05f, 0.05f) * height);
                for (int i = 0; i + 3 < g.Length; i += 4) Stroke(p, h, r, P(g[i], g[i + 1]), P(g[i + 2], g[i + 3]), th, c, z);
                if (Roll(0.35f)) Drip(p, h, r, new Vector2(x0 + Range(0.1f, 0.9f) * width, -height * 0.5f), th, c, z);
            }
            x0 += width + gap;
        }
        // Gạch chân / dấu chấm than thêm cho "hét"
        if (Roll(0.35f)) Stroke(p, h, r, new Vector2(-total * 0.5f, -height * 0.75f), new Vector2(total * 0.5f, -height * 0.7f), th * 0.8f, c, z);
    }

    private void SprayShape(Transform p, RaycastHit h)
    {
        float s = Range(0.22f, 0.45f);
        if (!WallSpan(h, s * 0.6f + 0.05f, s * 0.6f + 0.05f)) return;
        Quaternion r = WallRot(h) * Quaternion.Euler(0f, 0f, Range(-12f, 12f));
        Color c = SprayColor();
        float th = Range(0.018f, 0.032f), z = 0.0055f + (float)rng.NextDouble() * 0.002f;
        var pts = new List<Vector2>();
        Vector2 J(Vector2 v) => v + new Vector2(Range(-0.03f, 0.03f), Range(-0.03f, 0.03f)) * s;
        void Circle(Vector2 c0, float rad, int n, float a0 = 0f, float a1 = Mathf.PI * 2f)
        {
            pts.Clear();
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)n);
                pts.Add(J(c0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad));
            }
            Polyline(p, h, r, pts, th, c, z);
        }

        switch (rng.Next(9))
        {
            case 0: // mặt cười méo
                Circle(Vector2.zero, s * 0.5f, 12);
                Stroke(p, h, r, new Vector2(-s * 0.17f, s * 0.12f), new Vector2(-s * 0.17f, s * 0.2f), th * 1.3f, c, z);
                Stroke(p, h, r, new Vector2(s * 0.17f, s * 0.12f), new Vector2(s * 0.17f, s * 0.2f), th * 1.3f, c, z);
                Circle(new Vector2(0f, s * 0.02f), s * 0.28f, 6, Mathf.PI * 1.15f, Mathf.PI * 1.85f);
                break;
            case 1: // con mắt nhìn chằm chằm
                Circle(Vector2.zero, s * 0.55f, 6, Mathf.PI * 0.2f, Mathf.PI * 0.8f);
                pts.Clear();
                for (int i = 0; i <= 6; i++) { float a = Mathf.Lerp(Mathf.PI * 1.2f, Mathf.PI * 1.8f, i / 6f); pts.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a) + 0.62f) * s * 0.55f); }
                Polyline(p, h, r, pts, th, c, z);
                Circle(new Vector2(0f, s * 0.05f), s * 0.12f, 8);
                Stroke(p, h, r, new Vector2(-0.01f, s * 0.05f), new Vector2(0.01f, s * 0.05f), s * 0.12f, c, z);
                break;
            case 2: // ngôi sao 5 cánh
                pts.Clear();
                for (int i = 0; i < 5; i++) { float a = Mathf.PI * 0.5f + i * Mathf.PI * 4f / 5f; pts.Add(J(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * s * 0.5f)); }
                Polyline(p, h, r, pts, th, c, z, closed: true);
                break;
            case 3: // mũi tên chỉ (vào cửa / xuống sàn)
            {
                float a = Range(0f, 360f) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Vector2 tip = dir * s * 0.5f, tail = -dir * s * 0.5f;
                Stroke(p, h, r, tail, tip, th, c, z);
                Vector2 side = new Vector2(-dir.y, dir.x);
                Stroke(p, h, r, tip, tip - dir * s * 0.25f + side * s * 0.18f, th, c, z);
                Stroke(p, h, r, tip, tip - dir * s * 0.25f - side * s * 0.18f, th, c, z);
                break;
            }
            case 4: // vạch đếm ngày
            {
                int groups = 1 + rng.Next(3);
                float x = -groups * s * 0.3f;
                for (int gI = 0; gI < groups; gI++)
                {
                    for (int i = 0; i < 4; i++) Stroke(p, h, r, J(new Vector2(x + i * s * 0.1f, -s * 0.25f)), J(new Vector2(x + i * s * 0.1f, s * 0.25f)), th * 0.8f, c, z);
                    Stroke(p, h, r, new Vector2(x - s * 0.05f, -s * 0.2f), new Vector2(x + s * 0.35f, s * 0.2f), th * 0.8f, c, z);
                    x += s * 0.6f;
                }
                break;
            }
            case 5: // hình người que giơ tay
                Circle(new Vector2(0f, s * 0.38f), s * 0.1f, 8);
                Stroke(p, h, r, new Vector2(0f, s * 0.28f), new Vector2(0f, -s * 0.1f), th, c, z);
                Stroke(p, h, r, new Vector2(0f, -s * 0.1f), J(new Vector2(-s * 0.18f, -s * 0.5f)), th, c, z);
                Stroke(p, h, r, new Vector2(0f, -s * 0.1f), J(new Vector2(s * 0.18f, -s * 0.5f)), th, c, z);
                Stroke(p, h, r, new Vector2(0f, s * 0.18f), J(new Vector2(-s * 0.28f, s * 0.42f)), th, c, z);
                Stroke(p, h, r, new Vector2(0f, s * 0.18f), J(new Vector2(s * 0.28f, s * 0.42f)), th, c, z);
                break;
            case 6: // trái tim bị gạch
                pts.Clear();
                for (int i = 0; i <= 14; i++)
                {
                    float t = i / 14f * Mathf.PI * 2f;
                    pts.Add(new Vector2(16f * Mathf.Pow(Mathf.Sin(t), 3f), 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t)) * s * 0.03f);
                }
                Polyline(p, h, r, pts, th, c, z);
                Stroke(p, h, r, new Vector2(-s * 0.55f, -s * 0.35f), new Vector2(s * 0.55f, s * 0.4f), th, SprayColor(), z + 0.001f);
                break;
            case 7: // vòng tròn chữ A
                Circle(Vector2.zero, s * 0.5f, 12);
                Stroke(p, h, r, new Vector2(-s * 0.32f, -s * 0.42f), new Vector2(0f, s * 0.48f), th, c, z);
                Stroke(p, h, r, new Vector2(0f, s * 0.48f), new Vector2(s * 0.32f, -s * 0.42f), th, c, z);
                Stroke(p, h, r, new Vector2(-s * 0.45f, -s * 0.05f), new Vector2(s * 0.45f, -s * 0.05f), th, c, z);
                break;
            default: // dấu X to
                Stroke(p, h, r, J(new Vector2(-s * 0.5f, -s * 0.5f)), J(new Vector2(s * 0.5f, s * 0.5f)), th * 1.4f, c, z);
                Stroke(p, h, r, J(new Vector2(-s * 0.5f, s * 0.5f)), J(new Vector2(s * 0.5f, -s * 0.5f)), th * 1.4f, c, z);
                break;
        }
        if (Roll(0.4f)) Drip(p, h, r, new Vector2(Range(-s * 0.3f, s * 0.3f), -s * 0.45f), th, c, z);
    }

    /// <summary>Chữ ký nguệch ngoạc (tag) + gạch dưới.</summary>
    private void SprayScribble(Transform p, RaycastHit h)
    {
        float w = Range(0.4f, 0.8f), hh = Range(0.12f, 0.25f);
        if (!WallSpan(h, w * 0.5f + 0.05f, hh * 0.6f + 0.05f)) return;
        Quaternion r = WallRot(h) * Quaternion.Euler(0f, 0f, Range(-15f, 15f));
        Color c = SprayColor();
        float th = Range(0.014f, 0.024f), z = 0.006f;
        var pts = new List<Vector2>();
        int n = 8 + rng.Next(8);
        for (int i = 0; i < n; i++)
            pts.Add(new Vector2(Mathf.Lerp(-w * 0.5f, w * 0.5f, i / (float)(n - 1)) + Range(-0.03f, 0.03f), (i % 2 == 0 ? 1f : -1f) * hh * Range(0.2f, 0.5f)));
        Polyline(p, h, r, pts, th, c, z);
        Stroke(p, h, r, new Vector2(-w * 0.5f, -hh * 0.65f), new Vector2(w * 0.55f, -hh * 0.55f), th, c, z);
        if (Roll(0.5f)) Stroke(p, h, r, new Vector2(w * 0.55f, -hh * 0.55f), new Vector2(w * 0.45f, -hh * 0.75f), th, c, z);
    }

    // ================================================================ Lỗ đấm / đá

    private void FistHoles(Transform p, RoomModule room, RaycastHit h)
    {
        if (!WallSpan(h, 0.25f, 0.2f)) return;
        Quaternion r = WallRot(h);
        Vector3 right = r * Vector3.right, o = h.normal;
        int n = 1 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            Vector3 c = h.point + right * Range(-0.2f, 0.2f) + Vector3.up * Range(-0.12f, 0.12f);
            float s = Range(0.1f, 0.2f);
            // Lỗ đen nham nhở (2 mảng xoay lệch) + mảnh thạch cao bong quanh mép
            Box(p, c + o * 0.004f, new Vector3(s, s * Range(0.7f, 1f), 0.004f), r * Quaternion.Euler(0, 0, Range(0f, 90f)), Hole);
            Box(p, c + o * 0.0045f, new Vector3(s * 0.8f, s * 0.8f, 0.004f), r * Quaternion.Euler(0, 0, Range(0f, 90f)), Hole);
            for (int e = 0; e < 5; e++)
            {
                float a = e / 5f * Mathf.PI * 2f + Range(-0.4f, 0.4f);
                Vector3 edge = (right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)) * s * 0.55f;
                Box(p, c + edge + o * 0.008f, new Vector3(Range(0.03f, 0.06f), Range(0.02f, 0.05f), 0.01f), r * Quaternion.Euler(0, 0, Range(0f, 90f)), PlasterBack);
            }
            // Vết nứt toả ra
            int cracks = 2 + rng.Next(3);
            for (int k = 0; k < cracks; k++)
            {
                float a = Range(0f, 360f);
                float len = Range(0.1f, 0.3f);
                Quaternion cr = r * Quaternion.Euler(0, 0, a);
                Box(p, c + cr * Vector3.right * (s * 0.5f + len * 0.5f) + o * 0.004f, new Vector3(len, 0.008f, 0.004f), cr, Soot);
            }
        }
        // Vụn thạch cao dưới chân tường
        Vector3 floor = h.point + o * 0.15f;
        floor.y = room.transform.position.y;
        for (int i = 0; i < 4 + rng.Next(4); i++)
        {
            float s = Range(0.02f, 0.06f);
            Box(p, floor + new Vector3(Range(-0.2f, 0.2f), s * 0.3f, Range(-0.2f, 0.2f)), new Vector3(s, s * 0.5f, s), Quaternion.Euler(Range(-20f, 20f), Range(0f, 360f), 0f), Rubble);
        }
    }

    // ================================================================ Rác của kẻ phá hoại

    private float FloorY(RoomModule room) => room.transform.position.y;

    private void Cans(Transform p, RoomModule room, Vector3 c)
    {
        int n = 1 + rng.Next(4);
        for (int i = 0; i < n; i++)
        {
            Color label = SprayColors[rng.Next(SprayColors.Length)];
            bool crushed = Roll(0.5f);
            float hgt = crushed ? 0.05f : 0.12f;
            Vector3 x = c + new Vector3(Range(-0.4f, 0.4f), 0f, Range(-0.4f, 0.4f));
            x.y = FloorY(room) + 0.033f;
            Quaternion q = Quaternion.Euler(0f, Range(0f, 360f), 90f); // nằm lăn
            Box(p, x, new Vector3(hgt, 0.065f, 0.065f), q, label);
            Box(p, x + q * new Vector3(hgt * 0.5f, 0f, 0f), new Vector3(0.006f, 0.06f, 0.06f), q, new Color(0.7f, 0.72f, 0.74f));
        }
    }

    private void Bottles(Transform p, RoomModule room, Vector3 c)
    {
        int n = 1 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            Color glass = Roll(0.5f) ? new Color(0.12f, 0.35f, 0.15f) : new Color(0.35f, 0.2f, 0.08f);
            Vector3 x = c + new Vector3(Range(-0.4f, 0.4f), 0f, Range(-0.4f, 0.4f));
            if (Roll(0.35f))
            {
                // Đứng
                x.y = FloorY(room) + 0.09f;
                Box(p, x, new Vector3(0.07f, 0.18f, 0.07f), Quaternion.Euler(0f, Range(0f, 90f), 0f), glass);
                Box(p, x + Vector3.up * 0.13f, new Vector3(0.028f, 0.08f, 0.028f), Quaternion.identity, glass);
            }
            else
            {
                x.y = FloorY(room) + 0.035f;
                Quaternion q = Quaternion.Euler(0f, Range(0f, 360f), 90f);
                Box(p, x, new Vector3(0.18f, 0.07f, 0.07f), q, glass);
                Box(p, x + q * new Vector3(0.13f, 0f, 0f), new Vector3(0.08f, 0.028f, 0.028f), q, glass);
            }
        }
    }

    private void SprayCans(Transform p, RoomModule room, Vector3 c)
    {
        int n = 1 + rng.Next(2);
        for (int i = 0; i < n; i++)
        {
            Color col = SprayColors[rng.Next(SprayColors.Length)];
            Vector3 x = c + new Vector3(Range(-0.3f, 0.3f), 0f, Range(-0.3f, 0.3f));
            x.y = FloorY(room) + 0.033f;
            Quaternion q = Quaternion.Euler(0f, Range(0f, 360f), 90f);
            Box(p, x, new Vector3(0.17f, 0.062f, 0.062f), q, new Color(0.75f, 0.76f, 0.78f));
            Box(p, x + q * new Vector3(0.1f, 0f, 0f), new Vector3(0.04f, 0.058f, 0.058f), q, col);
            // Vệt sơn loang trên sàn cạnh bình
            Box(p, new Vector3(x.x, FloorY(room) + 0.002f, x.z) + q * new Vector3(0.18f, 0f, 0f), new Vector3(Range(0.1f, 0.3f), 0.002f, Range(0.05f, 0.15f)),
                Quaternion.Euler(0f, Range(0f, 180f), 0f), col);
        }
    }

    private void GlassShards(Transform p, RoomModule room, Vector3 c)
    {
        int n = 6 + rng.Next(8);
        for (int i = 0; i < n; i++)
        {
            float s = Range(0.02f, 0.07f);
            Vector3 x = c + new Vector3(Range(-0.35f, 0.35f), 0f, Range(-0.35f, 0.35f));
            x.y = FloorY(room) + 0.003f;
            Box(p, x, new Vector3(s, 0.004f, s * Range(0.4f, 1.4f)), Quaternion.Euler(0f, Range(0f, 360f), 0f), new Color(0.55f, 0.68f, 0.7f));
        }
    }

    private void PizzaBox(Transform p, RoomModule room, Vector3 c)
    {
        c.y = FloorY(room) + 0.02f;
        Quaternion q = Quaternion.Euler(0f, Range(0f, 360f), 0f);
        Box(p, c, new Vector3(0.36f, 0.035f, 0.36f), q, new Color(0.62f, 0.48f, 0.3f));
        if (Roll(0.6f)) // nắp mở
            Box(p, c + q * new Vector3(0f, 0.12f, 0.2f), new Vector3(0.36f, 0.01f, 0.3f), q * Quaternion.Euler(-60f, 0f, 0f), new Color(0.6f, 0.46f, 0.28f));
    }

    // ================================================================ Cháy sém

    private void Scorch(Transform p, RoomModule room, Vector3 c)
    {
        float y = FloorY(room);
        // Quầng cháy đen nhiều lớp + than vụn
        for (int i = 0; i < 4; i++)
        {
            float s = Range(0.5f, 1.1f) * (1f - i * 0.18f);
            Box(p, new Vector3(c.x, y + 0.002f + i * 0.0006f, c.z) + new Vector3(Range(-0.1f, 0.1f), 0f, Range(-0.1f, 0.1f)), new Vector3(s, 0.002f, s * Range(0.7f, 1f)),
                Quaternion.Euler(0f, Range(0f, 180f), 0f), Soot * (1f + i * 0.4f));
        }
        for (int i = 0; i < 6 + rng.Next(6); i++)
        {
            float s = Range(0.03f, 0.1f);
            Box(p, new Vector3(c.x + Range(-0.3f, 0.3f), y + s * 0.25f, c.z + Range(-0.3f, 0.3f)), new Vector3(s * 2f, s * 0.5f, s), Quaternion.Euler(Range(-10f, 10f), Range(0f, 360f), 0f), Soot);
        }
        // Ván gãy cháy dở (đống lửa trại của kẻ đột nhập)
        for (int i = 0; i < 3; i++)
            Box(p, new Vector3(c.x, y + 0.03f + i * 0.02f, c.z), new Vector3(0.07f, 0.04f, Range(0.4f, 0.7f)), Quaternion.Euler(Range(-6f, 6f), i * 60f + Range(-15f, 15f), 0f), Plank * 0.45f);
    }
}
