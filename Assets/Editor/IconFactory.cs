using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Vẽ icon trắng đơn sắc (tô màu bằng Image.color) bằng code rồi lưu PNG dạng Sprite.
/// Hình được ghép từ hình chữ nhật xoay / đa giác / hình tròn, khử răng cưa bằng siêu lấy mẫu.
/// </summary>
public static class IconFactory
{
    public const string Dir = "Assets/Art/UI/Icons";
    private const int Size = 128;
    private const int Supersample = 4;

    private delegate bool Shape(Vector2 p);

    private struct Layer
    {
        public Shape shape;
        public bool add; // false = khoét lỗ
    }

    // ---------------- Icon chỉ số ----------------

    public static Sprite Health() => Get("Icon_Health", new List<Layer>
    {
        Add(Rect(0.5f, 0.5f, 0.26f, 0.82f)),
        Add(Rect(0.5f, 0.5f, 0.82f, 0.26f)),
    });

    public static Sprite Stamina() => Get("Icon_Stamina", new List<Layer>
    {
        Add(Poly(new Vector2(0.62f, 0.97f), new Vector2(0.16f, 0.42f), new Vector2(0.46f, 0.42f),
                 new Vector2(0.36f, 0.03f), new Vector2(0.84f, 0.6f), new Vector2(0.54f, 0.6f))),
    });

    public static Sprite Sanity() => Get("Icon_Sanity", new List<Layer>
    {
        Add(p => InCircle(p, new Vector2(0.5f, 0.12f), 0.62f) && InCircle(p, new Vector2(0.5f, 0.88f), 0.62f)),
        Cut(Circle(0.5f, 0.5f, 0.2f)),
        Add(Circle(0.5f, 0.5f, 0.11f)),
    });

    public static Sprite Check() => Get("Icon_Check", new List<Layer>
    {
        Add(Poly(new Vector2(0.08f, 0.52f), new Vector2(0.24f, 0.68f), new Vector2(0.42f, 0.5f),
                 new Vector2(0.78f, 0.9f), new Vector2(0.93f, 0.75f), new Vector2(0.42f, 0.2f))),
    });

    // ---------------- Khung ô (9-slice) ----------------

    /// <summary>Hình chữ nhật bo góc đặc, dùng làm nền ô (Image Type = Sliced).</summary>
    public static Sprite RoundedFill() => Get("UI_RoundedFill", new List<Layer>
    {
        Add(RoundRect(0.5f, 0.5f, 1f, 1f, 0.16f)),
    }, border: 32);

    /// <summary>Viền bo góc rỗng, dùng làm khung ô (Image Type = Sliced).</summary>
    public static Sprite RoundedFrame() => Get("UI_RoundedFrame", new List<Layer>
    {
        Add(RoundRect(0.5f, 0.5f, 1f, 1f, 0.16f)),
        Cut(RoundRect(0.5f, 0.5f, 0.92f, 0.92f, 0.12f)),
    }, border: 32);

    // ---------------- Icon vật phẩm ----------------

