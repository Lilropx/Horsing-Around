using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.LowLevel;

/// <summary>
/// Dựng tờ báo cũ dán tường cho VÀI màn cốt truyện (L1, L6, L9, L12, L15), theo mẫu báo giấy:
/// tên báo lớn, dòng phụ, 3 mục nhỏ, tít "BREAKING NEWS", cột bài bên trái, ảnh trắng đen + ô trích dẫn bên phải.
/// Ảnh chụp trong scene tạm (preview scene) từ prefab quái / phòng, chuyển trắng đen + hạt. Kết quả:
/// Assets/Resources/Newspapers/Newspaper_L{n}.png + .mat (WallNewspaper nạp theo số level, dán ở phòng spawn).
/// </summary>
public static class NewspaperBuilder
{
    private const string OutDir = "Assets/Resources/Newspapers";
    private const string FontDir = "Assets/Fonts/Newspaper";
    private const int W = 1080, H = 1350;          // tỉ lệ 4:5 như mẫu
    private const float Px = 0.01f;                // 1 px = 0.01 đơn vị khi dàn trang
    private static readonly Color Ink = new Color(0.19f, 0.15f, 0.14f);
    private static readonly Color PaperColor = new Color(0.99f, 0.94f, 0.87f);

    public class Issue
    {
        public int level;
        public string masthead = "THE GALLOP GAZETTE";
        public string tagline;
        public string[] strip;     // 3 mục nhỏ giữa các chấm
        public string kicker = "BREAKING NEWS";
        public string headline;
        public string[] body;
        public string caption;
        public string quote;
        public string monster;     // prefab quái (tuỳ chọn)
        public string room;        // prefab phòng (tuỳ chọn)
        public Vector3 monsterPos;
        public float monsterYaw;
        public Vector3 camPos, camLook; // dùng khi có phòng (toạ độ local phòng)
        public bool dark;          // chụp trong bóng tối bằng đèn pin
    }

