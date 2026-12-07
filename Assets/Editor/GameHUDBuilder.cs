using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Dựng HUD trong scene đang mở (vd: LevelTest):
///   Góc trái trên : chỉ số dạng số lớn + icon (HP, Stamina, Sanity)
///   Bên dưới      : panel nhiệm vụ / tiến trình (trống, thêm nhiệm vụ ở QuestLog)
///   Góc phải dưới : túi đồ 3 ô
/// Menu: Tools > Horsing Around > Build Game HUD. Chạy lại sẽ dựng lại từ đầu.
/// StatBar cũ trong scene bị tắt (không xoá).
/// </summary>
public static class GameHUDBuilder
{
    private const string CanvasName = "GameHUD";
    private static readonly bool ShowSanityBar = false; // readonly (không const) để tránh cảnh báo "unreachable"
    private const string HeadFontPath = "Assets/Fonts/ROGENZ SDF.asset";
    private const string GlowDir = "Assets/Fonts";

    private static readonly Color HealthColor = new Color(0.45f, 1f, 0.55f);
    private static readonly Color StaminaColor = new Color(1f, 0.85f, 0.2f);
    private static readonly Color SanityColor = new Color(0.72f, 0.55f, 1f);
    private static readonly Color Accent = new Color(1f, 0.6f, 0.15f);
    private static readonly Color TextColor = new Color(0.9f, 0.88f, 0.82f);

    private static TMP_FontAsset headFont, bodyFont;
    private static Sprite roundFill, roundFrame;

