using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Lỗ tường / tấm vá hình TỰ DO (đa giác bất kỳ, kể cả lõm): ngôi sao, dấu cộng, chữ L, lục giác, trái tim, tia sét,
/// thoi, vòm bia mộ, con ma, đầu mèo, vết toé, lỗ khoá, mũi tên, lỗ đập nham nhở...
/// Mesh dựng bằng cắt tai (ear clipping) rồi đùn theo Z; đinh đóng ở các góc lồi (lùi vào trong) nên mỗi hình
/// có kiểu đóng đinh riêng (3-8 đinh).
/// </summary>
public static partial class PropGenerator
{
    // ================================================================ Danh sách hình

    private static IEnumerable<SlotSpec> FreeformSpecs()
    {
        var list = new List<(string name, string prompt, List<Vector2> poly)>
        {
            ("Star", "Star Drywall Patch", Star(5, 0.5f, 0.22f)),
            ("Cross", "Cross Drywall Patch", Cross(0.85f, 0.3f)),
            ("LShape", "L-Shaped Drywall Patch", Pts(-0.4f, 0.45f, -0.05f, 0.45f, -0.05f, -0.05f, 0.4f, -0.05f, 0.4f, -0.4f, -0.4f, -0.4f)),
            ("Hexagon", "Hexagon Drywall Patch", Star(6, 0.42f, 0.42f * Mathf.Cos(Mathf.PI / 6f), 0f)),
            ("Heart", "Heart Drywall Patch", Heart(0.031f)),
            ("Bolt", "Lightning Drywall Patch", Pts(-0.12f, 0.55f, 0.28f, 0.55f, 0.07f, 0.12f, 0.32f, 0.12f, -0.2f, -0.6f, -0.02f, -0.06f, -0.28f, -0.06f)),
            ("Diamond", "Diamond Drywall Patch", Pts(0f, 0.58f, 0.38f, 0f, 0f, -0.58f, -0.38f, 0f)),
            ("Arch", "Arched Drywall Patch", Arch(0.62f, 0.55f)),
            ("Ghost", "Ghost-Shaped Drywall Patch", Ghost(0.34f, 0.6f)),
            ("CatHead", "Cat-Head Drywall Patch", CatHead(0.34f)),
            ("Splat", "Splat Drywall Patch", Radial(22, a => 0.38f * (1f + 0.22f * Mathf.Sin(5f * a) + 0.09f * Mathf.Sin(9f * a + 1f)))),
            ("Keyhole", "Keyhole Drywall Patch", Keyhole()),
            ("Arrow", "Arrow Drywall Patch", Pts(-0.12f, -0.55f, -0.12f, 0.05f, -0.34f, 0.05f, 0f, 0.55f, 0.34f, 0.05f, 0.12f, 0.05f, 0.12f, -0.55f)),
            ("Smash", "Jagged Drywall Patch", Radial(14, a => (Mathf.RoundToInt(a * 7f / Mathf.PI) % 2 == 0 ? 0.44f : 0.3f) + 0.05f * Mathf.Sin(a * 3.7f))),
        };
        for (int i = 0; i < list.Count; i++)
        {
            Color mark = Color.HSVToRGB((i / (float)list.Count + 0.03f) % 1f, 0.75f, 1f);
            yield return new SlotSpec
            {
                name = list[i].name, itemId = "panel_" + list[i].name.ToLowerInvariant(), prompt = list[i].prompt,
                shape = HoleShape.Polygon, poly = Normalize(list[i].poly), mark = mark,
            };
        }
    }

    private static List<Vector2> Pts(params float[] xy)
    {
        var l = new List<Vector2>();
        for (int i = 0; i + 1 < xy.Length; i += 2) l.Add(new Vector2(xy[i], xy[i + 1]));
        return l;
    }

    private static List<Vector2> Star(int points, float outer, float inner, float phase = Mathf.PI * 0.5f)
    {
        var l = new List<Vector2>();
        bool regular = Mathf.Approximately(outer, inner * 1f) || inner >= outer * 0.85f;
        int n = regular ? points : points * 2;
        for (int i = 0; i < n; i++)
        {
            float a = phase + i * Mathf.PI * 2f / n;
            float r = regular || i % 2 == 0 ? outer : inner;
            l.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
        }
        return l;
    }