    public static Sprite ItemIcon(string itemId)
    {
        switch (itemId)
        {
            case "hammer": return Get("Item_Hammer", Tool(handleLen: 0.62f, handleW: 0.1f, headW: 0.44f, headH: 0.17f));
            case "sledgehammer": return Get("Item_Sledgehammer", Tool(handleLen: 0.78f, handleW: 0.1f, headW: 0.48f, headH: 0.27f));
            case "brush": return Get("Item_Mop", new List<Layer>
            {
                Add(Rect(0.62f, 0.6f, 0.07f, 0.78f, -35f)),           // cán
                Add(RoundRect(0.36f, 0.26f, 0.2f, 0.1f, 0.03f)),       // đầu lau
                Add(Rect(0.22f, 0.15f, 0.05f, 0.22f, 60f)), Add(Rect(0.3f, 0.12f, 0.05f, 0.22f, 25f)),
                Add(Rect(0.4f, 0.11f, 0.05f, 0.22f, -10f)), Add(Rect(0.48f, 0.14f, 0.05f, 0.2f, -40f)),
            });
            case "glass_pane": return Get("Item_GlassPane", new List<Layer>
            {
                Add(RoundRect(0.5f, 0.5f, 0.66f, 0.8f, 0.04f)),
                Cut(RoundRect(0.5f, 0.5f, 0.54f, 0.68f, 0.02f)),
                Add(Rect(0.42f, 0.58f, 0.05f, 0.34f, 35f)),
                Add(Rect(0.56f, 0.46f, 0.03f, 0.2f, 35f)),
            });
            case "plank": return Get("Item_Plank", new List<Layer>
            {
                Add(Rect(0.5f, 0.5f, 0.9f, 0.2f, 35f)),
                Cut(Circle(0.27f, 0.34f, 0.035f)),
                Cut(Circle(0.73f, 0.66f, 0.035f)),
            });
            case "wall_panel": return Get("Item_WallPanel", new List<Layer>
            {
                Add(RoundRect(0.5f, 0.5f, 0.72f, 0.72f, 0.04f)),
                Cut(Circle(0.22f, 0.22f, 0.04f)), Cut(Circle(0.78f, 0.22f, 0.04f)),
                Cut(Circle(0.22f, 0.78f, 0.04f)), Cut(Circle(0.78f, 0.78f, 0.04f)),
                Cut(Rect(0.5f, 0.5f, 0.02f, 0.5f)),
            });
            // Đồ ném
            case "throw_brick": return Get("Item_Brick", new List<Layer> { Add(Rect(0.5f, 0.5f, 0.78f, 0.32f, 12f)), Cut(Circle(0.38f, 0.53f, 0.05f)), Cut(Circle(0.62f, 0.47f, 0.05f)) });
            case "throw_can": return Get("Item_TinCan", new List<Layer> { Add(RoundRect(0.5f, 0.5f, 0.42f, 0.66f, 0.08f)), Cut(Rect(0.5f, 0.5f, 0.42f, 0.06f)), Cut(Rect(0.5f, 0.38f, 0.42f, 0.03f)) });
            case "throw_duck": return Get("Item_Duck", new List<Layer> { Add(Circle(0.45f, 0.4f, 0.24f)), Add(Circle(0.6f, 0.66f, 0.15f)), Add(Rect(0.78f, 0.64f, 0.14f, 0.06f)), Cut(Circle(0.63f, 0.7f, 0.025f)) });
            case "throw_boot": return Get("Item_Boot", new List<Layer> { Add(Poly(new Vector2(0.3f, 0.85f), new Vector2(0.52f, 0.85f), new Vector2(0.55f, 0.45f), new Vector2(0.86f, 0.38f), new Vector2(0.86f, 0.18f), new Vector2(0.22f, 0.18f))), Cut(Rect(0.54f, 0.22f, 0.64f, 0.03f)) });
            // Tấm vá nhiều hình + ván ép lớn
            case "panel_tall": return Get("Item_PanelTall", new List<Layer> { Add(RoundRect(0.5f, 0.5f, 0.36f, 0.8f, 0.03f)), Cut(Rect(0.5f, 0.5f, 0.02f, 0.6f)) });
            case "panel_wide": return Get("Item_PanelWide", new List<Layer> { Add(RoundRect(0.5f, 0.5f, 0.8f, 0.36f, 0.03f)), Cut(Rect(0.5f, 0.5f, 0.6f, 0.02f)) });
            case "panel_round": return Get("Item_PanelRound", new List<Layer> { Add(Circle(0.5f, 0.5f, 0.38f)), Cut(Circle(0.5f, 0.5f, 0.3f)), Add(Circle(0.5f, 0.5f, 0.27f)) });
            case "panel_triangle": return Get("Item_PanelTriangle", new List<Layer> { Add(Poly(new Vector2(0.5f, 0.86f), new Vector2(0.88f, 0.2f), new Vector2(0.12f, 0.2f))), Cut(Circle(0.5f, 0.42f, 0.05f)) });
            case "plywood_large": return Get("Item_Plywood", new List<Layer> { Add(RoundRect(0.5f, 0.5f, 0.56f, 0.82f, 0.02f)), Cut(Rect(0.5f, 0.5f, 0.44f, 0.04f)), Cut(Rect(0.5f, 0.5f, 0.04f, 0.6f)) });
            default: return null;
        }
    }

    // Búa: cán xiên 40 độ, đầu búa vuông góc ở đầu cán
    private static List<Layer> Tool(float handleLen, float handleW, float headW, float headH)
    {
        const float angle = -40f;
        Vector2 center = new Vector2(0.42f, 0.4f);
        Vector2 dir = Rotate(Vector2.up, angle);
        Vector2 top = center + dir * (handleLen * 0.5f);
        Vector2 grip = center - dir * (handleLen * 0.3f);

        return new List<Layer>
        {
            Add(Rect(center.x, center.y, handleW, handleLen, angle)),
            Add(Rect(grip.x, grip.y, handleW * 1.45f, handleLen * 0.36f, angle)),
            Add(Rect(top.x, top.y, headW, headH, angle)),
        };
    }

