using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Trang web "HauntMart.com" trên máy tính xe tải: 4 tab (dụng cụ cũ / mới / chống quái / vật tư), thẻ hàng có giá, mô tả,
/// số đã có, nút MUA. Tiền chung cả đội; online mọi người cùng mua (host duyệt). [Esc] hoặc nút X để đóng.
/// </summary>
public class ShopUI : MonoBehaviour
{
    public static bool IsOpen => instance != null && instance.canvas != null && instance.canvas.gameObject.activeSelf;
    private static ShopUI instance;

    private static readonly Color Bg = new Color(0.07f, 0.09f, 0.14f, 0.97f);
    private static readonly Color Card = new Color(0.13f, 0.16f, 0.24f, 1f);
    private static readonly Color Ink = new Color(0.92f, 0.9f, 0.85f);
    private static readonly Color Soft = new Color(0.62f, 0.66f, 0.74f);
    private static readonly Color Gold = new Color(1f, 0.8f, 0.25f);
    private static readonly Color Good = new Color(0.35f, 0.8f, 0.4f);
    private static readonly Color Bad = new Color(0.95f, 0.4f, 0.35f);

    private Canvas canvas;
    private RectTransform grid;
    private TextMeshProUGUI wallet, footer, log;
    private readonly List<(Button b, ShopCatalog.Category c, Image img)> tabs = new List<(Button, ShopCatalog.Category, Image)>();
    private ShopCatalog.Category tab = ShopCatalog.Category.Defense;
    private readonly List<(Behaviour b, bool was)> disabled = new List<(Behaviour, bool)>();
    private float errorUntil;

    public static void Open()
    {
        if (instance == null) instance = new GameObject("ShopUI").AddComponent<ShopUI>();
        instance.Show();
    }

    public static void CloseIfOpen()
    {
        if (instance != null) instance.Hide();
    }

