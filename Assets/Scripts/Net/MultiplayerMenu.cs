using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Nút CO-OP + panel chơi online trong Main Menu, dựng lúc chạy bằng cách nhân bản nút sẵn có (giữ đúng style):
/// HOST GAME (tạo phòng, cả phòng vào nhà) / nhập mã + JOIN / dòng trạng thái / BACK.
/// </summary>
public class MultiplayerMenu : MonoBehaviour
{
    private MainMenu menu;
    private GameObject panel;
    private Button hostButton, joinButton, backButton;
    private TMP_InputField codeField, nameField;
    private TextMeshProUGUI statusText;
    private TMP_FontAsset menuFont;

    public void Init(MainMenu mainMenu, GameObject mainPanel)
    {
        menu = mainMenu;
        Transform template = mainPanel.transform.Find("PLAY Button");
        if (template == null) { Debug.LogWarning("[MultiplayerMenu] Không thấy nút mẫu"); return; }

        Transform tplLabel = template.Find("Content/Label");
        if (tplLabel != null) menuFont = tplLabel.GetComponent<TMP_Text>().font;

        // Nút CO-OP ngay dưới TUTORIAL
        Button coop = CloneButton(template, mainPanel.transform, "CO-OP");
        Transform tut = mainPanel.transform.Find("TUTORIAL Button");
        coop.transform.SetSiblingIndex(tut != null ? tut.GetSiblingIndex() + 1 : 1);

        // Panel: bản sao khung MainPanel (giữ layout), xoá con rồi dựng lại
        panel = Instantiate(mainPanel, mainPanel.transform.parent);
        panel.name = "MultiplayerPanel";
        for (int i = panel.transform.childCount - 1; i >= 0; i--) DestroyImmediate(panel.transform.GetChild(i).gameObject);

        Label("Title", $"CO-OP  <size=60%>(BETA - up to 6 players)</size>  <size=40%><color=#9A9080>build #{NetProtocol.Version}</color></size>", 44, 70f); // 2 máy phải cùng số build mới chơi chung được
        // Tên + màu capsule (lưu ngay khi đổi)
        nameField = TextField(template, "YOUR NAME", PlayerProfile.MaxNameLength, false);
        nameField.SetTextWithoutNotify(PlayerProfile.Name);
        nameField.onEndEdit.AddListener(v => PlayerProfile.Name = v);
        nameField.onValueChanged.AddListener(v => PlayerProfile.Name = v);
        ColorRow();
        Spacer(10f);
        hostButton = CloneButton(template, panel.transform, "HOST GAME");
        Spacer(14f);
        codeField = TextField(template, "ENTER ROOM CODE", 12, true);
        joinButton = CloneButton(template, panel.transform, "JOIN");
        statusText = Label("Status", "", 26, 60f);
        statusText.color = new Color(1f, 0.8f, 0.45f);
        Spacer(14f);
        backButton = CloneButton(template, panel.transform, "BACK");

        coop.onClick.AddListener(() => { menu.OpenPanel(panel); SetStatus(NetSession.LastMessage); });
        hostButton.onClick.AddListener(Host);
        joinButton.onClick.AddListener(Join);
        codeField.onSubmit.AddListener(_ => Join());
        backButton.onClick.AddListener(() => menu.Back());

        LayoutCrewConsole();
        panel.SetActive(false);
        menu.RegisterPanel(panel);
        NetSession.StatusChanged += SetStatus;
    }

