
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class TruckConsole : MonoBehaviour
{
    internal static readonly Color Accent = new Color32(242,181,69,255);
    internal static readonly Color Dim = new Color32(37,52,44,255);
    private static readonly Color TextCol = new Color32(245,232,198,255);
    private static readonly Color Muted = new Color32(212,207,177,255);
    private readonly List<Action> refreshers = new List<Action>();
    private readonly List<RebindRow> rebindRows = new List<RebindRow>();
    private readonly Dictionary<string,RectTransform> pages = new Dictionary<string,RectTransform>();
    private PlayerInputs menuInputs;
    private Canvas canvas;
    private bool refreshing;
    private string page;
    private Action onClose, onQuit;
    private GameObject previousSelection;
    public bool Visible => canvas != null && canvas.gameObject.activeSelf;

    internal static Image Art(Transform parent,string name,string resource,Vector2 pos,Vector2 size)
    {
        return UIFactory.Image(parent,name,Resources.Load<Sprite>("TruckUI/"+resource),Color.white,Vector2.one*0.5f,pos,size);
    }

    private void OnDestroy()
    {
        menuInputs?.Dispose();
        if(canvas != null) Destroy(canvas.gameObject);
    }

    public void OpenSettings(Action close) => Open("Settings",close,null);
    public void ConfirmQuit(Action close,Action quit) => Open("Quit",close,quit);

    private void Open(string first,Action close,Action quit)
    {
        previousSelection=EventSystem.current?.currentSelectedGameObject;
        if(canvas == null) Build();
        onClose=close; onQuit=quit;
        canvas.gameObject.SetActive(true);
        Show(first);
    }

    public void Back()
    {
        if(page=="Settings" || page=="Quit") { Close(); return; }
        Show(page=="Players" ? "Audio" : "Settings");
    }

    private void Close()
    {
        canvas.gameObject.SetActive(false);
        GameSettings.Save();
        onClose?.Invoke();
        if(previousSelection != null && previousSelection.activeInHierarchy) EventSystem.current?.SetSelectedGameObject(previousSelection);
    }

    private void Show(string name)
    {
        page=name;
        foreach(var kv in pages) kv.Value.gameObject.SetActive(kv.Key==name);
        if(name=="Players") BuildPlayerVolumes();
        if(name=="Devices") PrepareDevices();
        refreshing=true;
        foreach(var update in refreshers) update();
        refreshing=false;
        foreach(var binding in rebindRows) binding.Refresh();
        MenuNavigationFocus.Enter(pages[name].gameObject);
    }

    /// <summary>Trang DEVICES: bật Vivox để có danh sách micro / loa thật, xong thì làm mới trang (nếu vẫn đang mở).</summary>
    private async void PrepareDevices()
    {
        await NetSession.PrepareVoiceDevicesAsync();
        if(this==null||page!="Devices") return;
        refreshing=true;
        foreach(var update in refreshers) update();
        refreshing=false;
    }

    private RectTransform Page(string name,string skin)
    {
        var panel=UIFactory.Rect(canvas.transform,name,Vector2.one*0.5f,Vector2.zero,new Vector2(1200,900));
        Art(panel,"Enclosure",skin,Vector2.zero,panel.sizeDelta);
        pages[name]=panel;
        if(skin=="Steel"||skin=="AudioSteel"){
            Art(panel,"Enamel plate","Badge",new Vector2(0,347),new Vector2(580,88));
            UIFactory.Text(panel,"Title",name.ToUpperInvariant(),46,Dim,Vector2.one*0.5f,new Vector2(0,347),new Vector2(540,80));
            Key(panel,"BACK",-415,-352,155,Back);
        }
        return panel;
    }

    internal static Button Key(Transform parent,string name,float x,float y,float width,Action click)
    {
        return UIFactory.Button(parent,name,name,Vector2.one*0.5f,new Vector2(x,y),new Vector2(width,58),new Color32(224,206,159,255),Dim,click);
    }

    private void Hotspot(Transform root,string label,float x,float y,float width,float height,Action action)
    {
        var image=UIFactory.Image(root,label,null,Color.white,Vector2.one*0.5f,new Vector2((x-362)*1200/724,(271.5f-y)*900/543),new Vector2(width*1200/724,height*900/543));
        image.raycastTarget=true;
        var b=image.gameObject.AddComponent<Button>();
        var colors=b.colors;
        colors.normalColor=Color.clear;colors.highlightedColor=new Color(1,0.85f,0.4f,0.15f);colors.selectedColor=colors.highlightedColor;colors.pressedColor=new Color(0,0,0,0.22f);b.colors=colors;
        b.onClick.AddListener(()=>action());
    }

    private void Build()
    {
        UIFactory.EnsureEventSystem();
        canvas=UIFactory.Canvas("Truck console",380,false);
        var shade=UIFactory.Image(canvas.transform,"Backdrop",null,new Color(0.015f,0.025f,0.02f,0.94f),Vector2.zero,Vector2.zero,Vector2.zero);
        UIFactory.Stretch(shade.rectTransform);shade.raycastTarget=true;
        var hub=Page("Settings","Hub");
        string[] sections={"Gameplay","Audio","Graphics","Controls"};
        for(int i=0;i<sections.Length;i++){
            string section=sections[i];Hotspot(hub,section,124+161*i,258,150,160,()=>Show(section));
        }
        Hotspot(hub,"Back",135,481,160,42,Back);
        Hotspot(hub,"Reset defaults",587,481,160,42,()=>Show("Reset defaults?"));
        var reset=Page("Reset defaults?","Steel");
        UIFactory.Text(reset,"Question","Restore gameplay, display, audio and key bindings?",34,TextCol,Vector2.one*0.5f,Vector2.zero,new Vector2(1050,110));
        Key(reset,"RESTORE",340,-352,235,()=>{foreach(SettingId id in Enum.GetValues(typeof(SettingId))) GameSettings.Set(id,GameSettings.GetDefault(id));menuInputs.asset.RemoveAllBindingOverrides();GameSettings.SaveBindingOverrides(menuInputs.asset);GameSettings.Save();Show("Settings");});
        var quit=Page("Quit","Quit");
        Hotspot(quit,"Stay",140,421,160,42,Close);
        Hotspot(quit,"Quit game",578,421,160,42,()=>onQuit?.Invoke());
        var gameplay=Content(Page("Gameplay","Steel"));
        Row(gameplay,0,"MOUSE SENSITIVITY",SettingId.MouseSensitivity);Row(gameplay,1,"FIELD OF VIEW",SettingId.FieldOfView);
        Row(gameplay,2,"INVERT Y",SettingId.InvertY);Row(gameplay,3,"HEAD BOB",SettingId.HeadBob);
        var graphics=Content(Page("Graphics","Steel"));
        Row(graphics,0,"QUALITY",SettingId.Quality);Row(graphics,1,"RESOLUTION",SettingId.Resolution);
        Row(graphics,2,"FULLSCREEN",SettingId.Fullscreen);Row(graphics,3,"V-SYNC",SettingId.VSync);
        var audio=Page("Audio","AudioSteel");var mixer=Content(audio);
        Row(mixer,0,"MASTER VOLUME",SettingId.MasterVolume);Row(mixer,1,"VOICE VOLUME",SettingId.VoiceVolume);Row(mixer,2,"MIC VOLUME",SettingId.MicVolume);
        UIFactory.Text(audio,"Effect label","VOICE EFFECT",28,TextCol,Vector2.one*0.5f,new Vector2(0,-148),new Vector2(400,45)); // dưới khung mixer (khung art hết ở y ~ -115)
        var modes=GameSettings.GetOptions(SettingId.VoiceEffect);
        for(int i=0;i<modes.Length;i++){
            int index=i;float x=(i-1)*215;
            Key(audio,modes[i],x,-244,180,()=>{GameSettings.Set(SettingId.VoiceEffect,index);foreach(var refresh in refreshers)refresh();});
            var lamp=UIFactory.Image(audio,"Lamp "+modes[i],ProceduralSprites.Circle,Dim,Vector2.one*0.5f,new Vector2(x,-188),new Vector2(24,24));
            refreshers.Add(()=>lamp.color=GameSettings.VoiceEffect==index?new Color32(255,192,55,255):new Color32(36,39,30,255));
        }
        Key(audio,"PLAYER MIX",385,-352,236,()=>Show("Players"));
        Key(audio,"DEVICES",125,-352,236,()=>Show("Devices")); // chọn micro / loa cho voice chat
        var devices=Content(Page("Devices","Steel"));
        Row(devices,0,"MICROPHONE",SettingId.InputDevice);Row(devices,1,"SPEAKERS / HEADSET",SettingId.OutputDevice);
        UIFactory.Text(devices,"Note","Voice chat uses these devices. Game sounds play on the Windows default output.\nPlug a device in or out and it shows up here.",24,Muted,new Vector2(0.5f,1f),new Vector2(0,-250),new Vector2(1000,90));
        playersRoot=Content(Page("Players","Steel"));
        BuildControls(Content(Page("Controls","Steel")));
    }

    private static RectTransform Content(Transform page)
    {
        var content=UIFactory.Rect(page,"Controls",new Vector2(0.5f,1),new Vector2(0,-190),new Vector2(1100,505));
        content.pivot=new Vector2(0.5f,1);
        return content;
    }
    private RectTransform playersRoot;

    /// <summary>Thanh âm lượng riêng cho từng người chơi khác trong phòng (dựng lại mỗi lần mở tab - người vào / ra liên tục).</summary>
    private void BuildPlayerVolumes()
    {
        if (playersRoot == null) return;
        for (int i = playersRoot.childCount - 1; i >= 0; i--) Destroy(playersRoot.GetChild(i).gameObject);

        var others = new List<NetPlayerAvatar>();
        foreach (NetPlayerAvatar a in NetPlayerAvatar.AllAvatars)
            if (a != null && a.IsSpawned && !a.IsOwner) others.Add(a);
        others.Sort((x, y) => x.OwnerClientId.CompareTo(y.OwnerClientId));

        string head = others.Count > 0 ? "PLAYERS" : (NetSession.InSession ? "PLAYERS  -  nobody else here yet" : "PLAYERS  -  only in online co-op");
        UIFactory.Text(playersRoot, "Header", head, 26f, Muted, new Vector2(0f, 1f), new Vector2(250f, -18f), new Vector2(500f, 36f), TextAlignmentOptions.Left);
        for (int i = 0; i < others.Count && i < 5; i++)
        {
            NetPlayerAvatar a = others[i];
            string id = a.AuthId;
            float y = -56f - i * 46f;
            RectTransform row = UIFactory.Rect(playersRoot, "P_" + a.PlayerName, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(1000f, 44f));
            Image dot = UIFactory.Image(row, "Color", ProceduralSprites.Circle, a.BodyColor, new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(26f, 26f));
            dot.raycastTarget = false;
            UIFactory.Text(row, "Name", a.PlayerName, 28f, TextCol, new Vector2(0f, 0.5f), new Vector2(250f, 0f), new Vector2(380f, 48f), TextAlignmentOptions.Left);
            TextMeshProUGUI value = UIFactory.Text(row, "Value", "", 28f, Accent, new Vector2(1f, 0.5f), new Vector2(-90f, 0f), new Vector2(160f, 48f));
            Slider s = MakeSlider(row, new Vector2(620f, 0f));
            s.minValue = 0f;
            s.maxValue = 2f;
            float cur = ProximityVoice.GetPlayerVolume(id);
            s.SetValueWithoutNotify(cur);
            value.text = GameSettings.Format(SettingId.VoiceVolume, cur);
            bool inVoice = ProximityVoice.HasParticipant(id);
            if (!inVoice) value.text += "<size=60%> (no mic)</size>";
            s.onValueChanged.AddListener(v =>
            {
                ProximityVoice.SetPlayerVolume(id, v);
                value.text = GameSettings.Format(SettingId.VoiceVolume, v);
            });
        }
    }

    private void Row(RectTransform parent, int index, string label, SettingId id)
    {
        RectTransform row = UIFactory.Rect(parent, "Row_" + label, new Vector2(0.5f, 1f), new Vector2(0f, -40f - index * 92f), new Vector2(1000f, 76f));
        UIFactory.Image(row, "Line", null, new Color(1f, 1f, 1f, 0.06f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1000f, 2f));
        UIFactory.Text(row, "Label", label, 32f, TextCol, new Vector2(0f, 0.5f), new Vector2(230f, 0f), new Vector2(440f, 60f), TextAlignmentOptions.Left);
        TextMeshProUGUI value = UIFactory.Text(row, "Value", "", 32f, Accent, new Vector2(1f, 0.5f), new Vector2(-90f, 0f), new Vector2(160f, 60f));
        value.fontStyle = FontStyles.Bold;

        string[] options = GameSettings.GetOptions(id);
        if (options == null)
        {
            Slider slider = MakeSlider(row, new Vector2(620f, 0f));
            Vector2 range = GameSettings.GetRange(id);
            slider.minValue = range.x;
            slider.maxValue = range.y;
            slider.onValueChanged.AddListener(v =>
            {
                if (refreshing) return; // chỉ nhận thay đổi do người chơi kéo
                GameSettings.Set(id, v);
                value.text = GameSettings.Format(id, GameSettings.Get(id));
            });
            refreshers.Add(() =>
            {
                slider.SetValueWithoutNotify(GameSettings.Get(id));
                value.text = GameSettings.Format(id, GameSettings.Get(id));
            });
        }
        else
        {
            TextMeshProUGUI choice = UIFactory.Text(row, "Choice", "", 30f, TextCol, new Vector2(0.5f, 0.5f), new Vector2(120f, 0f), new Vector2(380f, 60f));
            choice.enableAutoSizing = true; // tên thiết bị âm thanh có thể rất dài
            choice.fontSizeMin = 14f;
            choice.fontSizeMax = 30f;
            void Show()
            {
                string[] opts = GameSettings.GetOptions(id);
                int i = Mathf.Clamp(Mathf.RoundToInt(GameSettings.Get(id)), 0, Mathf.Max(0, opts.Length - 1));
                choice.text = opts.Length > 0 ? opts[i] : "-";
                value.text = "";
            }
            void Step(int dir)
            {
                string[] opts = GameSettings.GetOptions(id);
                if (opts.Length == 0) return;
                int i = (Mathf.RoundToInt(GameSettings.Get(id)) + dir + opts.Length) % opts.Length;
                GameSettings.Set(id, i);
                Show();
            }
            UIFactory.Button(row, "Prev", "<", new Vector2(0.5f, 0.5f), new Vector2(-110f, 0f), new Vector2(64f, 56f), Dim, Color.white, () => Step(-1));
            UIFactory.Button(row, "Next", ">", new Vector2(0.5f, 0.5f), new Vector2(350f, 0f), new Vector2(64f, 56f), Dim, Color.white, () => Step(1));
            refreshers.Add(Show);
        }
    }

    private static Slider MakeSlider(Transform parent, Vector2 pos)
    {
        RectTransform rt = UIFactory.Rect(parent, "Slider", new Vector2(0.5f, 0.5f), pos - new Vector2(500f, 0f), new Vector2(420f, 24f));
        rt.anchoredPosition = new Vector2(120f, 0f);
        Image track = UIFactory.Image(rt, "Track", ProceduralSprites.RoundRect, new Color(0.2f, 0.17f, 0.14f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(track.rectTransform);
        track.type = Image.Type.Sliced;

        RectTransform fillArea = UIFactory.Rect(rt, "FillArea", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(fillArea);
        Image fill = UIFactory.Image(fillArea, "Fill", ProceduralSprites.RoundRect, Accent, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        fill.type = Image.Type.Sliced;
        fill.rectTransform.anchorMin = new Vector2(0f, 0f);
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.sizeDelta = Vector2.zero;

        RectTransform handleArea = UIFactory.Rect(rt, "HandleArea", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(handleArea);
        Image handle = UIFactory.Image(handleArea, "Handle", null, Accent, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(24f, 46f));
        handle.raycastTarget = true;

        Slider s = rt.gameObject.AddComponent<Slider>();
        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.direction = Slider.Direction.LeftToRight;
        track.raycastTarget = true;
        return s;
    }

    private void BuildControls(RectTransform parent)
    {
        menuInputs = new PlayerInputs(); // bản riêng, không bật (đổi phím yêu cầu action đang tắt)
        GameSettings.ApplyBindingOverrides(menuInputs.asset);

        int i = 0;
        foreach (InputAction action in menuInputs.OnFoot.Get().actions)
        {
            if (action.name == "Look") continue;
            for (int b = 0; b < action.bindings.Count; b++)
            {
                InputBinding binding = action.bindings[b];
                if (binding.isComposite || string.IsNullOrEmpty(binding.effectivePath)) continue;
                if (!binding.effectivePath.StartsWith("<Keyboard>") && !binding.effectivePath.StartsWith("<Mouse>")) continue;

                string label = action.name.ToUpperInvariant();
                if (binding.isPartOfComposite) label += " " + binding.name.ToUpperInvariant();

                // 2 cột để vừa khung
                int col = i % 2, line = i / 2;
                RectTransform row = UIFactory.Rect(parent, "Bind_" + label, new Vector2(0.5f, 1f),
                    new Vector2(col == 0 ? -270f : 270f, -30f - line * 52f), new Vector2(520f, 54f));
                TextMeshProUGUI a = UIFactory.Text(row, "Action", label, 24f, TextCol, new Vector2(0f, 0.5f), new Vector2(150f, 0f), new Vector2(290f, 50f), TextAlignmentOptions.Left);
                Button btn = UIFactory.Button(row, "Key", "", new Vector2(1f, 0.5f), new Vector2(-110f, 0f), new Vector2(210f, 48f), Dim, Accent, null);
                TextMeshProUGUI keyText = btn.GetComponentInChildren<TextMeshProUGUI>();
                keyText.fontSize = 22f;

                RebindRow rr = row.gameObject.AddComponent<RebindRow>();
                rr.Init(a, keyText, btn);
                rr.Setup(action, b, label, () => GameSettings.SaveBindingOverrides(menuInputs.asset));
                rebindRows.Add(rr);
                i++;
            }
        }

        UIFactory.Button(parent, "ResetKeys", "RESET DEFAULTS", new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(320f, 56f), Dim, Color.white, () =>
        {
            menuInputs.asset.RemoveAllBindingOverrides();
            GameSettings.SaveBindingOverrides(menuInputs.asset);
            foreach (RebindRow r in rebindRows) r.Refresh();
        });
        UIFactory.Text(parent, "KeyHint", "Click a key, then press the new key (ESC cancels)", 22f, Muted,
            new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(900f, 30f));
    }

}
