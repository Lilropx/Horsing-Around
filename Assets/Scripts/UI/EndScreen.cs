using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Một dòng nhiệm vụ trong bản tổng hợp.</summary>
public struct TaskLine
{
    public string title;
    public int done, total;
}

/// <summary>Một người trong đội đã chết (biên bản tai nạn khi chơi online).</summary>
public struct Casualty
{
    public string name, cause, location;
    public bool isLocal;
}

/// <summary>Số liệu tổng hợp của một căn nhà (màn hình thắng + biên bản tai nạn).</summary>
public struct WinStats
{
    public int money, goal, totalValue;
    public int tasksDone, tasksTotal;
    public float seconds;
    public int deaths;
    public int level;
    public string house;
    public List<TaskLine> tasks;
    // Chỉ dùng khi thua
    public string location, cause, hint;
    /// <summary>Online: từng người trong đội chết vì gì, ở đâu (null / 1 người = biên bản 1 người như cũ).</summary>
    public List<Casualty> casualties;
}

/// <summary>Âm thanh cho màn hình kết thúc (ô nào trống thì bỏ qua).</summary>
[Serializable]
public class EndScreenAudio
{
    public AudioClip winSting;
    public AudioClip stamp;
    public AudioClip tick;
    public AudioClip loseSting;
    public AudioClip letterHit;
}

/// <summary>
/// Màn hình THẮNG và THUA, tự dựng UI lúc chạy, animation theo thời gian thật.
///
/// Thắng: nền mờ vào, bụi bay lơ lửng, tiêu đề trượt xuống, ngôi nhà bật ra, con dấu "SOLD" nện xuống
///        (màn hình rung), từng dòng số liệu trượt vào và đếm số, rồi bảng tổng hợp từng việc, rồi hiện nút.
///        (Không xếp hạng - chỉ tổng hợp kết quả.)
/// Thua:  "BIÊN BẢN TAI NẠN LAO ĐỘNG" - tờ giấy trượt lên, các mục được gõ dần (công trình, vị trí, thời gian,
///        nguyên nhân tử vong), danh sách việc đã làm trước khi chết, ghi chú của quản đốc, rồi con dấu "DECEASED" nện xuống.
/// </summary>
public class EndScreen : MonoBehaviour
{
    private enum Mode { Win, Lose }

    private Mode mode;
    private CanvasGroup group;
    private RectTransform shakeRoot;
    private AudioSource audioSource;
    private EndScreenAudio sfx;

    // Hạt bụi / tro bay
    private readonly List<RectTransform> particles = new List<RectTransform>();
    private readonly List<Vector2> particleVel = new List<Vector2>();

    private float lastTick;

    private static readonly Color Ink = new Color(0.16f, 0.13f, 0.11f);
    private static readonly Color InkSoft = new Color(0.35f, 0.3f, 0.26f);
    private static readonly Color StampRed = new Color(0.78f, 0.1f, 0.07f);

    // ================================================================ API

    public static EndScreen ShowWin(WinStats stats, EndScreenAudio audio, Action nextHouse, Action mainMenu)
    {
        EndScreen s = Create(Mode.Win, audio);
        s.StartCoroutine(s.WinRoutine(stats, nextHouse, mainMenu));
        return s;
    }

    public static EndScreen ShowLose(WinStats report, EndScreenAudio audio, Action restart, Action mainMenu)
    {
        EndScreen s = Create(Mode.Lose, audio);
        s.StartCoroutine(s.LoseRoutine(report, restart, mainMenu));
        return s;
    }

    private static EndScreen Create(Mode mode, EndScreenAudio audio)
    {
        UIFactory.EnsureEventSystem();
        Canvas canvas = UIFactory.Canvas(mode == Mode.Win ? "WinScreen" : "LoseScreen", 200, false);
        var s = canvas.gameObject.AddComponent<EndScreen>();
        s.mode = mode;
        s.sfx = audio ?? new EndScreenAudio();
        s.group = canvas.GetComponent<CanvasGroup>();
        s.group.alpha = 0f;
        s.audioSource = canvas.gameObject.AddComponent<AudioSource>();
        s.audioSource.playOnAwake = false;
        s.audioSource.spatialBlend = 0f;
        s.audioSource.ignoreListenerPause = true;
        s.shakeRoot = UIFactory.Stretch(UIFactory.Rect(canvas.transform, "Root", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero));
        return s;
    }