    [MenuItem("Tools/Horsing Around/Build Game HUD")]
    public static void Build()
    {
        var scene = EditorSceneManager.GetActiveScene();

        var health = Object.FindFirstObjectByType<PlayerHealth>(FindObjectsInactive.Include);
        var stamina = Object.FindFirstObjectByType<PlayerStamina>(FindObjectsInactive.Include);
        var sanity = Object.FindFirstObjectByType<SanitySystem>(FindObjectsInactive.Include);
        var interact = Object.FindFirstObjectByType<PlayerInteract>(FindObjectsInactive.Include);

        if (interact == null && !EditorUtility.DisplayDialog("Build Game HUD",
                $"Scene \"{scene.name}\" không có Player (PlayerInteract). Vẫn dựng HUD?", "Dựng", "Huỷ"))
            return;

        Undo.SetCurrentGroupName("Build Game HUD");
        int undoGroup = Undo.GetCurrentGroup();

        // --- Dọn HUD cũ ---
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == CanvasName) Undo.DestroyObjectImmediate(root);
        }
        foreach (StatBar old in Object.FindObjectsByType<StatBar>(FindObjectsSortMode.None))
        {
            // Chỉ tắt thanh nằm trong UI (Canvas). StatBar gắn nhầm lên object khác (vd: Player)
            // mà bị tắt/đổi tên thì sẽ tắt luôn cả object đó -> chỉ cảnh báo.
            if (old.GetComponentInParent<Canvas>(true) == null)
            {
                Debug.LogWarning($"[GameHUDBuilder] Bỏ qua StatBar trên \"{old.name}\" vì không nằm trong Canvas " +
                                 "(có thể là component gắn nhầm, nên gỡ đi).", old);
                continue;
            }
            if (old.GetComponentInParent<PlayerInteract>(true) != null || old.GetComponentInParent<CharacterController>(true) != null)
                continue; // UI gắn trên người chơi (world-space): không đụng tới

            Undo.RecordObject(old.gameObject, "Disable old StatBar");
            old.gameObject.SetActive(false);
            if (!old.name.EndsWith("(Old)")) old.name += " (Old)";
        }

        // --- Tài nguyên ---
        bodyFont = TMP_Settings.defaultFontAsset;
        headFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(HeadFontPath) ?? bodyFont;
        roundFill = IconFactory.RoundedFill();
        roundFrame = IconFactory.RoundedFrame();
        AssignItemIcons();

        // --- Canvas ---
        var canvasGO = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Undo.RegisterCreatedObjectUndo(canvasGO, "Create HUD");
        var canvas = canvasGO.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.GetComponent<GraphicRaycaster>().enabled = false; // HUD không cần nhận chuột
        var canvasRT = (RectTransform)canvasGO.transform;

        // --- Góc trái trên: chỉ số + nhiệm vụ ---
        RectTransform left = New("TopLeft", canvasRT);
        left.anchorMin = left.anchorMax = left.pivot = new Vector2(0f, 1f);
        left.anchoredPosition = new Vector2(44f, -30f);
        left.sizeDelta = new Vector2(440f, 700f);
        var leftLayout = left.gameObject.AddComponent<VerticalLayoutGroup>();
        leftLayout.spacing = 0f;
        leftLayout.childAlignment = TextAnchor.UpperLeft;
        leftLayout.childControlWidth = leftLayout.childControlHeight = true;
        leftLayout.childForceExpandWidth = leftLayout.childForceExpandHeight = false;

        StatBar hpBar = StatRow(left, "Health", IconFactory.Health(), HealthColor);
        StatBar stBar = StatRow(left, "Stamina", IconFactory.Stamina(), StaminaColor);
        StatBar saBar = StatRow(left, "Sanity", IconFactory.Sanity(), SanityColor);
        // Sanity vẫn chạy ngầm (quái sợ sáng dùng) nhưng không hiện trên HUD. Đổi ShowSanityBar = true để hiện lại
        saBar.gameObject.SetActive(ShowSanityBar && sanity != null);

        Spacer(left, 14f);
        BuildQuestPanel(left);

        // --- Góc phải dưới: túi đồ ---
        BuildInventory(canvasRT);

        // --- Nối với Player ---
        if (health != null) SetRef(health, "healthBar", hpBar);
        if (stamina != null) SetRef(stamina, "staminaBar", stBar);
        if (sanity != null) SetRef(sanity, "sanityStatBar", saBar);

        if (interact != null && !interact.TryGetComponent(out PlayerInventory _))
            Undo.AddComponent<PlayerInventory>(interact.gameObject);

        if (Object.FindFirstObjectByType<QuestLog>(FindObjectsInactive.Include) == null)
        {
            var logGO = new GameObject("QuestLog", typeof(QuestLog));
            Undo.RegisterCreatedObjectUndo(logGO, "Create QuestLog");
        }

        SetLayerRecursive(canvasGO, LayerMask.NameToLayer("UI"));
        Undo.CollapseUndoOperations(undoGroup);
        Selection.activeGameObject = canvasGO;
        EditorSceneManager.MarkSceneDirty(scene);
        Debug.Log("[GameHUDBuilder] Đã dựng HUD. Nhớ Ctrl+S để lưu scene.");
    }

    // =====================================================================
    // CHỈ SỐ
    // =====================================================================

    private static StatBar StatRow(Transform parent, string name, Sprite iconSprite, Color color)
    {
        RectTransform row = New(name, parent);
        row.pivot = new Vector2(0f, 0.5f); // nảy to ra về bên phải
        Layout(row.gameObject, 360f, 66f);

        var icon = Img(row, "Icon", color, iconSprite);
        RectTransform ir = icon.rectTransform;
        ir.anchorMin = ir.anchorMax = new Vector2(0f, 0.5f);
        ir.pivot = new Vector2(0f, 0.5f);
        ir.anchoredPosition = new Vector2(0f, -2f);
        ir.sizeDelta = new Vector2(44f, 44f);
        icon.preserveAspect = true;

        var value = Text(row, "Value", "100/100", headFont, 62f, color, TextAlignmentOptions.Left);
        RectTransform vr = value.rectTransform;
        vr.anchorMin = new Vector2(0f, 0f);
        vr.anchorMax = new Vector2(1f, 1f);
        vr.offsetMin = new Vector2(56f, 0f);
        vr.offsetMax = Vector2.zero;
        value.fontSharedMaterial = GlowMaterial(name, color);

        var bar = row.gameObject.AddComponent<StatBar>();
        var so = new SerializedObject(bar);
        so.FindProperty("valueText").objectReferenceValue = value;
        so.FindProperty("icon").objectReferenceValue = icon;
        so.FindProperty("punchTarget").objectReferenceValue = row;
        so.FindProperty("normalColor").colorValue = color;
        so.ApplyModifiedPropertiesWithoutUndo();
        return bar;
    }

    /// <summary>Material phát sáng (glow) cho chữ số, mỗi màu 1 material.</summary>
    private static Material GlowMaterial(string name, Color color)
    {
        if (headFont == null || headFont.material == null) return null;

        string path = $"{GlowDir}/{headFont.name} Glow {name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = mat == null;
        if (isNew)
        {
            mat = new Material(headFont.material);
            Shader sdf = Shader.Find("TextMeshPro/Distance Field");
            if (sdf != null) mat.shader = sdf;
        }

        mat.EnableKeyword("GLOW_ON");
        mat.SetColor("_GlowColor", new Color(color.r, color.g, color.b, 0.55f));
        mat.SetFloat("_GlowOffset", 0f);
        mat.SetFloat("_GlowInner", 0.05f);
        mat.SetFloat("_GlowOuter", 0.35f);
        mat.SetFloat("_GlowPower", 0.75f);

        if (isNew) AssetDatabase.CreateAsset(mat, path);
        else EditorUtility.SetDirty(mat);
        return mat;
    }

    // =====================================================================
    // NHIỆM VỤ
    // =====================================================================

    private static void BuildQuestPanel(Transform parent)
    {
        RectTransform panel = New("QuestPanel", parent);
        var bg = panel.gameObject.AddComponent<Image>();
        bg.sprite = roundFill;
        bg.type = Image.Type.Sliced;
        bg.pixelsPerUnitMultiplier = 3f; // bo góc nhỏ lại
        bg.color = new Color(0f, 0f, 0f, 0.4f);
        bg.raycastTarget = false;

        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(16, 16, 12, 14);
        layout.spacing = 8f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        Layout(panel.gameObject, 400f, -1f);

        // Tiêu đề + tiền
        RectTransform header = New("Header", panel);
        var hl = header.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.childControlWidth = hl.childControlHeight = true;
        hl.childForceExpandWidth = true;
        hl.childForceExpandHeight = false;
        Layout(header.gameObject, -1f, 34f);
        Text(header, "Title", "TASKS", headFont, 32f, Accent, TextAlignmentOptions.Left);
        var money = Text(header, "Money", "$0 / $0", bodyFont, 22f, TextColor, TextAlignmentOptions.Right);

        // Thanh tiến độ
        RectTransform progress = New("Progress", panel);
        Layout(progress.gameObject, -1f, 6f);
        var pbg = progress.gameObject.AddComponent<Image>();
        pbg.color = new Color(1f, 1f, 1f, 0.12f);
        pbg.raycastTarget = false;
        var fill = Img(progress, "Fill", Accent, null);
        Stretch(fill.rectTransform);
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillAmount = 0f;
        // Image Filled cần sprite để cắt -> dùng sprite trắng có sẵn của UI
        fill.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

        // Danh sách
        RectTransform rows = New("Rows", panel);
        var rl = rows.gameObject.AddComponent<VerticalLayoutGroup>();
        rl.spacing = 4f;
        rl.childControlWidth = rl.childControlHeight = true;
        rl.childForceExpandWidth = true;
        rl.childForceExpandHeight = false;

        QuestRowUI template = QuestRowTemplate(rows);

        var empty = Text(panel, "Empty", "No tasks yet", bodyFont, 20f, new Color(1f, 1f, 1f, 0.35f), TextAlignmentOptions.Left);
        empty.fontStyle = FontStyles.Italic;
        Layout(empty.gameObject, -1f, 26f);

        var hud = panel.gameObject.AddComponent<QuestHUD>();
        var so = new SerializedObject(hud);
        so.FindProperty("moneyText").objectReferenceValue = money;
        so.FindProperty("progressFill").objectReferenceValue = fill;
        so.FindProperty("progressRoot").objectReferenceValue = progress.gameObject;
        so.FindProperty("rowTemplate").objectReferenceValue = template;
        so.FindProperty("rowContainer").objectReferenceValue = rows;
        so.FindProperty("emptyLabel").objectReferenceValue = empty.gameObject;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static QuestRowUI QuestRowTemplate(Transform parent)
    {
        RectTransform row = New("QuestRowTemplate", parent);
        var hl = row.gameObject.AddComponent<HorizontalLayoutGroup>();
        hl.spacing = 10f;
        hl.childAlignment = TextAnchor.MiddleLeft;
        hl.childControlWidth = hl.childControlHeight = true;
        hl.childForceExpandWidth = hl.childForceExpandHeight = false;
        Layout(row.gameObject, -1f, 28f);

        // Ô tick
        var box = Img(row, "Box", new Color(1f, 1f, 1f, 0.6f), roundFrame);
        box.type = Image.Type.Sliced;
        box.pixelsPerUnitMultiplier = 6f;
        Layout(box.gameObject, 20f, 20f);
        var check = Img(box.rectTransform, "Check", Accent, IconFactory.Check());
        Stretch(check.rectTransform);
        check.rectTransform.offsetMin = new Vector2(2f, 2f);
        check.rectTransform.offsetMax = new Vector2(-2f, -2f);
        check.enabled = false;

        var title = Text(row, "Title", "Quest", bodyFont, 22f, TextColor, TextAlignmentOptions.Left);
        title.overflowMode = TextOverflowModes.Ellipsis;
        var titleLE = title.gameObject.AddComponent<LayoutElement>();
        titleLE.flexibleWidth = 1f;
        titleLE.preferredHeight = 28f;

        var count = Text(row, "Count", "0/1", bodyFont, 22f, TextColor, TextAlignmentOptions.Right);
        Layout(count.gameObject, 60f, 28f);

        var ui = row.gameObject.AddComponent<QuestRowUI>();
        var so = new SerializedObject(ui);
        so.FindProperty("titleText").objectReferenceValue = title;
        so.FindProperty("countText").objectReferenceValue = count;
        so.FindProperty("checkFill").objectReferenceValue = check;
        so.ApplyModifiedPropertiesWithoutUndo();

        row.gameObject.SetActive(false);
        return ui;
    }

    // =====================================================================
    // TÚI ĐỒ
    // =====================================================================

    private static void BuildInventory(RectTransform canvas)
    {
        const int slotCount = 3;
        const float size = 92f, spacing = 16f;

        RectTransform bar = New("Inventory", canvas);
        bar.anchorMin = bar.anchorMax = bar.pivot = new Vector2(1f, 0f);
        bar.anchoredPosition = new Vector2(-48f, 40f);
        bar.sizeDelta = new Vector2(slotCount * size + (slotCount - 1) * spacing, size);

        var slots = new InventorySlotUI[slotCount];
        for (int i = 0; i < slotCount; i++)
        {
            RectTransform slot = New("Slot" + (i + 1), bar);
            slot.anchorMin = slot.anchorMax = new Vector2(0f, 0.5f);
            slot.pivot = new Vector2(0.5f, 0.5f);
            slot.sizeDelta = new Vector2(size, size);
            slot.anchoredPosition = new Vector2(size * 0.5f + i * (size + spacing), 0f);

            var bg = Img(slot, "Background", new Color(0f, 0f, 0f, 0.45f), roundFill);
            bg.type = Image.Type.Sliced;
            Stretch(bg.rectTransform);

            var frame = Img(slot, "Frame", new Color(1f, 1f, 1f, 0.18f), roundFrame);
            frame.type = Image.Type.Sliced;
            Stretch(frame.rectTransform);

            var icon = Img(slot, "Icon", Color.white, null);
            icon.preserveAspect = true;
            icon.rectTransform.sizeDelta = new Vector2(58f, 58f);
            icon.enabled = false;

            var number = Text(slot, "Number", (i + 1).ToString(), headFont, 24f, new Color(1f, 1f, 1f, 0.45f), TextAlignmentOptions.TopLeft);
            Stretch(number.rectTransform);
            number.rectTransform.offsetMin = new Vector2(9f, 0f);
            number.rectTransform.offsetMax = new Vector2(0f, -5f);

            var itemName = Text(slot, "Name", "", bodyFont, 15f, TextColor, TextAlignmentOptions.Center);
            Stretch(itemName.rectTransform);
            itemName.rectTransform.offsetMin = new Vector2(6f, 6f);
            itemName.rectTransform.offsetMax = new Vector2(-6f, -6f);
            itemName.textWrappingMode = TextWrappingModes.Normal;
            itemName.enabled = false;

            var ui = slot.gameObject.AddComponent<InventorySlotUI>();
            var so = new SerializedObject(ui);
            so.FindProperty("background").objectReferenceValue = bg;
            so.FindProperty("frame").objectReferenceValue = frame;
            so.FindProperty("icon").objectReferenceValue = icon;
            so.FindProperty("numberText").objectReferenceValue = number;
            so.FindProperty("nameText").objectReferenceValue = itemName;
            so.ApplyModifiedPropertiesWithoutUndo();
            slots[i] = ui;
        }

        var hud = bar.gameObject.AddComponent<InventoryHUD>();
        var hso = new SerializedObject(hud);
        SerializedProperty arr = hso.FindProperty("slots");
        arr.arraySize = slots.Length;
        for (int i = 0; i < slots.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = slots[i];
        hso.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>Gán icon cho các prefab vật phẩm đã tạo (Prefabs/Props) nếu chưa có.</summary>
    private static void AssignItemIcons()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (prefab == null || !prefab.TryGetComponent(out PickableItem item) || item.icon != null) continue;

            Sprite icon = IconFactory.ItemIcon(item.itemId);
            if (icon == null) continue;

            item.icon = icon;
            EditorUtility.SetDirty(prefab);
        }
        AssetDatabase.SaveAssets();
    }

    // =====================================================================
    // HELPERS
    // =====================================================================

    private static RectTransform New(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    private static void Spacer(Transform parent, float height) => Layout(New("Spacer", parent).gameObject, 10f, height);

    private static TextMeshProUGUI Text(Transform parent, string name, string text, TMP_FontAsset font,
        float size, Color color, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var t = go.GetComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.raycastTarget = false;
        return t;
    }

    private static Image Img(Transform parent, string name, Color color, Sprite sprite)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        img.sprite = sprite;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>-1 = không đặt kích thước đó.</summary>
    private static void Layout(GameObject go, float width, float height)
    {
        if (!go.TryGetComponent(out LayoutElement le)) le = go.AddComponent<LayoutElement>();
        le.preferredWidth = width;
        le.preferredHeight = height;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    private static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedProperties(); // có Undo
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        if (layer < 0) return;
        go.layer = layer;
        foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
    }
}