    private static List<Vector2> Cross(float span, float arm)
    {
        float s = span * 0.5f, a = arm * 0.5f;
        return Pts(-a, s, a, s, a, a, s, a, s, -a, a, -a, a, -s, -a, -s, -a, -a, -s, -a, -s, a, -a, a);
    }

    private static List<Vector2> Heart(float k)
    {
        var l = new List<Vector2>();
        for (int i = 0; i < 24; i++)
        {
            float t = i / 24f * Mathf.PI * 2f;
            l.Add(new Vector2(16f * Mathf.Pow(Mathf.Sin(t), 3f), 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t)) * k);
        }
        return l;
    }

    private static List<Vector2> Arch(float width, float rectH)
    {
        float r = width * 0.5f;
        var l = new List<Vector2> { new Vector2(-r, -rectH * 0.5f) };
        for (int i = 0; i <= 10; i++)
        {
            float a = Mathf.PI - i * Mathf.PI / 10f;
            l.Add(new Vector2(Mathf.Cos(a) * r, rectH * 0.5f + Mathf.Sin(a) * r));
        }
        l.Add(new Vector2(r, -rectH * 0.5f));
        return l;
    }

    private static List<Vector2> Ghost(float r, float bodyH)
    {
        var l = new List<Vector2>();
        for (int i = 0; i <= 10; i++)
        {
            float a = Mathf.PI - i * Mathf.PI / 10f;
            l.Add(new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r + 0.1f));
        }
        float bottom = 0.1f - bodyH;
        // vạt áo lượn sóng (3 chỏm) từ phải sang trái
        int waves = 3;
        for (int i = 0; i <= waves * 2; i++)
        {
            float x = r - i * (2f * r) / (waves * 2);
            l.Add(new Vector2(x, bottom + (i % 2 == 0 ? 0f : 0.09f)));
        }
        return l;
    }

    private static List<Vector2> CatHead(float r)
    {
        var l = new List<Vector2>();
        // Vòng đầu, chèn 2 tai nhọn ở khoảng 50° và 130°
        for (int i = 0; i < 20; i++)
        {
            float a = Mathf.PI * 2f * i / 20f;
            float deg = a * Mathf.Rad2Deg;
            if (Mathf.Abs(deg - 54f) < 1f) // tai phải: chân tai rồi chóp
            {
                l.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                l.Add(new Vector2(r * 0.62f, r * 1.45f));
                continue;
            }
            if (Mathf.Abs(deg - 126f) < 1f) // tai trái: chóp rồi chân tai
            {
                l.Add(new Vector2(-r * 0.62f, r * 1.45f));
                l.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                continue;
            }
            if (Mathf.Abs(deg - 72f) < 1f || Mathf.Abs(deg - 108f) < 1f || Mathf.Abs(deg - 90f) < 1f)
            {
                if (Mathf.Abs(deg - 90f) < 1f) l.Add(new Vector2(0f, r * 0.92f)); // khe giữa 2 tai
                continue;
            }
            l.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
        }
        return l;
    }

    private static List<Vector2> Radial(int n, System.Func<float, float> radius)
    {
        var l = new List<Vector2>();
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.PI * 2f * i / n;
            l.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius(a));
        }
        return l;
    }

    private static List<Vector2> Keyhole()
    {
        Vector2 c = new Vector2(0f, 0.2f);
        float r = 0.24f, neck = 0.1f;
        float dy = Mathf.Sqrt(r * r - neck * neck);
        float aStart = Mathf.Atan2(-dy, -neck), aEnd = Mathf.Atan2(-dy, neck) - Mathf.PI * 2f; // đi vòng qua đỉnh
        var l = new List<Vector2> { new Vector2(-0.21f, -0.5f) };
        for (int i = 0; i <= 14; i++)
        {
            float a = Mathf.Lerp(aStart, aEnd, i / 14f);
            l.Add(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
        }
        l.Add(new Vector2(0.21f, -0.5f));
        return l;
    }

    // ================================================================ Hình học

    private static float SignedArea(List<Vector2> p)
    {
        float a = 0f;
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 u = p[i], v = p[(i + 1) % p.Count];
            a += u.x * v.y - v.x * u.y;
        }
        return a * 0.5f;
    }

    /// <summary>Đưa tâm hộp bao về gốc + xếp theo chiều kim đồng hồ (giống Outline gốc).</summary>
    private static List<Vector2> Normalize(List<Vector2> p)
    {
        var l = new List<Vector2>(p);
        if (SignedArea(l) > 0f) l.Reverse();
        Vector2 min = l[0], max = l[0];
        foreach (Vector2 v in l) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }
        Vector2 c = (min + max) * 0.5f;
        for (int i = 0; i < l.Count; i++) l[i] -= c;
        return l;
    }

    private static Vector2 PolySize(List<Vector2> p)
    {
        Vector2 min = p[0], max = p[0];
        foreach (Vector2 v in p) { min = Vector2.Min(min, v); max = Vector2.Max(max, v); }
        return max - min;
    }

    /// <summary>Pháp tuyến hướng RA NGOÀI của cạnh có hướng t (đa giác chiều kim đồng hồ).</summary>
    private static Vector2 OutwardCW(Vector2 t) => new Vector2(-t.y, t.x);

    private static bool InsidePoly(List<Vector2> p, Vector2 q)
    {
        bool inside = false;
        for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
        {
            if ((p[i].y > q.y) != (p[j].y > q.y) &&
                q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
        }
        return inside;
    }

    private static float DistToEdges(List<Vector2> p, Vector2 q)
    {
        float best = float.MaxValue;
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Count], ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            best = Mathf.Min(best, Vector2.Distance(q, a + ab * t));
        }
        return best;
    }

    /// <summary>Thu nhỏ viền vào trong 'd' mét (mỗi đỉnh lùi theo phân giác, giới hạn ở góc nhọn).</summary>
    private static List<Vector2> InsetPoly(List<Vector2> p, float d)
    {
        if (d <= 0f) return new List<Vector2>(p);
        var l = new List<Vector2>();
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 prev = p[(i + p.Count - 1) % p.Count], cur = p[i], next = p[(i + 1) % p.Count];
            Vector2 n1 = -OutwardCW((cur - prev).normalized), n2 = -OutwardCW((next - cur).normalized);
            Vector2 bis = (n1 + n2).normalized;
            float cos = Mathf.Max(0.35f, Vector2.Dot(bis, n1));
            l.Add(cur + bis * (d / cos));
        }
        return l;
    }

    /// <summary>Đinh ở các góc LỒI, lùi vào trong; ít góc quá (tròn, toé) thì rải đều theo viền. 3..8 đinh.</summary>
    private static List<Vector2> PolyNailSpots(List<Vector2> p)
    {
        const float inset = 0.085f;
        var cands = new List<Vector2>();
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 prev = p[(i + p.Count - 1) % p.Count], cur = p[i], next = p[(i + 1) % p.Count];
            float cross = (cur.x - prev.x) * (next.y - prev.y) - (cur.y - prev.y) * (next.x - prev.x);
            if (cross >= 0f) continue; // góc lõm (đa giác chiều kim đồng hồ)
            Vector2 n1 = -OutwardCW((cur - prev).normalized), n2 = -OutwardCW((next - cur).normalized);
            Vector2 bis = (n1 + n2).normalized;
            float cos = Mathf.Max(0.3f, Vector2.Dot(bis, n1));
            Vector2 q = cur + bis * Mathf.Min(inset / cos, 0.22f);
            if (InsidePoly(p, q) && DistToEdges(p, q) > 0.04f && cands.TrueForAll(o => Vector2.Distance(o, q) > 0.14f)) cands.Add(q);
        }
        if (cands.Count < 3 || cands.Count > 10)
        {
            // Rải đều theo viền (lùi vào trong)
            cands.Clear();
            int n = Mathf.Clamp(Mathf.RoundToInt(PolyPerimeter(p) / 0.45f), 4, 7);
            for (int k = 0; k < n; k++)
            {
                Vector2 e = PointOnOutline(p, (k + 0.5f) / n, out Vector2 t);
                Vector2 q = e - OutwardCW(t) * inset;
                if (InsidePoly(p, q)) cands.Add(q);
            }
        }
        if (cands.Count > 8)
        {
            var thin = new List<Vector2>();
            for (int k = 0; k < 8; k++) thin.Add(cands[k * cands.Count / 8]);
            cands = thin;
        }
        return cands;
    }

    private static float PolyPerimeter(List<Vector2> p)
    {
        float s = 0f;
        for (int i = 0; i < p.Count; i++) s += Vector2.Distance(p[i], p[(i + 1) % p.Count]);
        return s;
    }

    /// <summary>Điểm ngẫu nhiên bên trong đa giác (cách viền >= margin).</summary>
    private static Vector2 RandomInside(List<Vector2> p, System.Random rnd, float margin)
    {
        Vector2 size = PolySize(p);
        for (int i = 0; i < 40; i++)
        {
            var q = new Vector2(((float)rnd.NextDouble() - 0.5f) * size.x, ((float)rnd.NextDouble() - 0.5f) * size.y);
            if (InsidePoly(p, q) && DistToEdges(p, q) >= margin) return q;
        }
        return Vector2.zero;
    }

    // ================================================================ Mesh đùn từ đa giác

    private static List<int> Triangulate(List<Vector2> p)
    {
        var idx = new List<int>();
        for (int i = 0; i < p.Count; i++) idx.Add(i);
        var tris = new List<int>();
        int guard = 0;
        while (idx.Count > 3 && guard++ < 2000)
        {
            bool clipped = false;
            for (int i = 0; i < idx.Count; i++)
            {
                int a = idx[(i + idx.Count - 1) % idx.Count], b = idx[i], c = idx[(i + 1) % idx.Count];
                Vector2 A = p[a], B = p[b], C = p[c];
                float cross = (B.x - A.x) * (C.y - A.y) - (B.y - A.y) * (C.x - A.x);
                if (cross >= 0f) continue; // không phải tai lồi
                bool blocked = false;
                foreach (int j in idx)
                {
                    if (j == a || j == b || j == c) continue;
                    if (InTri(p[j], A, B, C)) { blocked = true; break; }
                }
                if (blocked) continue;
                tris.Add(a); tris.Add(b); tris.Add(c);
                idx.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;
        }
        if (idx.Count == 3) { tris.Add(idx[0]); tris.Add(idx[1]); tris.Add(idx[2]); }
        return tris;
    }

    private static bool InTri(Vector2 q, Vector2 a, Vector2 b, Vector2 c)
    {
        float S(Vector2 p1, Vector2 p2, Vector2 p3) => (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        float d1 = S(q, a, b), d2 = S(q, b, c), d3 = S(q, c, a);
        bool neg = d1 < 0f || d2 < 0f || d3 < 0f, pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    /// <summary>Đa giác đùn dày 1 theo Z (từ -0.5 tới 0.5), flat shading. Scale Z khi dùng để đặt độ dày.</summary>
    private static Mesh BuildPolyMesh(List<Vector2> p)
    {
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var t = new List<int>();
        void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) (b, c) = (c, b);
            int s = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(normal); n.Add(normal); n.Add(normal);
            t.Add(s); t.Add(s + 1); t.Add(s + 2);
        }
        List<int> tris = Triangulate(p);
        for (int i = 0; i + 2 < tris.Count; i += 3)
        {
            Vector2 a = p[tris[i]], b = p[tris[i + 1]], c = p[tris[i + 2]];
            Tri(new Vector3(a.x, a.y, -0.5f), new Vector3(b.x, b.y, -0.5f), new Vector3(c.x, c.y, -0.5f), Vector3.back);
            Tri(new Vector3(a.x, a.y, 0.5f), new Vector3(b.x, b.y, 0.5f), new Vector3(c.x, c.y, 0.5f), Vector3.forward);
        }
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 a = p[i], b = p[(i + 1) % p.Count];
            Vector2 o2 = OutwardCW((b - a).normalized);
            var normal = new Vector3(o2.x, o2.y, 0f);
            Vector3 af = new Vector3(a.x, a.y, -0.5f), bf = new Vector3(b.x, b.y, -0.5f), ab = new Vector3(a.x, a.y, 0.5f), bb = new Vector3(b.x, b.y, 0.5f);
            Tri(af, bf, bb, normal);
            Tri(af, bb, ab, normal);
        }
        var mesh = new Mesh();
        mesh.SetVertices(v);
        mesh.SetNormals(n);
        mesh.SetTriangles(t, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>Lưu / ghi đè mesh đa giác (giữ GUID để prefab không mất liên kết).</summary>
    private static Mesh PolyMesh(string name, List<Vector2> p)
    {
        string path = $"{MeshDir}/LP_Poly_{name}.asset";
        Mesh built = BuildPolyMesh(p);
        built.name = "LP_Poly_" + name;
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(built, path);
            return built;
        }
        // Ghi thẳng dữ liệu (CopySerialized không cập nhật đỉnh của mesh asset đã có)
        existing.Clear();
        existing.SetVertices(built.vertices);
        existing.SetNormals(built.normals);
        existing.SetTriangles(built.triangles, 0);
        existing.RecalculateBounds();
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(built);
        return existing;
    }
}
