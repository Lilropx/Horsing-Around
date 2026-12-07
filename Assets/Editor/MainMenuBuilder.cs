using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Dựng UI Main Menu trong scene "Main Menu":
///   PLAY / TUTORIAL / SETTINGS / QUIT GAME
///   SETTINGS -> GAMEPLAY / GRAPHICS / AUDIO / CONTROLS / BACK
/// Menu: Tools > Horsing Around > Build Main Menu. Canvas cũ được tắt (không xoá) và đổi tên "(Old)".
/// Chạy lại sẽ dựng lại MainMenuCanvas từ đầu.
/// </summary>
public static class MainMenuBuilder
{
    private const string ScenePath = "Assets/Scenes/Main Menu.unity";
    private const string FontSourcePath = "Assets/ROGENZ (DEMO).ttf";
    private const string FontAssetPath = "Assets/Fonts/ROGENZ SDF.asset";
    private const string BackgroundPath = "Assets/2210.i126.012.S.m005.c13.scary horror house.jpg";
    private const string CanvasName = "MainMenuCanvas";

    private static readonly Color Accent = new Color(1f, 0.55f, 0.12f);
    private static readonly Color TextColor = new Color(0.78f, 0.76f, 0.72f);
    private static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

    private static TMP_FontAsset headFont;
    private static TMP_FontAsset bodyFont;

    [MenuItem("Tools/Horsing Around/Build Main Menu")]
    public static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        // --- Dọn: xoá canvas mới cũ, tắt canvas cũ, gỡ MainMenu cũ ---
        foreach (GameObject go in scene.GetRootGameObjects())
        {
            if (go.name == CanvasName) { Object.DestroyImmediate(go); continue; }

            foreach (MainMenu old in go.GetComponentsInChildren<MainMenu>(true))
                Object.DestroyImmediate(old);

            if (go.GetComponent<Canvas>() != null && go.activeSelf)
            {
                go.SetActive(false);
                if (!go.name.EndsWith("(Old)")) go.name += " (Old)";
            }
        }

        bodyFont = TMP_Settings.defaultFontAsset;
        headFont = GetOrCreateHeadFont() ?? bodyFont;
        EnsureEventSystem();

        // --- Canvas ---
        var canvasGO = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGO.layer = LayerMask.NameToLayer("UI");
        canvasGO.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        var canvas = (RectTransform)canvasGO.transform;

        BuildBackground(canvas);

        // --- Tiêu đề ---
        var title = Text(canvas, "Title", "HORSING AROUND", headFont, 120f, TextColor, TextAlignmentOptions.Left);
        Place(title.rectTransform, new Vector2(140f, -90f), new Vector2(1400f, 150f));
        var version = Text(canvas, "Version", "v" + Application.version, bodyFont, 26f, Accent, TextAlignmentOptions.Left);
        Place(version.rectTransform, new Vector2(148f, -235f), new Vector2(400f, 40f));