    // ================================================================ THẮNG

    private IEnumerator WinRoutine(WinStats st, Action next, Action menu)
    {
        Transform root = shakeRoot;

        var bg = UIFactory.Image(transform, "Background", null, new Color(0.06f, 0.045f, 0.03f, 0.9f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(bg.rectTransform).SetAsFirstSibling();
        var vig = UIFactory.Image(transform, "Vignette", ProceduralSprites.Vignette, new Color(0f, 0f, 0f, 0.8f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(vig.rectTransform).SetSiblingIndex(1);
        SpawnParticles(36, new Color(1f, 0.85f, 0.55f, 0.25f), up: true);

        TextMeshProUGUI title = UIFactory.Text(root, "Title", "RENOVATION COMPLETE", 76f, new Color(1f, 0.88f, 0.6f), new Vector2(0.5f, 0.5f), new Vector2(0f, 460f), new Vector2(1600f, 110f));
        TextMeshProUGUI sub = UIFactory.Text(root, "Sub", "The house is ready for its next owners... if they dare.", 30f, new Color(0.85f, 0.78f, 0.68f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, 255f), new Vector2(1400f, 50f));
        sub.fontStyle = FontStyles.Italic;

        // Ngôi nhà + con dấu SOLD bên trái
        Image house = UIFactory.Image(root, "House", ProceduralSprites.House, new Color(0.82f, 0.74f, 0.62f), new Vector2(0.5f, 0.5f), new Vector2(-420f, 10f), new Vector2(360f, 360f));
        house.transform.localScale = Vector3.zero;
        RectTransform stamp = UIFactory.Rect(root, "Stamp", new Vector2(0.5f, 0.5f), new Vector2(-420f, -10f), new Vector2(380f, 150f));
        Image frame = UIFactory.Image(stamp, "Frame", ProceduralSprites.StampFrame, new Color(0.85f, 0.12f, 0.08f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(frame.rectTransform);
        TextMeshProUGUI sold = UIFactory.Text(stamp, "Text", "SOLD", 96f, new Color(0.85f, 0.12f, 0.08f), new Vector2(0.5f, 0.5f), new Vector2(0f, -4f), new Vector2(320f, 120f));
        sold.fontStyle = FontStyles.Bold;
        sold.alignment = TextAlignmentOptions.Center;
        sold.textWrappingMode = TextWrappingModes.NoWrap;
        sold.enableAutoSizing = true;
        sold.fontSizeMin = 40f;
        sold.fontSizeMax = 96f;
        var stampGroup = stamp.gameObject.AddComponent<CanvasGroup>();
        stampGroup.alpha = 0f;
        stamp.localRotation = Quaternion.Euler(0f, 0f, 14f);

        // Số liệu bên phải
        var rows = new List<(CanvasGroup g, RectTransform rt, TextMeshProUGUI value, Func<IEnumerator> count)>();
        void Row(string label, int index, Func<TextMeshProUGUI, IEnumerator> counter)
        {
            RectTransform rt = UIFactory.Rect(root, "Row_" + label, new Vector2(0.5f, 0.5f), new Vector2(330f, 140f - index * 78f), new Vector2(720f, 64f));
            var g = rt.gameObject.AddComponent<CanvasGroup>();
            g.alpha = 0f;
            UIFactory.Image(rt, "Line", null, new Color(1f, 1f, 1f, 0.08f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(720f, 2f));
            UIFactory.Text(rt, "Label", label, 34f, new Color(0.8f, 0.74f, 0.66f), new Vector2(0f, 0.5f), new Vector2(200f, 0f), new Vector2(400f, 60f), TextAlignmentOptions.Left);
            TextMeshProUGUI v = UIFactory.Text(rt, "Value", "", 40f, new Color(1f, 0.92f, 0.75f), new Vector2(1f, 0.5f), new Vector2(-180f, 0f), new Vector2(360f, 60f), TextAlignmentOptions.Right);
            v.fontStyle = FontStyles.Bold;
            rows.Add((g, rt, v, () => counter(v)));
        }
        Row("Money earned", 0, v => UIAnim.CountUp(v, 0, st.money, 0.8f, x => $"${x} / ${st.goal}", Tick));
        Row("Tasks done", 1, v => UIAnim.CountUp(v, 0, st.tasksDone, 0.6f, x => $"{x} / {st.tasksTotal}", Tick));
        Row("Time", 2, v => UIAnim.CountUp(v, 0, Mathf.RoundToInt(st.seconds), 0.6f, x => $"{x / 60:00}:{x % 60:00}", Tick));
        Row("Deaths", 3, v => UIAnim.CountUp(v, 0, st.deaths, 0.3f, x => x.ToString(), Tick));

        // Bảng tổng hợp từng việc (không xếp hạng)
        TextMeshProUGUI breakdownTitle = UIFactory.Text(root, "BreakdownTitle", "WORK SUMMARY", 28f, new Color(0.8f, 0.74f, 0.66f, 0f),
            new Vector2(0.5f, 0.5f), new Vector2(330f, -170f), new Vector2(720f, 40f), TextAlignmentOptions.Left);
        breakdownTitle.fontStyle = FontStyles.Bold;
        var lines = new List<TextMeshProUGUI>();
        if (st.tasks != null)
        {
            // Quá 4 việc thì chia 2 cột (tối đa 5 dòng / cột) để không chạm hàng nút
            int shown = Mathf.Min(st.tasks.Count, 10);
            bool twoCols = shown > 4;
            int perCol = twoCols ? Mathf.CeilToInt(shown / 2f) : shown;
            for (int i = 0; i < shown; i++)
            {
                TaskLine t = st.tasks[i];
                bool done = t.done >= t.total;
                string mark = done ? "<color=#8BE07A>[x]</color>" : "<color=#E08A6A>[ ]</color>"; // font không có ký tự ✔ / ✘
                int col = twoCols ? i / perCol : 0, row = twoCols ? i % perCol : i;
                float x = twoCols ? (col == 0 ? 145f : 525f) : 330f, w = twoCols ? 345f : 720f;
                TextMeshProUGUI l = UIFactory.Text(root, "Task" + i, $"{mark}  {t.title}  <color=#FFE3AE>{t.done} / {t.total}</color>", twoCols ? 22f : 28f,
                    new Color(0.88f, 0.82f, 0.74f, 0f), new Vector2(0.5f, 0.5f), new Vector2(x, -210f - row * (twoCols ? 32f : 38f)), new Vector2(w, 36f), TextAlignmentOptions.Left);
                l.enableAutoSizing = true;
                l.fontSizeMin = 14f;
                l.fontSizeMax = twoCols ? 22f : 28f;
                l.textWrappingMode = TextWrappingModes.NoWrap;
                lines.Add(l);
            }
        }

        Button nextBtn = UIFactory.Button(root, "Next", "Back to Truck", new Vector2(0.5f, 0.5f), new Vector2(-230f, -440f), new Vector2(380f, 84f), new Color(0.85f, 0.62f, 0.2f), new Color(0.1f, 0.06f, 0.02f), next);
        Button menuBtn = UIFactory.Button(root, "Menu", "Main Menu", new Vector2(0.5f, 0.5f), new Vector2(230f, -440f), new Vector2(380f, 84f), new Color(0.22f, 0.19f, 0.16f), Color.white, menu);
        var btnGroup = Group(nextBtn, menuBtn);

        // --- Trình tự animation
        Play(sfx.winSting);
        yield return UIAnim.Fade(group, 0f, 1f, 0.5f);

        StartCoroutine(UIAnim.Move(title.rectTransform, new Vector2(0f, 600f), new Vector2(0f, 360f), 0.6f, UIAnim.OutBack));
        yield return UIAnim.Tween(0.5f, UIAnim.OutCubic, k => sub.alpha = k);
        yield return UIAnim.Scale(house.transform, Vector3.zero, Vector3.one, 0.45f, UIAnim.OutBack);

        // Con dấu nện xuống
        yield return UIAnim.Tween(0.18f, UIAnim.InCubic, k =>
        {
            stampGroup.alpha = k;
            stamp.localScale = Vector3.one * Mathf.Lerp(3f, 1f, k);
            stamp.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(24f, -12f, k));
        });
        Play(sfx.stamp);
        StartCoroutine(UIAnim.Shake(shakeRoot, 22f, 0.35f));
        yield return UIAnim.Wait(0.35f);

        foreach (var row in rows)
        {
            Vector2 end = row.rt.anchoredPosition;
            StartCoroutine(UIAnim.Move(row.rt, end + new Vector2(-80f, 0f), end, 0.3f, UIAnim.OutCubic));
            StartCoroutine(UIAnim.Fade(row.g, 0f, 1f, 0.3f));
            yield return row.count();
            yield return UIAnim.Wait(0.08f);
        }

        yield return UIAnim.Tween(0.25f, UIAnim.OutCubic, k => breakdownTitle.alpha = k);
        foreach (TextMeshProUGUI l in lines)
        {
            Tick();
            yield return UIAnim.Tween(0.18f, UIAnim.OutCubic, k => l.alpha = k);
        }

        yield return ShowButtons(btnGroup, nextBtn, menuBtn);
    }

    // ================================================================ THUA: BIÊN BẢN TAI NẠN LAO ĐỘNG

    private IEnumerator LoseRoutine(WinStats r, Action restart, Action menu)
    {
        Transform root = shakeRoot;

        var bg = UIFactory.Image(transform, "Background", null, new Color(0.02f, 0.015f, 0.012f, 0.94f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(bg.rectTransform).SetAsFirstSibling();
        var vig = UIFactory.Image(transform, "Vignette", ProceduralSprites.Vignette, new Color(0f, 0f, 0f, 0.85f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(vig.rectTransform).SetSiblingIndex(1);
        SpawnParticles(24, new Color(0.55f, 0.5f, 0.45f, 0.18f), up: false);

        // Tờ giấy
        RectTransform paper = UIFactory.Rect(root, "Paper", new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(1040f, 840f));
        Image paperImg = UIFactory.Image(paper, "Sheet", ProceduralSprites.RoundRect, new Color(0.93f, 0.89f, 0.79f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(paperImg.rectTransform);
        paperImg.type = Image.Type.Sliced;
        UIFactory.Image(paper, "Shadow", null, new Color(0f, 0f, 0f, 0.07f), new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(1040f, 4f));
        paper.localRotation = Quaternion.Euler(0f, 0f, -1.2f);

        TextMeshProUGUI T(string n, string text, float size, Color c, Vector2 pos, Vector2 box, TextAlignmentOptions a = TextAlignmentOptions.Left)
        {
            TextMeshProUGUI t = UIFactory.Text(paper, n, text, size, c, new Vector2(0.5f, 0.5f), pos, box, a);
            return t;
        }
        void Line(float y) => UIFactory.Image(paper, "Rule", null, new Color(0.2f, 0.16f, 0.12f, 0.35f), new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(920f, 2f));

        int caseNo = UnityEngine.Random.Range(10000, 99999);
        T("Company", "HAUNTSTEAD RENOVATION CO.  -  HUMAN RESOURCES", 22f, InkSoft, new Vector2(0f, 372f), new Vector2(940f, 30f), TextAlignmentOptions.Center);
        TextMeshProUGUI head = T("Title", "WORK ACCIDENT REPORT", 54f, Ink, new Vector2(0f, 322f), new Vector2(940f, 70f), TextAlignmentOptions.Center);
        head.fontStyle = FontStyles.Bold;
        T("Form", $"Form WA-13   ·   Case #{caseNo}   ·   House #{Mathf.Max(1, r.level)}", 22f, InkSoft, new Vector2(0f, 278f), new Vector2(940f, 30f), TextAlignmentOptions.Center);
        Line(252f);

        // Các mục điền (gõ dần)
        var fields = new List<(TextMeshProUGUI v, string text)>();
        // Online cả đội chết: liệt kê TỪNG NGƯỜI (tên: lý do - nơi), dòng sít hơn; còn lại giữ biên bản 1 người như cũ
        bool crew = r.casualties != null && r.casualties.Count > 1;
        float step = crew ? 34f : 40f;
        int fieldRows = 0;
        void Field(string label, string value, bool important = false)
        {
            float y = 212f - fieldRows * step;
            fieldRows++;
            TextMeshProUGUI l = T("L_" + label, label, 27f, InkSoft, new Vector2(-300f, y), new Vector2(320f, step));
            l.fontStyle = FontStyles.Bold;
            l.enableAutoSizing = true;
            l.fontSizeMin = 16f;
            l.fontSizeMax = crew ? 24f : 27f;
            TextMeshProUGUI v = T("V_" + label + fieldRows, "", crew ? 24f : 27f, important ? StampRed : Ink, new Vector2(170f, y), new Vector2(620f, step));
            v.enableAutoSizing = true;
            v.fontSizeMin = 14f;
            v.fontSizeMax = crew ? 24f : 27f;
            v.textWrappingMode = TextWrappingModes.NoWrap;
            fields.Add((v, value));
        }
        string time = $"{Mathf.FloorToInt(r.seconds) / 60:00}:{Mathf.FloorToInt(r.seconds) % 60:00}";
        if (crew)
        {
            Field("Crew:", $"{r.casualties.Count} contractors - none made it out");
            Field("Work site:", string.IsNullOrEmpty(r.house) ? "Unknown house" : r.house);
            Field("Time on site:", time);
            foreach (Casualty c in r.casualties)
                Field(c.name + ":", $"{(string.IsNullOrEmpty(c.cause) ? "Unknown causes" : c.cause)}  ({c.location})", important: true);
        }
        else
        {
            Field("Employee:", "Renovation contractor (you)");
            Field("Work site:", string.IsNullOrEmpty(r.house) ? "Unknown house" : r.house);
            Field("Location:", string.IsNullOrEmpty(r.location) ? "Unknown" : r.location);
            Field("Time on site:", time);
            Field("Cause of death:", string.IsNullOrEmpty(r.cause) ? "Unknown causes" : r.cause, important: true);
        }
        float lineY = 212f - fieldRows * step + 10f;
        float shift = Mathf.Min(0f, lineY - 22f); // nhiều người: đẩy phần dưới xuống
        Line(lineY);

        TextMeshProUGUI workHead = T("WorkHead", "WORK COMPLETED BEFORE THE INCIDENT", 24f, Ink, new Vector2(0f, -8f + shift), new Vector2(920f, 34f));
        workHead.fontStyle = FontStyles.Bold;
        var work = new List<TextMeshProUGUI>();
        // Nhiều loại việc (tới ~10): quá 4 dòng thì chia 2 cột, mỗi cột tối đa 5 dòng -> không đè lên dòng tiền / ghi chú
        int count = r.tasks != null ? Mathf.Min(r.tasks.Count, 10) : 0;
        bool twoCols = count > 4;
        int rows = twoCols ? Mathf.CeilToInt(count / 2f) : count;
        const float rowH = 30f;
        for (int i = 0; i < count; i++)
        {
            TaskLine t = r.tasks[i];
            string box = t.done >= t.total ? "[x]" : "[ ]";
            int col = twoCols ? i / rows : 0, row = twoCols ? i % rows : i;
            float y = -44f + shift - row * rowH;
            float colX = twoCols ? (col == 0 ? -235f : 235f) : 0f;
            float titleW = twoCols ? 360f : 760f, numX = twoCols ? colX + 175f : 380f;
            TextMeshProUGUI title = T("Work" + i, $"{box}  {t.title}", 23f, Ink, new Vector2(twoCols ? colX - 45f : -80f, y), new Vector2(titleW, rowH));
            title.enableAutoSizing = true;
            title.fontSizeMin = 15f;
            title.fontSizeMax = 23f;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            work.Add(title);
            work.Add(T("WorkN" + i, $"{t.done} / {t.total}", 23f, Ink, new Vector2(numX, y), new Vector2(twoCols ? 80f : 160f, rowH), TextAlignmentOptions.Right));
        }
        if (count == 0) work.Add(T("WorkNone", "Nothing. Absolutely nothing.", 25f, InkSoft, new Vector2(0f, -44f + shift), new Vector2(920f, 34f)));
        float payY = -44f + shift - Mathf.Max(1, rows) * rowH - 8f;
        TextMeshProUGUI pay = T("Pay", $"Wages earned before the incident:  ${r.money} / ${r.goal}", 25f, Ink, new Vector2(0f, payY), new Vector2(920f, 34f));
        pay.fontStyle = FontStyles.Bold;
        work.Add(pay);
        foreach (TextMeshProUGUI w in work) w.alpha = 0f;

        // Ghi chú ngay dưới dòng tiền (canh trên), chừa chỗ bên phải cho con dấu
        TextMeshProUGUI note = T("Note", "", 23f, InkSoft, new Vector2(-200f, payY - 30f - 55f), new Vector2(540f, 110f));
        note.fontStyle = FontStyles.Italic;
        note.textWrappingMode = TextWrappingModes.Normal;
        note.alignment = TextAlignmentOptions.TopLeft;
        string noteText = "Supervisor's note: " + (string.IsNullOrEmpty(r.hint) ? "Be more careful next time." : r.hint.Replace("Tip: ", ""));

        // Con dấu DECEASED
        RectTransform stamp = UIFactory.Rect(paper, "Stamp", new Vector2(0.5f, 0.5f), new Vector2(290f, -290f), new Vector2(400f, 130f));
        Image frame = UIFactory.Image(stamp, "Frame", ProceduralSprites.StampFrame, StampRed, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(frame.rectTransform);
        // Chữ nằm gọn trong khung (chừa lề cho viền dấu), tự thu nhỏ nếu font rộng hơn
        TextMeshProUGUI stampText = UIFactory.Text(stamp, "Text", "DECEASED", 64f, StampRed, new Vector2(0.5f, 0.5f), new Vector2(0f, -2f), new Vector2(340f, 100f));
        stampText.fontStyle = FontStyles.Bold;
        stampText.alignment = TextAlignmentOptions.Center;
        stampText.textWrappingMode = TextWrappingModes.NoWrap;
        stampText.enableAutoSizing = true;
        stampText.fontSizeMin = 30f;
        stampText.fontSizeMax = 64f;
        var stampGroup = stamp.gameObject.AddComponent<CanvasGroup>();
        stampGroup.alpha = 0f;

        Button restartBtn = UIFactory.Button(root, "Restart", "Back to Truck", new Vector2(0.5f, 0.5f), new Vector2(-230f, -460f), new Vector2(380f, 80f), new Color(0.62f, 0.1f, 0.07f), Color.white, restart);
        Button menuBtn = UIFactory.Button(root, "Menu", "Main Menu", new Vector2(0.5f, 0.5f), new Vector2(230f, -460f), new Vector2(380f, 80f), new Color(0.2f, 0.16f, 0.15f), Color.white, menu);
        var btnGroup = Group(restartBtn, menuBtn);

        // --- Trình tự animation
        Play(sfx.loseSting);
        yield return UIAnim.Fade(group, 0f, 1f, 0.4f);
        yield return UIAnim.Move(paper, new Vector2(0f, -1100f), new Vector2(0f, 40f), 0.6f, UIAnim.OutCubic);

        foreach (var (v, text) in fields)
        {
            yield return UIAnim.Typewriter(v, text, 70f);
            yield return UIAnim.Wait(0.05f);
        }
        yield return UIAnim.Wait(0.2f);
        foreach (TextMeshProUGUI w in work)
        {
            Tick();
            yield return UIAnim.Tween(0.14f, UIAnim.OutCubic, k => w.alpha = k);
        }
        yield return UIAnim.Typewriter(note, noteText, 60f);
        yield return UIAnim.Wait(0.3f);

        // Đóng dấu
        yield return UIAnim.Tween(0.16f, UIAnim.InCubic, k =>
        {
            stampGroup.alpha = k;
            stamp.localScale = Vector3.one * Mathf.Lerp(3f, 1f, k);
            stamp.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(30f, 10f, k));
        });
        Play(sfx.stamp != null ? sfx.stamp : sfx.letterHit);
        StartCoroutine(UIAnim.Shake(shakeRoot, 20f, 0.3f));
        yield return UIAnim.Wait(0.4f);

        yield return ShowButtons(btnGroup, restartBtn, menuBtn);
    }

    // ================================================================ Chung

    private CanvasGroup Group(params Button[] buttons)
    {
        var holder = UIFactory.Rect(shakeRoot, "Buttons", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(holder);
        foreach (Button b in buttons) b.transform.SetParent(holder, true);
        var g = holder.gameObject.AddComponent<CanvasGroup>();
        g.alpha = 0f;
        g.interactable = false;
        g.blocksRaycasts = false;
        return g;
    }

    private IEnumerator ShowButtons(CanvasGroup g, params Button[] buttons)
    {
        var rts = new List<(RectTransform rt, Vector2 end)>();
        foreach (Button b in buttons)
        {
            var rt = (RectTransform)b.transform;
            rts.Add((rt, rt.anchoredPosition));
        }
        yield return UIAnim.Tween(0.45f, UIAnim.OutBack, k =>
        {
            g.alpha = Mathf.Clamp01(k);
            foreach (var (rt, end) in rts) rt.anchoredPosition = end + new Vector2(0f, Mathf.LerpUnclamped(-60f, 0f, k));
        });
        g.interactable = true;
        g.blocksRaycasts = true;
    }

    private void SpawnParticles(int count, Color color, bool up)
    {
        for (int i = 0; i < count; i++)
        {
            float size = UnityEngine.Random.Range(6f, 22f);
            var img = UIFactory.Image(transform, "Particle", ProceduralSprites.SoftCircle, color, new Vector2(0.5f, 0.5f),
                new Vector2(UnityEngine.Random.Range(-980f, 980f), UnityEngine.Random.Range(-560f, 560f)), new Vector2(size, size));
            img.rectTransform.SetSiblingIndex(2);
            particles.Add(img.rectTransform);
            float vy = UnityEngine.Random.Range(12f, 45f) * (up ? 1f : -1f);
            particleVel.Add(new Vector2(UnityEngine.Random.Range(-10f, 10f), vy));
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime;

        // Bụi / tro trôi, ra khỏi màn thì vòng lại
        for (int i = 0; i < particles.Count; i++)
        {
            RectTransform p = particles[i];
            Vector2 pos = p.anchoredPosition + particleVel[i] * dt + new Vector2(Mathf.Sin(t + i) * 8f * dt, 0f);
            if (pos.y > 580f) pos.y = -580f;
            if (pos.y < -580f) pos.y = 580f;
            p.anchoredPosition = pos;
        }
    }

    private void Tick()
    {
        if (sfx.tick == null || Time.unscaledTime - lastTick < 0.05f) return;
        lastTick = Time.unscaledTime;
        audioSource.PlayOneShot(sfx.tick, 0.5f);
    }

    private void Play(AudioClip clip)
    {
        if (clip != null) audioSource.PlayOneShot(clip);
    }
}
