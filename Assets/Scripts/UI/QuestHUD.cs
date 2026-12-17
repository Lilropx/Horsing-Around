using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Panel nhiệm vụ / tiến trình (góc trái trên, dưới chỉ số):
///   TASKS                 $120 / $500
///   [=========-------]  (tiến độ cải tạo từ RenovationManager, ẩn nếu không có)
///   [ ] Lau sàn           0/3
///   [x] Sửa cửa sổ        1/1
/// Các dòng nhiệm vụ lấy từ QuestLog, tự tạo từ rowTemplate.
/// </summary>
public class QuestHUD : MonoBehaviour
{
    [Header("Tiến trình chung")]
    [SerializeField] private TMP_Text moneyText;
    [SerializeField] private Image progressFill;      // Image Type = Filled, Horizontal
    [SerializeField] private GameObject progressRoot; // ẩn khi không có RenovationManager
    [SerializeField] private float fillSpeed = 6f;

    [Header("Danh sách nhiệm vụ")]
    [SerializeField] private QuestRowUI rowTemplate;
    [SerializeField] private Transform rowContainer;
    [Tooltip("Hiện khi chưa có nhiệm vụ nào")]
    [SerializeField] private GameObject emptyLabel;

    private readonly Dictionary<Quest, QuestRowUI> rows = new Dictionary<Quest, QuestRowUI>();
    private QuestLog log;
    private RenovationManager renovation;
    private float progressTarget, progressShown;

    private bool expanded;
    private const int PageSize = 4;
    private int page;
    private TMP_Text footer;
    private readonly List<QuestRowUI> orderedRows = new List<QuestRowUI>();

    private void SetExpanded(bool value)
    {
        expanded = value;
        rowContainer.gameObject.SetActive(value);
        ShowPage(page);
        RefreshEmpty();
    }

    private void ShowPage(int requested)
    {
        int pages = Mathf.Max(1, (orderedRows.Count + PageSize - 1) / PageSize);
        page = Mathf.Clamp(requested, 0, pages - 1);
        for (int i = 0; i < orderedRows.Count; i++)
            orderedRows[i].gameObject.SetActive(i / PageSize == page);
        footer.gameObject.SetActive(expanded && pages > 1);
        int visible = Mathf.Clamp(orderedRows.Count - page * PageSize, 0, PageSize);
        GetComponent<LayoutElement>().preferredHeight = 76 + (expanded ? Mathf.Max(1,visible)*56 + (pages > 1 ? 31 : 0) : 0);
        footer.text = $"PgUp    {page + 1} / {pages}    PgDn";
    }

    private void BuildOrder()
    {
        var ink = new Color32(47,42,26,255);
        var paper = GetComponent<Image>();
        paper.sprite = Resources.Load<Sprite>("CrewGear/Slip");
        paper.type = Image.Type.Simple;
        paper.color = Color.white;
        var sizing = GetComponent<LayoutElement>();
        sizing.layoutPriority = 5;
        sizing.minWidth = sizing.preferredWidth = 360;
        sizing.flexibleWidth = 0;
        sizing.minHeight = 0;
        sizing.flexibleHeight = 0;
        var layout = GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(20,18,12,16);
        layout.spacing = 4;
        var title = transform.Find("Header/Title").GetComponent<TMP_Text>();
        title.font = TMP_Settings.defaultFontAsset;
        title.fontSize = 19;
        title.fontStyle = FontStyles.Bold;
        title.color = ink;
        title.text = "WORK ORDER";
        title.textWrappingMode = TextWrappingModes.NoWrap;
        moneyText.color = ink;
        moneyText.fontSize = 20;
        progressRoot.GetComponent<Image>().color = new Color32(96,80,43,255);
        progressFill.color = new Color32(238,148,24,255);
        emptyLabel.GetComponent<TMP_Text>().color = ink;
        var tab = UIFactory.Image(title.transform,"Key",ProceduralSprites.RoundRect,new Color32(47,64,45,255),
            new Vector2(0,.5f),new Vector2(184,0),new Vector2(49,26));
        UIFactory.Text(tab.transform,"Tab","TAB",17,Color.white,Vector2.one*.5f,Vector2.zero,new Vector2(49,26)).font = TMP_Settings.defaultFontAsset;
        UIFactory.Image(transform,"Clip",Resources.Load<Sprite>("CrewGear/Clip"),Color.white,
            Vector2.up,new Vector2(10,-9),new Vector2(13,38)).gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        footer = UIFactory.Text(transform,"Page","",18,ink,Vector2.zero,Vector2.zero,new Vector2(300,26));
        footer.font = TMP_Settings.defaultFontAsset;
        footer.gameObject.AddComponent<LayoutElement>().preferredHeight = 27;
    }

