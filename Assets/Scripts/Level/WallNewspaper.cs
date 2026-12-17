using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Tờ báo cũ dán trên tường phòng spawn (sảnh) ở vài màn cốt truyện, thay cho dòng thông báo level.
/// Trang báo được dựng sẵn bằng NewspaperBuilder (Editor) vào Resources/Newspapers/Newspaper_L{n}.
/// Nhìn + [E] để cầm lên đọc to; [E] lần nữa hoặc bước ra xa để dán lại.
/// </summary>
public class WallNewspaper : Interactable
{
    public const string Folder = "Newspapers/";
    private const float Width = 0.62f;     // m, cỡ một trang báo khổ nhỏ
    private const float Height = 1.55f;    // tâm tờ báo cao ngang tầm mắt ngựa
    private const float ReadDistance = 2.6f;

    private static GameObject reader;
    private static RawImage readerImage;
    private static WallNewspaper readingFrom;

    private Texture page;

    /// <summary>Màn này có tờ báo không (đã dựng sẵn trong Resources).</summary>
    public static Material MaterialFor(int level) => Resources.Load<Material>(Folder + "Newspaper_L" + level);

    /// <summary>Dán tờ báo lên mảng tường trống trong phòng (ưu tiên phòng spawn). Trả false nếu màn không có báo / không có chỗ.</summary>
    public static bool TryPlace(int level, RoomModule room)
    {
        if (room == null) return false;
        Material mat = MaterialFor(level);
        if (mat == null || mat.mainTexture == null) return false;
        // Cần mảng tường phẳng không cửa, không đồ treo; thử rộng trước rồi hẹp dần
        Vector3 pos = default;
        Quaternion rot = Quaternion.identity;
        bool found = false;
        foreach (float w in new[] { 1.0f, 0.8f })
            if (RenovationDirector.FindWallSpot(room, w, out pos, out rot)) { found = true; break; }
        if (!found) return false;

        Texture tex = mat.mainTexture;
        float h = Width * tex.height / Mathf.Max(1, tex.width);
        // Lệch nhẹ như dán vội (cố định theo level để mọi người chơi thấy giống nhau)
        float tilt = ((level * 37) % 7 - 3) * 0.9f;
        Vector3 into = rot * Vector3.forward;

        var go = new GameObject("WallNewspaper_L" + level);
        go.transform.SetParent(room.transform, true);
        go.transform.SetPositionAndRotation(pos + Vector3.up * Height - into * 0.012f, rot * Quaternion.Euler(0f, 0f, tilt));

        GameObject sheet = GameObject.CreatePrimitive(PrimitiveType.Quad); // mặt Quad nhìn về -Z = vào trong phòng
        DestroyCollider(sheet);
        sheet.name = "Sheet";
        sheet.transform.SetParent(go.transform, false);
        sheet.transform.localScale = new Vector3(Width, h, 1f);
        var r = sheet.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // 4 mẩu băng dính chéo góc
        Material tape = Resources.Load<Material>(Folder + "NewspaperTape");
        if (tape != null)
        {
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? -1f : 1f, sy = i < 2 ? 1f : -1f;
                GameObject t = GameObject.CreatePrimitive(PrimitiveType.Cube);
                DestroyCollider(t);
                t.name = "Tape";
                t.transform.SetParent(go.transform, false);
                t.transform.localPosition = new Vector3(sx * (Width * 0.5f - 0.02f), sy * (h * 0.5f - 0.02f), -0.002f);
                t.transform.localRotation = Quaternion.Euler(0f, 0f, sx * sy * 45f + (i - 1.5f) * 4f);
                t.transform.localScale = new Vector3(0.13f, 0.038f, 0.002f);
                var tr = t.GetComponent<MeshRenderer>();
                tr.sharedMaterial = tape;
                tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        int interactLayer = LayerMask.NameToLayer("Interactable"); // PlayerInteract chỉ bắn tia vào layer này
        if (interactLayer >= 0) go.layer = interactLayer;
        var box = go.AddComponent<BoxCollider>();
        box.size = new Vector3(Width, h, 0.03f);
        box.center = new Vector3(0f, 0f, -0.005f);

        var paper = go.AddComponent<WallNewspaper>();
        paper.page = tex;
        paper.promptMessage = "[E] Read the newspaper";
        return true;
    }

    private static void DestroyCollider(GameObject g)
    {
        if (g.TryGetComponent(out Collider c)) Destroy(c);
    }

    public override string OnLook() => readingFrom == this ? "[E] Put the newspaper back" : promptMessage;

    protected override void Interact()
    {
        if (readingFrom == this) Close();
        else Open();
    }

    private void Open()
    {
        EnsureReader();
        readerImage.texture = page;
        var fit = readerImage.GetComponent<AspectRatioFitter>();
        fit.aspectRatio = page.width / (float)Mathf.Max(1, page.height);
        reader.SetActive(true);
        readingFrom = this;
        AudioLibrary.PlayAt("Player/Items/Pickup", transform.position, 0.5f, 8f, null, 0.1f, 0f);
    }

    private static void Close()
    {
        if (reader != null) reader.SetActive(false);
        readingFrom = null;
    }

    private void Update()
    {
        if (readingFrom != this) return;
        Camera cam = Camera.main;
        if (cam == null || Vector3.Distance(cam.transform.position, transform.position) > ReadDistance) Close();
    }

    private void OnDestroy()
    {
        if (readingFrom == this) Close();
    }

    /// <summary>Lớp phủ đọc báo: nền tối + trang báo giữa màn hình, tạo lười một lần.</summary>
    private static void EnsureReader()
    {
        if (reader != null) return;
        reader = new GameObject("NewspaperReader", typeof(Canvas), typeof(CanvasScaler));
        DontDestroyOnLoad(reader);
        var canvas = reader.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 400;
        var scaler = reader.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(reader.transform, false);
        Stretch((RectTransform)dim.transform, Vector2.zero, Vector2.one);
        var dimImg = dim.GetComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.72f);
        dimImg.raycastTarget = false;

        var pageGo = new GameObject("Page", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
        pageGo.transform.SetParent(reader.transform, false);
        Stretch((RectTransform)pageGo.transform, new Vector2(0f, 0.07f), new Vector2(1f, 0.97f));
        readerImage = pageGo.GetComponent<RawImage>();
        readerImage.raycastTarget = false;
        pageGo.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;

        var hint = new GameObject("Hint", typeof(RectTransform), typeof(TextMeshProUGUI));
        hint.transform.SetParent(reader.transform, false);
        Stretch((RectTransform)hint.transform, new Vector2(0f, 0f), new Vector2(1f, 0.06f));
        var t = hint.GetComponent<TextMeshProUGUI>();
        t.text = "[E] Put it back";
        t.fontSize = 30f;
        t.alignment = TextAlignmentOptions.Center;
        t.color = new Color(1f, 0.95f, 0.85f, 0.85f);
        t.raycastTarget = false;

        reader.SetActive(false);
    }

    private static void Stretch(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min;
        rt.anchorMax = max;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