        // --- Vùng chứa các panel ---
        var root = new GameObject("Panels", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(canvas, false);
        Place(root, new Vector2(150f, -300f), new Vector2(1100f, 760f));

        var menu = canvasGO.AddComponent<MainMenu>();

        // MAIN
        RectTransform mainPanel = Panel(root, "MainPanel");
        Button play = MenuBtn(mainPanel, "PLAY");
        Button tutorial = MenuBtn(mainPanel, "TUTORIAL");
        Spacer(mainPanel, 28f);
        Button settings = MenuBtn(mainPanel, "SETTINGS");
        Spacer(mainPanel, 28f);
        Button quit = MenuBtn(mainPanel, "QUIT GAME");

        // SETTINGS
        RectTransform settingsPanel = Panel(root, "SettingsPanel");
        Header(settingsPanel, "SETTINGS");
        Button gameplayBtn = MenuBtn(settingsPanel, "GAMEPLAY");
        Button graphicsBtn = MenuBtn(settingsPanel, "GRAPHICS");
        Button audioBtn = MenuBtn(settingsPanel, "AUDIO");
        Button controlsBtn = MenuBtn(settingsPanel, "CONTROLS");
        Spacer(settingsPanel, 28f);
        Button settingsBack = MenuBtn(settingsPanel, "BACK");

        // GAMEPLAY
        RectTransform gameplayPanel = Panel(root, "GameplayPanel");
        Header(gameplayPanel, "GAMEPLAY");
        SliderRow(gameplayPanel, "MOUSE SENSITIVITY", SettingId.MouseSensitivity);
        StepperRow(gameplayPanel, "INVERT Y", SettingId.InvertY);
        StepperRow(gameplayPanel, "HEAD BOB", SettingId.HeadBob);
        SliderRow(gameplayPanel, "FIELD OF VIEW", SettingId.FieldOfView);
        Spacer(gameplayPanel, 28f);
        Button gameplayBack = MenuBtn(gameplayPanel, "BACK");

        // GRAPHICS
        RectTransform graphicsPanel = Panel(root, "GraphicsPanel");
        Header(graphicsPanel, "GRAPHICS");
        StepperRow(graphicsPanel, "QUALITY", SettingId.Quality);
        StepperRow(graphicsPanel, "RESOLUTION", SettingId.Resolution);
        StepperRow(graphicsPanel, "FULLSCREEN", SettingId.Fullscreen);
        StepperRow(graphicsPanel, "VSYNC", SettingId.VSync);
        Spacer(graphicsPanel, 28f);
        Button graphicsBack = MenuBtn(graphicsPanel, "BACK");

        // AUDIO
        RectTransform audioPanel = Panel(root, "AudioPanel");
        Header(audioPanel, "AUDIO");
        SliderRow(audioPanel, "MASTER VOLUME", SettingId.MasterVolume);
        Spacer(audioPanel, 28f);
        Button audioBack = MenuBtn(audioPanel, "BACK");

        // CONTROLS
        RectTransform controlsPanel = Panel(root, "ControlsPanel");
        Header(controlsPanel, "CONTROLS");
        var rowsContainer = new GameObject("Rows", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
        rowsContainer.transform.SetParent(controlsPanel, false);
        var rowsLayout = rowsContainer.GetComponent<VerticalLayoutGroup>();
        rowsLayout.spacing = 2f;
        rowsLayout.childControlWidth = rowsLayout.childControlHeight = true;
        rowsLayout.childForceExpandWidth = rowsLayout.childForceExpandHeight = false;
        var rowsLE = rowsContainer.GetComponent<LayoutElement>();
        rowsLE.preferredWidth = 900f;
        rowsLE.preferredHeight = 9 * 46f;
        RebindRow template = RebindTemplate(rowsContainer.transform);
        Spacer(controlsPanel, 18f);
        Button resetBtn = MenuBtn(controlsPanel, "RESET DEFAULTS", 40f);
        Button controlsBack = MenuBtn(controlsPanel, "BACK");

        var controls = controlsPanel.gameObject.AddComponent<ControlsPanel>();
        SetRef(controls, "rowTemplate", template);
        SetRef(controls, "container", rowsContainer.transform);

        // --- Nối sự kiện ---
        UnityEventTools.AddPersistentListener(play.onClick, menu.Play);
        UnityEventTools.AddPersistentListener(tutorial.onClick, menu.Tutorial);
        UnityEventTools.AddPersistentListener(quit.onClick, menu.Quit);
        UnityEventTools.AddPersistentListener(resetBtn.onClick, controls.ResetDefaults);

        OpenOnClick(settings, menu, settingsPanel);
        OpenOnClick(gameplayBtn, menu, gameplayPanel);
        OpenOnClick(graphicsBtn, menu, graphicsPanel);
        OpenOnClick(audioBtn, menu, audioPanel);
        OpenOnClick(controlsBtn, menu, controlsPanel);

        foreach (Button back in new[] { settingsBack, gameplayBack, graphicsBack, audioBack, controlsBack })
            UnityEventTools.AddPersistentListener(back.onClick, menu.Back);

        // --- Cấu hình MainMenu ---
        RectTransform[] all = { mainPanel, settingsPanel, gameplayPanel, graphicsPanel, audioPanel, controlsPanel };
        var so = new SerializedObject(menu);
        so.FindProperty("mainPanel").objectReferenceValue = mainPanel.gameObject;
        so.FindProperty("tutorialButton").objectReferenceValue = tutorial;
        SerializedProperty arr = so.FindProperty("panels");
        arr.arraySize = all.Length;
        for (int i = 0; i < all.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = all[i].gameObject;
        so.ApplyModifiedPropertiesWithoutUndo();

        // Chỉ panel chính bật sẵn
        foreach (RectTransform p in all) p.gameObject.SetActive(p == mainPanel);

        SetLayerRecursive(canvasGO, canvasGO.layer);
        Selection.activeGameObject = canvasGO;
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[MainMenuBuilder] Đã dựng Main Menu.");
    }

    // =====================================================================
    // KHỐI GIAO DIỆN
    // =====================================================================

    private static void BuildBackground(RectTransform canvas)
    {
        var bg = Img(canvas, "Background", Color.white);
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BackgroundPath);
        RectTransform bgRT = bg.rectTransform;

        if (sprite != null)
        {
            bg.sprite = sprite;
            // Phủ kín màn hình mà không méo hình
            bgRT.anchorMin = bgRT.anchorMax = new Vector2(0.5f, 0.5f);
            var fitter = bg.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
        }
        else
        {
            bg.color = new Color(0.05f, 0.05f, 0.06f);
            Stretch(bgRT);
        }
        bg.raycastTarget = false;

        // Tối toàn màn hình + vùng tối đậm bên trái để chữ dễ đọc
        var dim = Img(canvas, "Dim", new Color(0f, 0f, 0f, 0.35f));
        Stretch(dim.rectTransform);
        dim.raycastTarget = false;

        var shade = Img(canvas, "LeftShade", new Color(0f, 0f, 0f, 0.6f));
        Stretch(shade.rectTransform);
        shade.rectTransform.anchorMax = new Vector2(0.42f, 1f);
        shade.raycastTarget = false;

        var fade = Img(canvas, "LeftShadeFade", new Color(0f, 0f, 0f, 0.3f));
        Stretch(fade.rectTransform);
        fade.rectTransform.anchorMin = new Vector2(0.42f, 0f);
        fade.rectTransform.anchorMax = new Vector2(0.52f, 1f);
        fade.raycastTarget = false;
    }

    private static RectTransform Panel(RectTransform parent, string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        Stretch(rt);

        var layout = go.GetComponent<VerticalLayoutGroup>();
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.spacing = 4f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        return rt;
    }

    private static void Header(Transform parent, string text)
    {
        var t = Text(parent, "Header", text, headFont, 78f, Accent, TextAlignmentOptions.Left);
        Layout(t.gameObject, 900f, 100f);
    }

    private static void Spacer(Transform parent, float height)
    {
        var go = new GameObject("Spacer", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        Layout(go, 10f, height);
    }

    /// <summary>Nút chữ lớn kiểu menu (có hiệu ứng trượt + mũi tên).</summary>
    private static Button MenuBtn(Transform parent, string text, float fontSize = 54f)
    {
        var go = new GameObject(text + " Button", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = Clear; // trong suốt nhưng vẫn nhận chuột
        var button = go.GetComponent<Button>();
        button.transition = Selectable.Transition.None;
        Layout(go, 620f, fontSize + 14f);

        var content = new GameObject("Content", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(go.transform, false);
        Stretch(content);

        var label = Text(content, "Label", text, headFont, fontSize, TextColor, TextAlignmentOptions.Left);
        Stretch(label.rectTransform);
        label.raycastTarget = false;

        var arrow = Text(content, "Indicator", ">", bodyFont, fontSize * 0.8f, Accent, TextAlignmentOptions.Right);
        RectTransform a = arrow.rectTransform;
        a.anchorMin = new Vector2(0f, 0f);
        a.anchorMax = new Vector2(0f, 1f);
        a.pivot = new Vector2(1f, 0.5f);
        a.anchoredPosition = new Vector2(-12f, 0f);
        a.sizeDelta = new Vector2(40f, 0f);
        arrow.raycastTarget = false;
        arrow.gameObject.SetActive(false);

        var mb = go.AddComponent<MenuButton>();
        SetRef(mb, "label", label);
        SetRef(mb, "content", content);
        SetRef(mb, "indicator", arrow.gameObject);
        return button;
    }

    private static RectTransform Row(Transform parent, string label, out SettingControl control, SettingId id)
    {
        var go = new GameObject(label + " Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        go.transform.SetParent(parent, false);
        var layout = go.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.spacing = 16f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        Layout(go, 960f, 60f);

        var t = Text(go.transform, "Label", label, headFont, 40f, TextColor, TextAlignmentOptions.Left);
        Layout(t.gameObject, 440f, 60f);

        control = go.AddComponent<SettingControl>();
        var so = new SerializedObject(control);
        so.FindProperty("setting").intValue = (int)id;
        so.ApplyModifiedPropertiesWithoutUndo();
        return (RectTransform)go.transform;
    }

    private static void SliderRow(Transform parent, string label, SettingId id)
    {
        RectTransform row = Row(parent, label, out SettingControl control, id);

        GameObject sliderGO = DefaultControls.CreateSlider(new DefaultControls.Resources());
        sliderGO.transform.SetParent(row, false);
        Layout(sliderGO, 320f, 16f);
        sliderGO.transform.Find("Background").GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.15f);
        sliderGO.transform.Find("Fill Area/Fill").GetComponent<Image>().color = Accent;
        Image handle = sliderGO.transform.Find("Handle Slide Area/Handle").GetComponent<Image>();
        handle.color = Color.white;
        handle.rectTransform.sizeDelta = new Vector2(14f, 14f);

        var value = Text(row, "Value", "0", bodyFont, 32f, TextColor, TextAlignmentOptions.Left);
        Layout(value.gameObject, 140f, 60f);

        SetRef(control, "slider", sliderGO.GetComponent<Slider>());
        SetRef(control, "valueLabel", value);
    }

    private static void StepperRow(Transform parent, string label, SettingId id)
    {
        RectTransform row = Row(parent, label, out SettingControl control, id);

        Button prev = SmallBtn(row, "<");
        var value = Text(row, "Value", "-", bodyFont, 32f, Color.white, TextAlignmentOptions.Center);
        Layout(value.gameObject, 260f, 60f);
        Button next = SmallBtn(row, ">");

        SetRef(control, "prevButton", prev);
        SetRef(control, "nextButton", next);
        SetRef(control, "valueLabel", value);
    }

    private static Button SmallBtn(Transform parent, string text)
    {
        var go = new GameObject(text == "<" ? "Prev" : "Next", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = Clear;
        Layout(go, 50f, 56f);

        var t = Text(go.transform, "Label", text, bodyFont, 40f, Color.white, TextAlignmentOptions.Center);
        Stretch(t.rectTransform);

        var button = go.GetComponent<Button>();
        button.targetGraphic = t;
        ColorBlock cb = button.colors;
        cb.normalColor = TextColor;
        cb.highlightedColor = Accent;
        cb.selectedColor = Accent;
        cb.pressedColor = Color.white;
        button.colors = cb;
        return button;
    }

    private static RebindRow RebindTemplate(Transform parent)
    {
        var go = new GameObject("RowTemplate", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        go.transform.SetParent(parent, false);
        var layout = go.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.spacing = 16f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        Layout(go, 900f, 44f);

        var action = Text(go.transform, "Action", "ACTION", headFont, 32f, TextColor, TextAlignmentOptions.Left);
        Layout(action.gameObject, 440f, 44f);

        var btnGO = new GameObject("Binding", typeof(RectTransform), typeof(Image), typeof(Button));
        btnGO.transform.SetParent(go.transform, false);
        btnGO.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.06f);
        Layout(btnGO, 300f, 40f);

        var binding = Text(btnGO.transform, "Label", "KEY", bodyFont, 28f, Color.white, TextAlignmentOptions.Center);
        Stretch(binding.rectTransform);

        var button = btnGO.GetComponent<Button>();
        button.targetGraphic = binding;
        ColorBlock cb = button.colors;
        cb.normalColor = TextColor;
        cb.highlightedColor = Accent;
        cb.selectedColor = Accent;
        button.colors = cb;

        var row = go.AddComponent<RebindRow>();
        SetRef(row, "actionLabel", action);
        SetRef(row, "bindingLabel", binding);
        SetRef(row, "button", button);
        go.SetActive(false);
        return row;
    }

    // =====================================================================
    // HELPERS
    // =====================================================================

    private static void OpenOnClick(Button button, MainMenu menu, RectTransform panel)
    {
        UnityEventTools.AddObjectPersistentListener<GameObject>(button.onClick, menu.OpenPanel, panel.gameObject);
    }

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

    private static Image Img(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var img = go.GetComponent<Image>();
        img.color = color;
        return img;
    }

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

    // Neo góc trên-trái
    private static void Place(RectTransform rt, Vector2 pos, Vector2 size)
    {
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
    }

    private static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetLayerRecursive(GameObject go, int layer)
    {
        if (layer < 0) return;
        go.layer = layer;
        foreach (Transform c in go.transform) SetLayerRecursive(c.gameObject, layer);
    }

    private static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>(FindObjectsInactive.Include) != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }

    /// <summary>Tạo TMP Font Asset (dynamic) từ ROGENZ, fallback sang font mặc định cho số/chữ thường.</summary>
    private static TMP_FontAsset GetOrCreateHeadFont()
    {
        var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        if (existing != null) return existing;

        var font = AssetDatabase.LoadAssetAtPath<Font>(FontSourcePath);
        if (font == null) return null;

        try
        {
            if (!AssetDatabase.IsValidFolder("Assets/Fonts")) AssetDatabase.CreateFolder("Assets", "Fonts");

            TMP_FontAsset fa = TMP_FontAsset.CreateFontAsset(font);
            if (fa == null) return null;

            fa.name = "ROGENZ SDF";
            if (TMP_Settings.defaultFontAsset != null)
                fa.fallbackFontAssetTable = new List<TMP_FontAsset> { TMP_Settings.defaultFontAsset };

            AssetDatabase.CreateAsset(fa, FontAssetPath);
            fa.material.name = fa.name + " Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            foreach (Texture2D tex in fa.atlasTextures)
            {
                if (tex == null) continue;
                tex.name = fa.name + " Atlas";
                AssetDatabase.AddObjectToAsset(tex, fa);
            }
            AssetDatabase.SaveAssets();
            return fa;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[MainMenuBuilder] Không tạo được font ROGENZ, dùng font mặc định. " + e.Message);
            return null;
        }
    }
}