    private static List<Layer> Brush()
    {
        const float angle = -40f;
        Vector2 start = new Vector2(0.28f, 0.22f);
        Vector2 dir = Rotate(Vector2.up, angle);
        Vector2 handle = start + dir * 0.2f;
        Vector2 block = start + dir * 0.44f;
        Vector2 bristle = start + dir * 0.6f;

        var layers = new List<Layer>
        {
            Add(Rect(handle.x, handle.y, 0.1f, 0.42f, angle)),
            Add(Rect(block.x, block.y, 0.46f, 0.18f, angle)),
            Add(Rect(bristle.x, bristle.y, 0.4f, 0.12f, angle)),
        };
        // Răng lược: khoét các khe nhỏ trên phần lông
        Vector2 side = Rotate(Vector2.right, angle);
        for (int i = -2; i <= 2; i++)
        {
            Vector2 c = bristle + side * (i * 0.075f) + dir * 0.03f;
            layers.Add(Cut(Rect(c.x, c.y, 0.025f, 0.08f, angle)));
        }
        return layers;
    }

    // =====================================================================
    // RASTER
    // =====================================================================

    private static Sprite Get(string name, List<Layer> layers, int border = 0)
    {
        if (!AssetDatabase.IsValidFolder(Dir)) CreateFolder(Dir);
        string path = $"{Dir}/{name}.png";

        var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
        var pixels = new Color32[Size * Size];
        int ss = Supersample * Supersample;

        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                int hits = 0;
                for (int sy = 0; sy < Supersample; sy++)
                {
                    for (int sx = 0; sx < Supersample; sx++)
                    {
                        var p = new Vector2((x + (sx + 0.5f) / Supersample) / Size,
                                            (y + (sy + 0.5f) / Supersample) / Size);
                        if (Evaluate(layers, p)) hits++;
                    }
                }
                byte a = (byte)(255 * hits / ss);
                pixels[y * Size + x] = new Color32(255, 255, 255, a);
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.spriteBorder = new Vector4(border, border, border, border);
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    private static bool Evaluate(List<Layer> layers, Vector2 p)
    {
        bool inside = false;
        foreach (Layer l in layers)
        {
            if (l.shape(p)) inside = l.add;
        }
        return inside;
    }

    // ---------------- Hình cơ bản (toạ độ 0..1, y hướng lên) ----------------

    private static Layer Add(Shape s) => new Layer { shape = s, add = true };
    private static Layer Cut(Shape s) => new Layer { shape = s, add = false };

    private static Shape Rect(float cx, float cy, float w, float h, float angle = 0f)
    {
        var c = new Vector2(cx, cy);
        return p =>
        {
            Vector2 local = Rotate(p - c, -angle);
            return Mathf.Abs(local.x) <= w * 0.5f && Mathf.Abs(local.y) <= h * 0.5f;
        };
    }

    private static Shape RoundRect(float cx, float cy, float w, float h, float r)
    {
        return p =>
        {
            float dx = Mathf.Max(Mathf.Abs(p.x - cx) - (w * 0.5f - r), 0f);
            float dy = Mathf.Max(Mathf.Abs(p.y - cy) - (h * 0.5f - r), 0f);
            return dx * dx + dy * dy <= r * r;
        };
    }

    private static Shape Circle(float cx, float cy, float r) => p => InCircle(p, new Vector2(cx, cy), r);

    private static bool InCircle(Vector2 p, Vector2 c, float r) => (p - c).sqrMagnitude <= r * r;

    // Đa giác bất kỳ (kể cả lõm), quy tắc chẵn-lẻ
    private static Shape Poly(params Vector2[] pts)
    {
        return p =>
        {
            bool inside = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                if ((pts[i].y > p.y) != (pts[j].y > p.y)
                    && p.x < (pts[j].x - pts[i].x) * (p.y - pts[i].y) / (pts[j].y - pts[i].y) + pts[i].x)
                    inside = !inside;
            }
            return inside;
        };
    }

    private static Vector2 Rotate(Vector2 v, float degrees)
    {
        float r = degrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(r), sin = Mathf.Sin(r);
        return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
    }

    private static void CreateFolder(string path)
    {
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        if (!AssetDatabase.IsValidFolder(parent)) CreateFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