    // Nội dung khớp GDD mục 11 (tài liệu từng level) + câu statement trong LevelPlan.
    public static readonly Issue[] Issues =
    {
        new Issue
        {
            level = 1,
            tagline = "Hollowmere's oldest paper - printed at dawn, read by candlelight",
            strip = new[] { "MONDAY, OCTOBER 3", "PRICE: 5 OATS", "WEATHER: LIGHT FOG" },
            headline = "BAKER GONE, CAT STILL BAKING",
            body = new[]
            {
                "Neighbours on Hollow Lane swear the little cottage still smells of warm bread, though the baker left it years ago. Lights flicker in the kitchen at night, and something purrs behind the oven door.",
                "A renovation crew has been hired to scrub six stains and replace three dead bulbs before the cottage is sold. Locals offer one piece of advice: keep the cat happy, and never overdo it. \"It purrs while you work,\" says a former tenant. \"Until it doesn't.\""
            },
            caption = "The cottage's last resident, photographed by the estate agent.",
            quote = "FEED THE CAT, NOT YOUR CURIOSITY",
            monster = "Assets/Prefabs/Monsters/BakerCat.prefab", monsterYaw = 200f,
        },
        new Issue
        {
            level = 6,
            tagline = "Hollowmere's oldest paper - printed at dawn, read by candlelight",
            strip = new[] { "THURSDAY, OCTOBER 13", "PRICE: 5 OATS", "WEATHER: STILL AIR" },
            kicker = "STRANGE BUT TRUE",
            headline = "OLD CARPENTER NEVER CLOCKED OUT",
            body = new[]
            {
                "Forty years at the workbench left him blind, but not deaf. Since the workshop closed, passers-by report the slow tap of a cane on the floorboards and the scrape of a saw in empty rooms.",
                "The new crew must patch and paint the walls. Experts recommend soft hooves and few words: every hammer blow, dropped can or shout carries through the house - and he follows the sound."
            },
            caption = "The workshop's owner in his final week of work.",
            quote = "HE CAN'T SEE YOU. HE DOESN'T NEED TO",
            monster = "Assets/Prefabs/Monsters/BlindWorker.prefab", monsterYaw = 205f,
        },
        new Issue
        {
            level = 9,
            tagline = "Hollowmere's oldest paper - printed at dawn, read by candlelight",
            strip = new[] { "SUNDAY, OCTOBER 23", "PRICE: 5 OATS", "WEATHER: DAMP" },
            kicker = "PUBLIC WARNING",
            headline = "SOMETHING SWIMS UNDER THE FLOORS",
            body = new[]
            {
                "Workers at the estate describe a fin cutting through the parquet \"like it was water\". Floorboards ripple, rusty nails rise from the cracks, and the gnawing never quite stops.",
                "The nails are the real danger. A cut leaves a trail, and whatever lives below can smell it. Wounded crew members are told to stop running and walk softly until the bleeding ends."
            },
            caption = "A rare sighting above the boards, taken moments before it dived.",
            quote = "IF YOU BLEED, STOP RUNNING",
            monster = "Assets/Prefabs/Monsters/FloorShark.prefab", monsterYaw = 230f,
        },
        new Issue
        {
            level = 12,
            tagline = "Hollowmere's oldest paper - printed at dawn, read by candlelight",
            strip = new[] { "FRIDAY, NOVEMBER 4", "PRICE: 5 OATS", "WEATHER: DUSTY WIND" },
            headline = "ONE OF THE CHAIRS IS BREATHING",
            body = new[]
            {
                "Every chair in the mansion has slept under a white sheet since the owners left. The cleaners counted eleven covered chairs on Monday. On Tuesday there were twelve.",
                "Crews are advised not to linger beside covered furniture and to keep their tools close. If a sheet starts to rise, do not wait to see what is underneath it."
            },
            caption = "The mansion's sitting room. Count the chairs.",
            quote = "COUNT THE CHAIRS BEFORE YOU SIT",
            room = "Assets/Prefabs/Rooms/Room_LivingRoom.prefab",
            monster = "Assets/Prefabs/Monsters/SheetLurker.prefab", monsterYaw = 160f,
        },
        new Issue
        {
            level = 15,
            tagline = "Hollowmere's oldest paper - printed at dawn, read by candlelight",
            strip = new[] { "SATURDAY, NOVEMBER 12", "PRICE: 5 OATS", "WEATHER: THUNDERSTORM" },
            kicker = "STORM WARNING",
            headline = "STORM CUTS POWER TO THE OLD MANOR",
            body = new[]
            {
                "Lightning struck the manor's chimney at midnight and every light in the house went dark. The fuse box is somewhere inside; nobody who went looking for it wants to talk about the trip.",
                "The crew must restore the power in total darkness. Move quietly, keep away from the covered furniture, and keep your flashlight ready for whatever waits in the shadows."
            },
            caption = "The fuse room, lit by a reporter's flashlight.",
            quote = "FIND THE FUSE BOX. DON'T MAKE A SOUND",
            room = "Assets/Prefabs/Rooms/Special_FuseBoxRoom.prefab", dark = true,
        },
    };