    private void Build()
    {
        UIFactory.EnsureEventSystem();
        canvas = UIFactory.Canvas("HauntMart", 600, false); // trên HUD
        canvas.transform.SetParent(transform, false);
        Transform c = canvas.transform;
        Image dim = UIFactory.Image(c, "Dim", null, new Color(0f, 0f, 0f, 0.55f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(dim.rectTransform);
        dim.raycastTarget = true;
        Image win = UIFactory.Image(c, "Window", ProceduralSprites.RoundRect, Bg, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1600f, 920f));
        win.raycastTarget = true;
        Transform w = win.transform;

        // Thanh tiêu đề
        UIFactory.Image(w, "Header", ProceduralSprites.RoundRect, new Color(0.16f, 0.1f, 0.22f), new Vector2(0.5f, 1f), new Vector2(0f, -50f), new Vector2(1580f, 86f));
        TextMeshProUGUI title = UIFactory.Text(w, "Title", "<b>HAUNT<color=#FFCC40>MART</color></b><size=55%>  .com</size>", 54f, Ink,
            new Vector2(0f, 1f), new Vector2(270f, -50f), new Vector2(480f, 80f), TextAlignmentOptions.Left);
        UIFactory.Text(w, "Tag", "Tools & protection for haunted renovation crews", 22f, Soft,
            new Vector2(0.5f, 1f), new Vector2(-40f, -52f), new Vector2(600f, 40f), TextAlignmentOptions.Center);
        wallet = UIFactory.Text(w, "Wallet", "", 34f, Gold, new Vector2(1f, 1f), new Vector2(-300f, -50f), new Vector2(420f, 60f), TextAlignmentOptions.Right);
        UIFactory.Button(w, "Close", "X", new Vector2(1f, 1f), new Vector2(-44f, -50f), new Vector2(56f, 56f), new Color(0.55f, 0.15f, 0.15f), Color.white, Hide);

        // Tab
        var cats = new[] { ShopCatalog.Category.Defense, ShopCatalog.Category.NewTool, ShopCatalog.Category.OldTool, ShopCatalog.Category.Supply };
        for (int i = 0; i < cats.Length; i++)
        {
            ShopCatalog.Category cat = cats[i];
            Button b = UIFactory.Button(w, "Tab" + i, ShopCatalog.CategoryName(cat), new Vector2(0f, 1f), new Vector2(200f + i * 330f, -140f), new Vector2(310f, 56f),
                Card, Ink, () => { tab = cat; Refresh(); });
            tabs.Add((b, cat, b.GetComponent<Image>()));
        }

        grid = UIFactory.Rect(w, "Grid", new Vector2(0.5f, 1f), new Vector2(0f, -470f), new Vector2(1540f, 600f));
        footer = UIFactory.Text(w, "Footer", "", 22f, Soft, new Vector2(0.5f, 0f), new Vector2(0f, 62f), new Vector2(1540f, 70f), TextAlignmentOptions.Left);
        footer.textWrappingMode = TextWrappingModes.Normal;
        log = UIFactory.Text(w, "Log", "", 22f, Good, new Vector2(0.5f, 0f), new Vector2(0f, 20f), new Vector2(1540f, 34f), TextAlignmentOptions.Left);

        CrewStore.Changed += Refresh;
        ShopService.Purchased += OnPurchased;
    }

    private void OnDestroy()
    {
        CrewStore.Changed -= Refresh;
        ShopService.Purchased -= OnPurchased;
        RestoreInput();
        if (instance == this) instance = null;
    }

    private void Show()
    {
        if (canvas == null) Build();
        canvas.gameObject.SetActive(true);
        disabled.Clear();
        PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
        if (motor != null)
            foreach (Behaviour b in new Behaviour[] { motor.GetComponent<InputManager>(), motor.GetComponent<PlayerInteract>(), motor.GetComponent<DoorDragger>() })
            {
                if (b == null) continue;
                disabled.Add((b, b.enabled));
                b.enabled = false;
            }
        CursorLockManager.SetLocked(false);
        AudioLibrary.PlayAt("Lobby/Computer", Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.5f, 5f, ProceduralAudio.Pop, 0.05f, 0f);
        log.text = string.IsNullOrEmpty(ShopService.LastPurchase) ? "" : "Last order: " + ShopService.LastPurchase;
        Refresh();
    }

    private void Hide()
    {
        if (canvas == null || !canvas.gameObject.activeSelf) return;
        canvas.gameObject.SetActive(false);
        RestoreInput();
        CursorLockManager.SetLocked(true);
    }

    private void RestoreInput()
    {
        foreach (var (b, was) in disabled) if (b != null) b.enabled = was;
        disabled.Clear();
    }

    private void Update()
    {
        if (!IsOpen) return;
        Keyboard kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)) { Hide(); return; }
        if (Cursor.lockState != CursorLockMode.None) CursorLockManager.SetLocked(false);
        if (errorUntil > 0f && Time.unscaledTime > errorUntil) { errorUntil = 0f; Refresh(); }
    }

    private void OnPurchased(string line)
    {
        if (log == null) return;
        log.text = "Last order: " + line;
        log.color = Good;
        if (IsOpen) AudioLibrary.PlayAt("Lobby/Purchase", Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.6f, 5f, ProceduralAudio.Drip, 0.05f, 0f);
    }

    // ================================================================ Vẽ

    private void Refresh()
    {
        if (canvas == null) return;
        wallet.text = $"Crew funds: <b>${CrewStore.Wallet}</b>";
        foreach (var (b, cat, img) in tabs) img.color = cat == tab ? new Color(0.45f, 0.3f, 0.55f) : Card;

        for (int i = grid.childCount - 1; i >= 0; i--) Destroy(grid.GetChild(i).gameObject);
        int n = 0;
        for (int i = 0; i < ShopCatalog.Items.Length; i++)
        {
            if (ShopCatalog.Items[i].category != tab) continue;
            int col = n % 3, row = n / 3;
            MakeCard(i, new Vector2(-515f + col * 515f, 150f - row * 305f));
            n++;
        }

        // Tóm tắt thùng hàng kỳ tới
        var tools = new List<string>();
        var goods = new List<string>();
        for (int i = 0; i < ShopCatalog.Items.Length; i++)
        {
            int k = CrewStore.Counts[i];
            if (k <= 0) continue;
            ShopCatalog.Item it = ShopCatalog.Items[i];
            (it.permanent ? tools : goods).Add($"{it.name} x{k * Mathf.Max(1, it.amount)}");
        }
        if (errorUntil <= 0f)
        {
            footer.color = Soft;
            footer.text = "<b>Delivered to the next house (crate in the foyer):</b>  " +
                          (goods.Count > 0 ? string.Join(", ", goods) : "<i>nothing yet</i>") +
                          "\n<b>Crew tools (every house this shift):</b>  " + (tools.Count > 0 ? string.Join(", ", tools) : "<i>company tools only</i>");
        }
    }

    private void MakeCard(int index, Vector2 pos)
    {
        ShopCatalog.Item it = ShopCatalog.Items[index];
        Image card = UIFactory.Image(grid, "Card" + index, ProceduralSprites.RoundRect, Card, new Vector2(0.5f, 0.5f), pos, new Vector2(495f, 290f));
        Transform t = card.transform;
        string badge = it.category == ShopCatalog.Category.OldTool ? "<color=#C9A27A>USED</color>"
                     : it.category == ShopCatalog.Category.NewTool ? "<color=#7FE0FF>NEW</color>"
                     : it.category == ShopCatalog.Category.Defense ? "<color=#FF9A7A>ANTI-MONSTER</color>" : "<color=#A0E08A>SUPPLY</color>";
        UIFactory.Text(t, "Badge", badge, 17f, Ink, new Vector2(0f, 1f), new Vector2(110f, -24f), new Vector2(200f, 26f), TextAlignmentOptions.Left);
        UIFactory.Text(t, "Name", $"<b>{it.name}</b>", 30f, Ink, new Vector2(0f, 1f), new Vector2(170f, -58f), new Vector2(320f, 40f), TextAlignmentOptions.Left);
        UIFactory.Text(t, "Price", $"<b>${it.price}</b>", 34f, Gold, new Vector2(1f, 1f), new Vector2(-80f, -50f), new Vector2(140f, 50f), TextAlignmentOptions.Right);
        TextMeshProUGUI blurb = UIFactory.Text(t, "Blurb", it.blurb, 20f, Soft, new Vector2(0.5f, 1f), new Vector2(0f, -140f), new Vector2(455f, 110f), TextAlignmentOptions.TopLeft);
        blurb.textWrappingMode = TextWrappingModes.Normal;

        int have = CrewStore.Counts[index];
        string status = it.permanent ? $"Owned {have}/{it.maxOwned}" : $"In next crate: {have * Mathf.Max(1, it.amount)}" + (it.amount > 1 ? "" : $"/{it.maxOwned}");
        string why = CrewStore.CannotBuy(index);
        if (why != null && why.StartsWith("Unlocks")) status = why; // chưa tới level mở món này
        UIFactory.Text(t, "Status", status, 20f, have > 0 ? Good : Soft, new Vector2(0f, 0f), new Vector2(130f, 36f), new Vector2(240f, 34f), TextAlignmentOptions.Left);
        bool ok = why == null;
        Button buy = UIFactory.Button(t, "Buy", ok ? "BUY" : why == "Not enough money" ? "NO CASH" : why.StartsWith("Unlocks") ? "LOCKED" : "MAXED", new Vector2(1f, 0f), new Vector2(-95f, 38f), new Vector2(160f, 50f),
            ok ? new Color(0.2f, 0.55f, 0.28f) : new Color(0.3f, 0.3f, 0.34f), Color.white, () => OnBuy(index));
        buy.interactable = ok;
    }

    private void OnBuy(int index)
    {
        string err = ShopService.Buy(index);
        if (err == null)
        {
            if (NetWorld.IsClient)
            {
                footer.color = Gold;
                footer.text = "Order sent to the host...";
                errorUntil = Time.unscaledTime + 1.5f;
            }
            return;
        }
        footer.color = Bad;
        footer.text = err;
        errorUntil = Time.unscaledTime + 2f;
    }
}