    private void Start()
    {
        if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);

        BuildOrder();
        SetExpanded(false);
        log = QuestLog.Instance;
        if (log != null)
        {
            log.Changed += OnQuestChanged;
            foreach (Quest q in log.Quests) OnQuestChanged(q);
        }

        renovation = RenovationManager.Instance;
        if (renovation != null)
        {
            renovation.OnMoneyChanged += OnMoneyChanged;
            renovation.OnProgressChanged += OnProgressChanged;
            OnMoneyChanged(renovation.Money);
            progressShown = progressTarget = renovation.Progress;
        }

        if (progressRoot != null) progressRoot.SetActive(renovation != null);
        if (moneyText != null) moneyText.gameObject.SetActive(renovation != null);
        if (progressFill != null) progressFill.fillAmount = progressShown;
        RefreshEmpty();
        MakeClock();
    }

    // ================================================================ Đồng hồ ca làm (HouseClock)

    private RectTransform watch, needle;
    private TMP_Text digits, warning;
    private int lastSeconds = -1;
    private int lastDimmed = -1;
    private HouseClock.Phase lastPhase;
    private float dialLimit;
    private RawImage face;

    private void MakeClock()
    {
        var canvas = GetComponentInParent<Canvas>().rootCanvas;
        watch = UIFactory.Rect(canvas.transform, "Shift watch", new Vector2(.5f,1), new Vector2(0,-105), new Vector2(166,166));
        watch.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        face = watch.gameObject.AddComponent<RawImage>();
        face.raycastTarget = false;
        var center = Vector2.one * .5f;
        needle = UIFactory.Rect(watch,"Needle",center,Vector2.zero,Vector2.zero);
        var red = new Color32(190,32,22,255);
        UIFactory.Image(needle,"Hand",null,red,center,new Vector2(0,29),new Vector2(5,65));
        UIFactory.Image(needle,"Point",null,red,center,new Vector2(0,60),new Vector2(6,6)).transform.localRotation = Quaternion.Euler(0,0,45);
        UIFactory.Image(watch,"Pivot",ProceduralSprites.Circle,new Color32(56,39,23,255),center,Vector2.zero,new Vector2(19,19));
        UIFactory.Image(watch,"Brass",ProceduralSprites.Circle,new Color32(210,151,57,255),center,Vector2.zero,new Vector2(11,11));
        var slot = UIFactory.Image(watch,"Counter",ProceduralSprites.RoundRect,new Color32(41,37,26,255),center,new Vector2(0,-30),new Vector2(93,34));
        digits = UIFactory.Text(slot.transform,"Time","00:00",26,Color.white,center,Vector2.zero,new Vector2(92,34));
        digits.font = TMP_Settings.defaultFontAsset;
        digits.fontStyle = FontStyles.Bold;
        warning = UIFactory.Text(watch,"Power status","",23,Color.red,center,new Vector2(0,-98),new Vector2(320,32));
        warning.outlineWidth = .25f;
        warning.outlineColor = Color.black;
        watch.gameObject.SetActive(false);
    }

    private void OnDisable() { if (watch != null) watch.gameObject.SetActive(false); }

    private void UpdateClock()
    {
        var c = HouseClock.Instance;
        bool show = c != null && c.Ticking && c.Limit > 0;
        if (watch.gameObject.activeSelf != show) watch.gameObject.SetActive(show);
        if (!show) return;
        if (dialLimit != c.Limit)
        {
            if (face.texture != null) Destroy(face.texture);
            dialLimit = c.Limit;
            face.texture = ShiftDial.Draw(dialLimit);
        }
        int seconds = Mathf.Max(0, Mathf.CeilToInt(c.Remaining));
        if (seconds != lastSeconds)
        {
            digits.text = $"{seconds / 60:00}:{seconds % 60:00}";
            lastSeconds = seconds;
        }
        needle.localRotation = Quaternion.Euler(0,0,-360f*Mathf.Clamp01(c.Remaining / dialLimit));
        var alert = Color.Lerp(new Color32(255,92,64,255),new Color32(255,182,126,255),.5f+.5f*Mathf.Sin(Time.time*5));
        digits.color = seconds <= 60 ? alert : new Color32(255,234,186,255);
        warning.color = alert;
        if (lastPhase != c.Current || lastDimmed != c.DimmedCount)
        {
            warning.text = c.Current == HouseClock.Phase.Dark ? "LIGHTS OUT" :
                c.Current == HouseClock.Phase.Dimming ? $"LIGHTS DYING {c.DimmedCount}/{c.RoomCount}" : "";
            lastPhase = c.Current;
            lastDimmed = c.DimmedCount;
        }
    }
    private void OnDestroy()
    {
        if (face != null && face.texture != null) Destroy(face.texture);
        if (watch != null) Destroy(watch.gameObject);
        if (log != null) log.Changed -= OnQuestChanged;
        if (renovation != null)
        {
            renovation.OnMoneyChanged -= OnMoneyChanged;
            renovation.OnProgressChanged -= OnProgressChanged;
        }
    }

    private void Update()
    {
        if (!ChatSystem.Typing && UnityEngine.InputSystem.Keyboard.current?.tabKey.wasPressedThisFrame == true
            && CursorLockManager.IsLocked && !PauseMenu.IsOpen && !ShopUI.IsOpen && !TutorialFieldManual.IsOpen)
            SetExpanded(!expanded);
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (expanded && kb != null && CursorLockManager.IsLocked && !ChatSystem.Typing &&
            !PauseMenu.IsOpen && !ShopUI.IsOpen && !TutorialFieldManual.IsOpen)
        {
            if (kb.pageDownKey.wasPressedThisFrame) ShowPage(page + 1);
            if (kb.pageUpKey.wasPressedThisFrame) ShowPage(page - 1);
        }
        UpdateClock();
        if (progressFill == null || Mathf.Approximately(progressShown, progressTarget)) return;

        progressShown = Mathf.Lerp(progressShown, progressTarget, 1f - Mathf.Exp(-fillSpeed * Time.unscaledDeltaTime));
        if (Mathf.Abs(progressShown - progressTarget) < 0.001f) progressShown = progressTarget;
        progressFill.fillAmount = progressShown;
    }

    private void OnQuestChanged(Quest q)
    {
        if (!q.active) return;

        if (!rows.TryGetValue(q, out QuestRowUI row))
        {
            if (rowTemplate == null || rowContainer == null) return;

            row = Instantiate(rowTemplate, rowContainer);
            row.name = "Quest_" + q.id;
            row.gameObject.SetActive(true);
            rows.Add(q, row);
            orderedRows.Add(row);
            ShowPage(page);
            RefreshEmpty();
        }

        row.Bind(q);
    }

    private void OnMoneyChanged(int money)
    {
        if (moneyText != null) moneyText.SetText("${0} / ${1}", money, renovation.MoneyGoal);
    }

    private void OnProgressChanged(float p) => progressTarget = p;

    private void RefreshEmpty()
    {
        if (emptyLabel != null) emptyLabel.SetActive(expanded && rows.Count == 0);
    }
}