    [MenuItem("Tools/Horsing Around/Build Wall Newspapers")]
    public static void BuildAll()
    {
        Directory.CreateDirectory(OutDir);
        Fonts f = LoadFonts();
        foreach (Issue i in Issues) Build(i, f);
        EnsureTapeMaterial();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Newspaper] Built {Issues.Length} wall newspapers into {OutDir}");
    }

    /// <summary>Dựng 1 tờ (dùng khi test).</summary>
    public static string BuildOne(int level)
    {
        Directory.CreateDirectory(OutDir);
        Fonts f = LoadFonts();
        foreach (Issue i in Issues) if (i.level == level) { Build(i, f); EnsureTapeMaterial(); AssetDatabase.SaveAssets(); return OutDir + "/Newspaper_L" + level + ".png"; }
        return null;
    }

    // ---------------------------------------------------------------- fonts

    private class Fonts { public TMP_FontAsset title, body, italic; }

    private static Fonts LoadFonts()
    {
        return new Fonts
        {
            title = MakeFont(FontDir + "/PlayfairDisplay[wght].ttf"),
            body = MakeFont(FontDir + "/LibreBaskerville[wght].ttf"),
            italic = MakeFont(FontDir + "/LibreBaskerville-Italic[wght].ttf"),
        };
    }

    private static TMP_FontAsset MakeFont(string path)
    {
        var font = AssetDatabase.LoadAssetAtPath<Font>(path);
        if (font == null) throw new FileNotFoundException("Missing newspaper font", path);
        // Font động chỉ dùng lúc dựng trang trong Editor, không lưu thành asset
        return TMP_FontAsset.CreateFontAsset(font, 96, 10, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true);
    }

    // ---------------------------------------------------------------- build

    private static void Build(Issue iss, Fonts f)
    {
        Texture2D photo = RenderPhoto(iss, 1000, 702);
        Texture2D page = ComposePage(iss, f, photo);
        AgePaper(page, iss.level);

        string png = $"{OutDir}/Newspaper_L{iss.level}.png";
        File.WriteAllBytes(png, page.EncodeToPNG());
        Object.DestroyImmediate(photo);
        Object.DestroyImmediate(page);
        AssetDatabase.ImportAsset(png, ImportAssetOptions.ForceUpdate);
        var ti = (TextureImporter)AssetImporter.GetAtPath(png);
        ti.textureType = TextureImporterType.Default;
        ti.sRGBTexture = true;
        ti.mipmapEnabled = true;
        ti.anisoLevel = 4;
        ti.maxTextureSize = 2048;
        ti.wrapMode = TextureWrapMode.Clamp;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.SaveAndReimport();
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(png);

        string matPath = $"{OutDir}/Newspaper_L{iss.level}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Lowpoly/Materials/LP_ContractPaper.mat");
            mat = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(mat, matPath);
        }
        mat.SetTexture("_BaseMap", tex);
        mat.mainTexture = tex;
        mat.SetColor("_BaseColor", new Color(0.97f, 0.95f, 0.92f));
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
        EditorUtility.SetDirty(mat);
    }

    private static void EnsureTapeMaterial()
    {
        string path = OutDir + "/NewspaperTape.mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
        var src = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Lowpoly/Materials/LP_Tape.mat");
        var m = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", new Color(0.86f, 0.8f, 0.62f));
        AssetDatabase.CreateAsset(m, path);
    }

    // ---------------------------------------------------------------- photo

    private static GameObject Temp(Scene s, string name, params System.Type[] comps)
    {
        var g = new GameObject(name, comps) { hideFlags = HideFlags.HideAndDontSave }; // không làm bẩn scene đang mở
        SceneManager.MoveGameObjectToScene(g, s);
        return g;
    }

    private static Material Lit(Color c)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", 0.1f);
        return m;
    }

    private static Bounds RendererBounds(GameObject g)
    {
        var b = new Bounds(g.transform.position, Vector3.zero);
        bool any = false;
        foreach (Renderer r in g.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled || !r.gameObject.activeInHierarchy || r is ParticleSystemRenderer) continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }

    private static Texture2D RenderPhoto(Issue iss, int pw, int ph)
    {
        Scene s = EditorSceneManager.NewPreviewScene();
        var temps = new List<Object>();
        try
        {
            GameObject room = null, mon = null;
            if (iss.room != null)
            {
                room = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(iss.room), s);
                room.transform.position = Vector3.zero;
            }

            Bounds roomB = room != null ? RendererBounds(room) : new Bounds(Vector3.zero, new Vector3(6f, 3f, 6f));
            if (iss.monster != null)
            {
                mon = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(iss.monster), s);
                Vector3 p = room != null ? new Vector3(roomB.center.x + roomB.extents.x * 0.25f, 0f, roomB.center.z + roomB.extents.z * 0.3f) : Vector3.zero;
                mon.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, iss.monsterYaw, 0f));
            }

            var camGo = Temp(s, "NewsCam", typeof(Camera));
            var cam = camGo.GetComponent<Camera>();
            cam.scene = s;
            cam.cameraType = CameraType.Preview;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = iss.dark ? new Color(0.02f, 0.02f, 0.025f) : new Color(0.3f, 0.3f, 0.3f);
            cam.fieldOfView = room != null ? 62f : 30f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;

            if (room == null)
            {
                // Ảnh "phóng viên chụp vội": quái đứng trước góc tường giấy dán, flash từ máy ảnh
                Bounds mb = RendererBounds(mon);
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.hideFlags = HideFlags.HideAndDontSave;
                SceneManager.MoveGameObjectToScene(floor, s);
                floor.transform.position = new Vector3(mb.center.x, 0f, mb.center.z);
                floor.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.42f, 0.36f, 0.3f));
                var wall = GameObject.CreatePrimitive(PrimitiveType.Quad);
                wall.hideFlags = HideFlags.HideAndDontSave;
                SceneManager.MoveGameObjectToScene(wall, s);

                Vector3 dir = Quaternion.Euler(0f, iss.monsterYaw + 28f, 0f) * Vector3.forward; // hướng máy ảnh nhìn từ trước-chếch của quái
                float radius = Mathf.Max(mb.extents.y, Mathf.Max(mb.extents.x, mb.extents.z) * 0.8f);
                float dist = radius / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.95f;
                Vector3 target = mb.center + Vector3.down * mb.extents.y * 0.05f;
                camGo.transform.position = target + dir * dist + Vector3.up * mb.extents.y * 0.35f;
                camGo.transform.LookAt(target);

                wall.transform.position = target - dir * (Mathf.Max(mb.extents.x, mb.extents.z) + 1.2f) + Vector3.up * 0.5f;
                wall.transform.rotation = Quaternion.LookRotation(-dir);
                wall.transform.localScale = new Vector3(20f, 10f, 1f);
                wall.transform.position = new Vector3(wall.transform.position.x, 5f - 0.01f, wall.transform.position.z);
                wall.GetComponent<Renderer>().sharedMaterial = Lit(new Color(0.62f, 0.58f, 0.5f));
                floor.transform.localScale = Vector3.one * 3f;
                temps.Add(floor); temps.Add(wall);
            }
            else
            {
                // Góc phòng nhìn chéo vào giữa
                Vector3 c = roomB.center;
                Vector3 e = roomB.extents;
                camGo.transform.position = new Vector3(c.x - e.x * 0.78f, 1.55f, c.z - e.z * 0.78f);
                camGo.transform.LookAt(new Vector3(c.x + e.x * 0.35f, 0.75f, c.z + e.z * 0.35f));
                // Trần: vẫn dùng của phòng; chỉ cần ánh sáng
            }

            // Đèn: flash máy ảnh (spot gắn camera) + đèn phụ yếu
            var flash = Temp(s, "Flash", typeof(Light)).GetComponent<Light>();
            flash.type = LightType.Spot;
            flash.transform.SetPositionAndRotation(camGo.transform.position + camGo.transform.up * 0.15f, camGo.transform.rotation);
            flash.spotAngle = iss.dark ? 48f : 85f;
            flash.innerSpotAngle = iss.dark ? 18f : 40f;
            flash.range = 30f;
            flash.intensity = iss.dark ? 26f : 14f;
            flash.shadows = LightShadows.Soft;
            if (!iss.dark)
            {
                var fill = Temp(s, "Fill", typeof(Light)).GetComponent<Light>();
                fill.type = LightType.Directional;
                fill.intensity = room != null ? 0.55f : 0.2f;
                fill.transform.rotation = Quaternion.Euler(50f, camGo.transform.eulerAngles.y - 60f, 0f);
                fill.shadows = LightShadows.Soft;
            }
            else
            {
                var moon = Temp(s, "Moon", typeof(Light)).GetComponent<Light>();
                moon.type = LightType.Directional;
                moon.color = new Color(0.6f, 0.68f, 1f);
                moon.intensity = 0.12f;
                moon.transform.rotation = Quaternion.Euler(35f, camGo.transform.eulerAngles.y + 120f, 0f);
            }

            var rt = new RenderTexture(pw * 2, ph * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB); // MSAA đọc ra đen trong preview scene: vẽ x2 rồi thu nhỏ
            cam.targetTexture = rt;
            cam.Render();
            Texture2D tex = Half(ReadBack(rt));
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);

            ToBlackAndWhite(tex, iss.level, iss.dark);
            return tex;
        }
        finally
        {
            foreach (Object o in temps) if (o != null) Object.DestroyImmediate(o);
            EditorSceneManager.ClosePreviewScene(s); // huỷ mọi thứ còn lại trong scene tạm
        }
    }

    private static Texture2D ReadBack(RenderTexture rt)
    {
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        return tex;
    }

    /// <summary>Thu nhỏ 2x2 -> 1 (khử răng cưa).</summary>
    private static Texture2D Half(Texture2D big)
    {
        int w = big.width / 2, h = big.height / 2;
        Color32[] s = big.GetPixels32();
        var o = new Color32[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = (y * 2) * big.width + x * 2;
                Color32 a = s[i], b = s[i + 1], c = s[i + big.width], d = s[i + big.width + 1];
                o[y * w + x] = new Color32((byte)((a.r + b.r + c.r + d.r) / 4), (byte)((a.g + b.g + c.g + d.g) / 4), (byte)((a.b + b.b + c.b + d.b) / 4), 255);
            }
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
        t.SetPixels32(o);
        t.Apply();
        Object.DestroyImmediate(big);
        return t;
    }

    /// <summary>Ảnh báo cũ: trắng đen, tương phản mạnh, đen hơi bạc, hạt, tối 4 góc.</summary>
    private static void ToBlackAndWhite(Texture2D tex, int seed, bool dark)
    {
        var rng = new System.Random(seed * 7919);
        Color32[] px = tex.GetPixels32();
        int w = tex.width, h = tex.height;
        // Cân sáng: lấy trung bình để ảnh không quá tối / cháy
        double sum = 0;
        for (int i = 0; i < px.Length; i++) sum += (0.299 * px[i].r + 0.587 * px[i].g + 0.114 * px[i].b) / 255.0;
        float mean = (float)(sum / px.Length);
        float gain = Mathf.Clamp((dark ? 0.3f : 0.4f) / Mathf.Max(0.02f, mean), 0.6f, 3.5f);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                float l = (0.299f * px[i].r + 0.587f * px[i].g + 0.114f * px[i].b) / 255f * gain;
                l = Mathf.Clamp01((l - 0.5f) * 1.3f + 0.5f);
                l = Mathf.SmoothStep(0f, 1f, l) * 0.35f + l * 0.65f;
                float dx = (x / (float)w - 0.5f) * 2f, dy = (y / (float)h - 0.5f) * 2f;
                float vig = 1f - 0.42f * Mathf.Pow(Mathf.Clamp01((dx * dx + dy * dy) * 0.5f), 1.3f);
                l *= vig;
                l += ((float)rng.NextDouble() - 0.5f) * 0.11f;
                l = 0.08f + Mathf.Clamp01(l) * 0.86f; // mực in không đen tuyệt đối
                byte b = (byte)Mathf.RoundToInt(l * 255f);
                px[i] = new Color32(b, b, b, 255);
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
    }

    // ---------------------------------------------------------------- page layout

    private static Vector3 At(float x, float y, float w, float h, float z) =>
        new Vector3((x + w * 0.5f - W * 0.5f) * Px, (H * 0.5f - (y + h * 0.5f)) * Px, z);

    private static Material Unlit(Color c, Texture t = null)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        m.SetColor("_BaseColor", c);
        if (t != null) m.SetTexture("_BaseMap", t);
        return m;
    }

    private static void Rect(Scene s, float x, float y, float w, float h, Material m, float z = 0.01f)
    {
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.hideFlags = HideFlags.HideAndDontSave;
        Object.DestroyImmediate(q.GetComponent<Collider>());
        SceneManager.MoveGameObjectToScene(q, s);
        q.transform.position = At(x, y, w, h, z);
        q.transform.localScale = new Vector3(w * Px, h * Px, 1f);
        q.GetComponent<Renderer>().sharedMaterial = m;
    }

    private static TextMeshPro Text(Scene s, string txt, TMP_FontAsset font, float sizePx, float x, float y, float w, float h,
        TextAlignmentOptions align, bool autoSize = false, float minPx = 8f, float spacing = 0f, FontStyles style = FontStyles.Normal)
    {
        var g = new GameObject("Text", typeof(RectTransform)) { hideFlags = HideFlags.HideAndDontSave };
        SceneManager.MoveGameObjectToScene(g, s);
        var t = g.AddComponent<TextMeshPro>();
        t.font = font;
        t.text = txt;
        t.color = Ink;
        t.fontStyle = style;
        t.alignment = align;
        t.characterSpacing = spacing;
        t.textWrappingMode = TextWrappingModes.Normal;
        t.overflowMode = TextOverflowModes.Truncate;
        t.rectTransform.sizeDelta = new Vector2(w * Px, h * Px);
        g.transform.position = At(x, y, w, h, 0f);
        // TextMeshPro 3D: fontSize 10 = cao 1 đơn vị = 100px
        t.fontSize = sizePx * 0.1f;
        if (autoSize)
        {
            t.enableAutoSizing = true;
            t.fontSizeMax = sizePx * 0.1f;
            t.fontSizeMin = minPx * 0.1f;
        }
        t.ForceMeshUpdate();
        return t;
    }

    private static Texture2D ComposePage(Issue iss, Fonts f, Texture2D photo)
    {
        Scene s = EditorSceneManager.NewPreviewScene();
        try
        {
            Material ink = Unlit(Ink);
            Rect(s, 0, 0, W, H, Unlit(PaperColor), 0.05f);

            const float L = 82f, R = 998f, CW = R - L;
            void Rule(float y, float t) => Rect(s, L, y, CW, t, ink);

            // Đầu báo
            Rule(70f, 7f); Rule(84f, 3f);
            Text(s, iss.masthead, f.title, 132f, L - 10f, 96f, CW + 20f, 160f, TextAlignmentOptions.Center, true, 60f, 2f);
            Text(s, iss.tagline, f.body, 27f, L, 262f, CW, 44f, TextAlignmentOptions.Center, true, 18f);
            Rule(316f, 3f); Rule(326f, 7f);

            // Dải 3 mục nhỏ ngăn bởi chấm tròn
            float segW = CW / 3f;
            for (int k = 0; k < 3; k++)
            {
                TextMeshPro st = Text(s, iss.strip[k], f.body, 19f, L + segW * k + 22f, 346f, segW - 44f, 40f, TextAlignmentOptions.Center, true, 13f, 6f, FontStyles.Bold);
                st.textWrappingMode = TextWrappingModes.NoWrap; // dải ngày tháng luôn 1 dòng, tự thu nhỏ chữ
                st.ForceMeshUpdate();
                if (k < 2)
                {
                    float cx = L + segW * (k + 1);
                    Text(s, "●", f.body, 22f, cx - 14f, 346f, 28f, 40f, TextAlignmentOptions.Center);
                }
            }
            Rule(398f, 3f);

            // Tít lớn
            Text(s, iss.kicker, f.title, 118f, L - 4f, 410f, CW + 8f, 132f, TextAlignmentOptions.Center, true, 50f, 0f, FontStyles.Bold);
            Rule(552f, 7f); Rule(566f, 3f);

            // Cột trái: tiêu đề bài + nội dung
            const float LW = 384f;
            TextMeshPro head = Text(s, iss.headline, f.title, 46f, L, 592f, LW, 150f, TextAlignmentOptions.TopLeft, true, 28f, 0f, FontStyles.Bold);
            head.ForceMeshUpdate();
            float headH = Mathf.Min(150f, head.textBounds.size.y / Px) + 26f;
            string body = string.Join("\n\n", iss.body);
            Text(s, body, f.body, 23f, L, 592f + headH, LW, 1238f - (592f + headH), TextAlignmentOptions.TopJustified, true, 13f);

            // Cột phải: ảnh + chú thích + ô trích dẫn
            const float PX0 = 512f, PW = R - PX0;
            float ph = PW * photo.height / photo.width;
            Rect(s, PX0, 592f, PW, ph, Unlit(Color.white, photo));
            Text(s, iss.caption, f.italic, 16f, PX0, 592f + ph + 8f, PW, 44f, TextAlignmentOptions.TopLeft, true, 11f);

            float qy = 592f + ph + 64f, qh = 1238f - qy;
            Rect(s, PX0, qy, PW, 3f, ink); Rect(s, PX0, qy + qh - 3f, PW, 3f, ink);
            Rect(s, PX0, qy, 3f, qh, ink); Rect(s, R - 3f, qy, 3f, qh, ink);
            Text(s, "\u201C\u00A0" + iss.quote + "\u00A0\u201D", f.body, 40f, PX0 + 36f, qy + 22f, PW - 72f, qh - 44f, TextAlignmentOptions.Center, true, 20f, 0f, FontStyles.Bold);

            // Chân báo
            Rule(1262f, 3f); Rule(1274f, 7f);

            var camGo = new GameObject("PageCam", typeof(Camera)) { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(camGo, s);
            var cam = camGo.GetComponent<Camera>();
            cam.scene = s;
            cam.cameraType = CameraType.Preview;
            cam.orthographic = true;
            cam.orthographicSize = H * 0.5f * Px;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = PaperColor;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 50f;
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            camGo.transform.rotation = Quaternion.identity;

            var rt = new RenderTexture(W * 2, H * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.aspect = W / (float)H;
            cam.targetTexture = rt;
            cam.Render();
            Texture2D page = Half(ReadBack(rt));
            cam.targetTexture = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            return page;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(s);
        }
    }

    /// <summary>Giấy cũ: thớ giấy, mép ngả vàng, vài vết ố, nếp gấp ngang.</summary>
    private static void AgePaper(Texture2D page, int seed)
    {
        var rng = new System.Random(seed * 104729);
        Color[] px = page.GetPixels();
        int w = page.width, h = page.height;
        var stains = new List<Vector4>(); // x, y, bán kính, độ đậm
        int n = 2 + rng.Next(3);
        for (int i = 0; i < n; i++)
            stains.Add(new Vector4((float)rng.NextDouble() * w, (float)rng.NextDouble() * h, 40f + (float)rng.NextDouble() * 120f, 0.03f + (float)rng.NextDouble() * 0.04f));
        float fold = h * (0.46f + (float)rng.NextDouble() * 0.06f);
        Color stainCol = new Color(0.62f, 0.45f, 0.25f);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                Color c = px[i];
                // thớ giấy: nhiễu tần số thấp + hạt
                float fiber = Mathf.PerlinNoise(x * 0.03f + seed, y * 0.03f) * 0.02f + Mathf.PerlinNoise(x * 0.003f, y * 0.003f + seed) * 0.035f;
                float grain = ((float)rng.NextDouble() - 0.5f) * 0.025f;
                float k = 1f - fiber + grain;
                // mép ngả vàng / tối
                float ex = Mathf.Min(x, w - 1 - x) / (float)w, ey = Mathf.Min(y, h - 1 - y) / (float)h;
                float edge = Mathf.Clamp01(1f - Mathf.Min(ex, ey) / 0.06f);
                c = Color.Lerp(c * k, c * new Color(0.86f, 0.74f, 0.55f), edge * 0.45f);
                // vết ố
                foreach (Vector4 s in stains)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(s.x, s.y)) / s.z;
                    if (d >= 1.15f) continue;
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.95f) / 0.12f) * 0.8f;   // viền đậm hơn như vết tách cà phê
                    float fill = Mathf.Clamp01(1f - d) * 0.5f;
                    c = Color.Lerp(c, c * stainCol, (ring + fill) * s.w * 4f);
                }
                // nếp gấp
                float fd = y - fold;
                if (fd > -3f && fd < 0f) c *= 0.9f;
                else if (fd >= 0f && fd < 4f) c = Color.Lerp(c, Color.white, 0.12f);
                c.a = 1f;
                px[i] = c;
            }
        }
        page.SetPixels(px);
        page.Apply();
    }
}