    private void LayoutCrewConsole()
    {
        var root = (RectTransform)panel.transform;
        root.SetParent(menu.transform, false);
        root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f,0.5f);
        root.anchoredPosition = Vector2.zero;
        root.sizeDelta = new Vector2(1360,875);
        root.GetComponent<VerticalLayoutGroup>().enabled = false;
        foreach (Transform t in root)
            if (t.name == "Spacer") t.gameObject.SetActive(false);
        var shell = TruckConsole.Art(root,"Radio housing","Steel",Vector2.zero,root.sizeDelta);
        shell.rectTransform.SetAsFirstSibling();
        shell.raycastTarget = true;
        // Nền tối phủ cả màn hình (như bảng Settings): không để chữ logo / biển menu lòi ra mép bảng
        var backdrop = UIFactory.Image(root,"Backdrop",null,new Color(0.015f,0.025f,0.02f,0.94f),Vector2.one*0.5f,Vector2.zero,new Vector2(6000,4000));
        backdrop.rectTransform.SetAsFirstSibling();
        backdrop.raycastTarget = true;
        var badge = TruckConsole.Art(root,"Enamel header","Badge",new Vector2(0,341),new Vector2(600,92));
        var title = root.Find("Title").GetComponent<TMP_Text>();
        title.text = "CREW ROSTER";
        title.color = TruckConsole.Dim;
        title.alignment = TextAlignmentOptions.Center;
        Place(title.transform,0,341,550,82);
        title.transform.SetAsLastSibling();
        UIFactory.Text(root,"Crew label","CREW CUSTOMIZATION",28,new Color32(225,206,163,255),Vector2.one*0.5f,new Vector2(-261,245),new Vector2(690,50),TextAlignmentOptions.Left);
        Place(nameField.transform,-262,181,690,66);
        Place(root.Find("HOODIERow"),-262,109,690,50);
        Place(root.Find("HORSERow"),-262,52,690,50);
        Place(root.Find("OVERALLSRow"),-262,-5,690,50);
        Place(codeField.transform,-262,-117,690,64);
        UIFactory.Text(root,"Room label","ROOM CODE",25,new Color32(225,206,163,255),Vector2.one*0.5f,new Vector2(-263,-67),new Vector2(690,36),TextAlignmentOptions.Left);
        foreach(var field in new[]{nameField,codeField}) {
            field.textComponent.fontSize=30;
            if(field.placeholder is TMP_Text ph) ph.fontSize=28;
        }
        StyleKey(hostButton,-435,-211,324); StyleKey(joinButton,-82,-211,324);
        StyleKey(backButton,-498,-345,214);
        Place(statusText.transform,-218,-276,778,57);
        statusText.fontSize=22;
        var preview=root.Find("HorsePreview");
        Place(preview,360,-14,430,520);
        UIFactory.Text(root,"Preview label","PLAYER MODEL",28,new Color32(225,206,163,255),Vector2.one*0.5f,new Vector2(360,273),new Vector2(440,45));
        UIFactory.Text(root,"Rotate hint","Drag to rotate",23,new Color32(225,206,163,255),Vector2.one*0.5f,new Vector2(360,-310),new Vector2(440,42));
    }

    private static void Place(Transform t,float x,float y,float w,float h)
    {
        var rt=(RectTransform)t;
        rt.anchorMin=rt.anchorMax=rt.pivot=Vector2.one*0.5f;
        rt.sizeDelta=new Vector2(w,h);
        rt.anchoredPosition=new Vector2(x,y);
    }

    private static void StyleKey(Button button,float x,float y,float width)
    {
        Place(button.transform,x,y,width,62);
        var old=button.GetComponent<MenuButton>();
        if(old!=null) old.enabled=false;
        button.transform.Find("Content/Indicator")?.gameObject.SetActive(false);
        var label=button.transform.Find("Content/Label").GetComponent<TMP_Text>();
        label.alignment=TextAlignmentOptions.Center;
        label.fontSize=28;
        label.color=TruckConsole.Dim;
        var img=button.GetComponent<Image>();
        img.color=new Color32(225,206,163,255);
        button.transition=Selectable.Transition.ColorTint;
    }
    private void Start()
    {
        // Vừa bị đưa về menu vì mất phòng (host thoát, rớt mạng): mở sẵn panel và báo lý do
        if (panel != null && !string.IsNullOrEmpty(NetSession.LastMessage))
        {
            menu.OpenPanel(panel);
            SetStatus(NetSession.LastMessage);
        }
    }

    private void OnDestroy() => NetSession.StatusChanged -= SetStatus;

    private void Update()
    {
        if (panel == null || !panel.activeInHierarchy) return;
        bool busy = NetSession.Busy || NetSession.InSession;
        hostButton.interactable = !busy;
        joinButton.interactable = !busy && codeField.text.Trim().Length > 0;
        codeField.interactable = !busy;
        nameField.interactable = !busy; // đổi tên / màu trước khi vào phòng
        backButton.interactable = !NetSession.Busy;
    }

    private async void Host()
    {
        string err = await NetSession.Ensure().HostAsync();
        if (err != null) SetStatus(err);
    }

    private async void Join()
    {
        if (NetSession.Busy || NetSession.InSession || codeField.text.Trim().Length == 0) return;
        string err = await NetSession.Ensure().JoinAsync(codeField.text);
        if (err != null) SetStatus(err);
    }

    private void SetStatus(string s)
    {
        if (statusText != null) statusText.text = s ?? "";
    }

    // ================================================================ Dựng UI

    private static Button CloneButton(Transform template, Transform parent, string text)
    {
        GameObject go = Instantiate(template.gameObject, parent);
        go.name = text + " Button";
        var b = go.GetComponent<Button>();
        b.onClick = new Button.ButtonClickedEvent(); // bỏ lệnh PLAY chép theo từ nút mẫu
        Transform label = go.transform.Find("Content/Label");
        if (label != null) label.GetComponent<TMP_Text>().text = text;
        return b;
    }

    private TextMeshProUGUI Label(string name, string text, float size, float height)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI), typeof(LayoutElement));
        go.transform.SetParent(panel.transform, false);
        go.GetComponent<LayoutElement>().preferredHeight = height;
        var t = go.GetComponent<TextMeshProUGUI>();
        if (menuFont != null) t.font = menuFont;
        else if (UIFactory.Font != null) t.font = UIFactory.Font;
        t.text = text;
        t.fontSize = size;
        t.alignment = TextAlignmentOptions.Left;
        t.color = new Color(0.9f, 0.88f, 0.84f);
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.Normal;
        return t;
    }

    private void Spacer(float h)
    {
        var go = new GameObject("Spacer", typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(panel.transform, false);
        go.GetComponent<LayoutElement>().preferredHeight = h;
    }

    /// <summary>Ba hàng chọn màu nhân vật: áo hoodie (có AUTO = theo thứ tự vào phòng), bộ lông ngựa, quần yếm. Ô đang chọn có viền trắng.</summary>
    private void ColorRow()
    {
        var coatCols = new Color[PlayerProfile.Coats.Length];
        var maneCols = new Color[PlayerProfile.Coats.Length];
        for (int i = 0; i < coatCols.Length; i++) { coatCols[i] = PlayerProfile.Coats[i].head; maneCols[i] = PlayerProfile.Coats[i].mane; }
        SwatchRow("HOODIE", PlayerProfile.Palette, null, true, () => PlayerProfile.ColorIndex, v => PlayerProfile.ColorIndex = v);
        SwatchRow("HORSE", coatCols, maneCols, false, () => PlayerProfile.CoatIndex, v => PlayerProfile.CoatIndex = v);
        SwatchRow("OVERALLS", PlayerProfile.PantsColors, null, false, () => PlayerProfile.PantsIndex, v => PlayerProfile.PantsIndex = v);
        HorsePreview.Create(panel.transform, new Vector2(340f, 470f), new Vector2(30f, 0f));
        RefreshSwatches();
    }

    private readonly System.Collections.Generic.List<(UnityEngine.UI.Outline ring, int index, System.Func<int> get)> rings =
        new System.Collections.Generic.List<(UnityEngine.UI.Outline, int, System.Func<int>)>();

    private void SwatchRow(string title, Color[] colors, Color[] accent, bool auto, System.Func<int> get, System.Action<int> set)
    {
        var row = new GameObject(title + "Row", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(panel.transform, false);
        row.GetComponent<LayoutElement>().preferredHeight = 44f;
        var h = row.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 7f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = h.childControlHeight = false;
        h.childForceExpandWidth = h.childForceExpandHeight = false;

        var label = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.transform.SetParent(row.transform, false);
        ((RectTransform)label.transform).sizeDelta = new Vector2(150f, 40f);
        if (menuFont != null) label.font = menuFont;
        label.text = title;
        label.fontSize = 22;
        label.color = new Color(0.9f, 0.88f, 0.84f);
        label.alignment = TextAlignmentOptions.MidlineLeft;
        label.raycastTarget = false;

        for (int i = auto ? -1 : 0; i < colors.Length; i++)
        {
            int idx = i;
            var go = new GameObject(i < 0 ? "Auto" : "Color" + i, typeof(RectTransform), typeof(Image), typeof(Button), typeof(UnityEngine.UI.Outline));
            go.transform.SetParent(row.transform, false);
            ((RectTransform)go.transform).sizeDelta = new Vector2(i < 0 ? 60f : 38f, 38f);
            var img = go.GetComponent<Image>();
            img.color = i < 0 ? new Color(0.2f, 0.2f, 0.22f) : colors[i];
            if (i < 0)
            {
                var t = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
                t.transform.SetParent(go.transform, false);
                ((RectTransform)t.transform).sizeDelta = new Vector2(60f, 38f);
                if (menuFont != null) t.font = menuFont;
                t.text = "AUTO";
                t.fontSize = 17;
                t.alignment = TextAlignmentOptions.Center;
                t.raycastTarget = false;
            }
            else if (accent != null)
            {
                // Ô lông ngựa: dải màu bờm ở nửa trên
                var mane = new GameObject("Mane", typeof(RectTransform), typeof(Image));
                mane.transform.SetParent(go.transform, false);
                var mr = (RectTransform)mane.transform;
                mr.anchorMin = new Vector2(0f, 0.62f);
                mr.anchorMax = Vector2.one;
                mr.offsetMin = mr.offsetMax = Vector2.zero;
                mane.GetComponent<Image>().color = accent[i];
                mane.GetComponent<Image>().raycastTarget = false;
            }
            var ring = go.GetComponent<UnityEngine.UI.Outline>();
            ring.effectColor = Color.white;
            ring.effectDistance = new Vector2(3f, -3f);
            go.GetComponent<Button>().onClick.AddListener(() => { set(idx); RefreshSwatches(); });
            rings.Add((ring, idx, get));
        }
    }

    private void RefreshSwatches()
    {
        foreach (var r in rings) r.ring.enabled = r.get() == r.index;
    }

    /// <summary>Ô nhập chữ dựng trên khung một nút mẫu (cùng nền), thay Button bằng TMP_InputField.</summary>
    private TMP_InputField TextField(Transform template, string hint, int limit, bool roomCode)
    {
        GameObject go = Instantiate(template.gameObject, panel.transform);
        go.name = hint + " Field";
        DestroyImmediate(go.GetComponent<MenuButton>());
        DestroyImmediate(go.GetComponent<Button>());
        Transform indicator = go.transform.Find("Content/Indicator");
        if (indicator != null) DestroyImmediate(indicator.gameObject);

        var content = (RectTransform)go.transform.Find("Content");
        var text = content.Find("Label").GetComponent<TextMeshProUGUI>();
        text.text = "";
        text.color = Color.white;
        text.richText = false;

        GameObject ph = Instantiate(text.gameObject, content);
        ph.name = "Placeholder";
        var placeholder = ph.GetComponent<TextMeshProUGUI>();
        placeholder.text = hint;
        placeholder.color = new Color(0.6f, 0.58f, 0.55f, 0.7f);

        // Nền tối mờ để nhìn ra đây là ô nhập (nút mẫu có nền trong suốt)
        var bg = go.GetComponent<Image>();
        bg.color = new Color(0f, 0f, 0f, 0.4f);
        var field = go.AddComponent<TMP_InputField>();
        field.targetGraphic = bg;
        field.textViewport = content;
        field.textComponent = text;
        field.placeholder = placeholder;
        field.characterLimit = limit;
        if (!roomCode) return field; // tên: chữ tự do (có dấu)
        field.contentType = TMP_InputField.ContentType.Alphanumeric;
        field.characterValidation = TMP_InputField.CharacterValidation.Alphanumeric;
        field.onValueChanged.AddListener(v =>
        {
            string up = v.ToUpperInvariant();
            if (up != v) field.SetTextWithoutNotify(up);
        });
        return field;
    }
}
