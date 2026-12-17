using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Tâm ngắm giữa màn hình (gắn lên Player, tự dựng UI lúc chạy):
///  - Bình thường: chấm tròn trắng viền đen (thấy rõ trên mọi nền).
///  - Nhắm vào vật tương tác được: đổi thành icon bàn tay (nảy nhẹ) + dòng nhắc bên dưới.
///  - Ẩn khi đang trốn trong tủ, bị trói, đã chết hoặc đang mở chuột (menu).
/// Nếu PlayerUI chưa gán ô chữ (interactionPrompt / playerHint) thì CrosshairUI gắn ô chữ của nó vào,
/// nên dòng nhắc "Hide", "Pet the cat", "Inventory full"... luôn hiện.
/// </summary>
public class CrosshairUI : MonoBehaviour
{
    [SerializeField] private float dotSize = 14f;
    [SerializeField] private float handSize = 58f;
    [SerializeField] private Color dotColor = new Color(1f, 1f, 1f, 0.9f);
    [SerializeField] private Color handColor = Color.white;
    [SerializeField] private float promptSize = 26f;

    private PlayerInteract interact;
    private PlayerHealth health;
    private PlayerRestraint restraint;

    private GameObject root;
    private Image dot;
    private Image hand;
    private RectTransform handRect;
    private TextMeshProUGUI prompt;
    private TextMeshProUGUI hint;
    private float handScale;

    private static Sprite dotSprite, handSprite;
    private Image actionCard;
    private Sprite doorCard, mopCard, hideCard, readCard;
    private InputManager input;
    private PlayerUI playerUI;
    private TextMeshProUGUI cardCaption;
    private string lastDoorText;
    private string doorExtra;
    private bool hasGrabLine;

    // Parse only when the text changes. A locked door can have its own instructions.
    private void ReadDoorText(string text)
    {
        if (text == lastDoorText) return;
        lastDoorText = text;
        hasGrabLine = false;
        doorExtra = null;
        if (string.IsNullOrEmpty(text)) return;
        foreach (string line in text.Split('\n'))
        {
            if (line.Contains("LMB")) { hasGrabLine = true; continue; }
            string part = line.Trim();
            if (part.Length > 0) doorExtra = doorExtra == null ? part : doorExtra + "\n" + part;
        }
    }

    private Sprite CardFor(Interactable target)
    {
        if (input == null || !input.HasInput) return null;
        // Printed E label is only valid for the default binding.
        if (input.onFoot.Interact.bindings[0].effectivePath != "<Keyboard>/e") return null;
        if (target is FieldManualNote) return readCard;
        if (target is HidingSpot spot && !spot.Occupied) return hideCard;
        if (target is PickableItem && target.TryGetComponent<MopTool>(out _)) return mopCard;
        return null;
    }

    private void Awake()
    {
        interact = GetComponent<PlayerInteract>();
        health = GetComponent<PlayerHealth>();
        restraint = GetComponent<PlayerRestraint>();
        if (GetComponent<ChaseIndicator>() == null) gameObject.AddComponent<ChaseIndicator>(); // cảnh báo bị truy đuổi
        if (GetComponent<DoorDragger>() == null) gameObject.AddComponent<DoorDragger>();       // giữ chuột trái kéo cửa
    }

    private void Start()
    {
        playerUI = GetComponent<PlayerUI>();
        input = GetComponent<InputManager>();
        Build();
        InjectIntoPlayerUI();
    }

    private void OnDestroy()
    {
        if (playerUI != null) playerUI.SetGraphicPromptActive(false);
        if (root != null) Destroy(root);
    }

    private void LateUpdate()
    {
        if (root == null) return;

        bool hidden = (health != null && health.IsDead)
                      || (restraint != null && restraint.IsRestrained)
                      || PlayerHiding.PlayerIsHidden
                      || (CursorLockManager.Instance != null && !CursorLockManager.IsLocked);

        if (root.activeSelf == hidden) root.SetActive(!hidden);
        bool inactive = interact == null || !interact.isActiveAndEnabled;
        var target = !hidden && !inactive ? interact.CurrentTarget : null;
        Sprite card = null;
        string caption = null;
        bool suppressGrab = false;
        if (target is DragDoor door && door != null)
        {
            ReadDoorText(playerUI != null ? playerUI.InteractionText : door.OnLook());
            if (hasGrabLine)
            {
                // The E ray can reach farther than the door grab ray.
                bool canGrab = DoorDragger.CanGrab(door);
                suppressGrab = !canGrab;
                if (canGrab) card = doorCard;
                if (card != null || !canGrab) caption = doorExtra;
            }
        }
        else if (target != null) card = CardFor(target);

        actionCard.sprite = card;
        actionCard.enabled = card != null;
        cardCaption.enabled = !string.IsNullOrEmpty(caption);
        if (cardCaption.enabled)
        {
            cardCaption.text = caption;
            cardCaption.rectTransform.anchoredPosition = card != null
                ? new Vector2(0, actionCard.rectTransform.anchoredPosition.y + actionCard.rectTransform.rect.yMin - 6f)
                : prompt.rectTransform.anchoredPosition;
        }
        if (playerUI != null) playerUI.SetGraphicPromptActive(hidden || inactive || card != null || cardCaption.enabled || suppressGrab);
        if (hidden) return;

        bool targeting = target != null;

        dot.enabled = !targeting;
        hand.enabled = targeting && !actionCard.enabled;

        // Icon bàn tay nảy nhẹ khi vừa nhắm trúng
        handScale = targeting ? Mathf.MoveTowards(handScale, 1f, Time.deltaTime * 6f) : 0.6f;
        float pop = targeting ? 1f + Mathf.Sin(Mathf.Clamp01(handScale) * Mathf.PI) * 0.15f : 1f;
        handRect.localScale = Vector3.one * Mathf.Clamp01(handScale) * pop;
    }

    // ================================================================ Dựng UI

    private void Build()
    {
        root = new GameObject("CrosshairUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        if (dotSprite == null) dotSprite = FieldHUDArt.Load("dot") ?? MakeDotSprite();
        doorCard = FieldHUDArt.Load("door");
        mopCard = FieldHUDArt.Load("mop");
        hideCard = FieldHUDArt.Load("wardrobe");
        readCard = FieldHUDArt.Load("read");
        actionCard = MakeImage("Target action", null, 300f, Color.white);
        actionCard.rectTransform.sizeDelta = new Vector2(300, 144);
        actionCard.rectTransform.anchoredPosition = new Vector2(0, -20);
        actionCard.enabled = false;
        if (handSprite == null) handSprite = FieldHUDArt.Load("hand") ?? MakeHandSprite();

        dot = MakeImage("Dot", dotSprite, dotSize, dotColor);
        hand = MakeImage("Hand", handSprite, handSize, handColor);
        handRect = hand.rectTransform;
        hand.enabled = false;

        TMP_FontAsset font = FindFont();
        prompt = MakeText("Prompt", font, promptSize, new Vector2(0.5f, 0.5f), new Vector2(0f, -handSize * 0.5f - 12f), new Vector2(900f, 110f), TextAlignmentOptions.Top);
        prompt.rectTransform.pivot = new Vector2(0.5f, 1f);
        cardCaption = MakeText("Action caption", font, promptSize, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 110f), TextAlignmentOptions.Top);
        cardCaption.rectTransform.pivot = prompt.rectTransform.pivot;
        cardCaption.enabled = false;
        hint = MakeText("Hint", font, 22f, new Vector2(1f, 0f), new Vector2(-240f, 215f), new Vector2(440f, 90f), TextAlignmentOptions.BottomRight);
    }

    private Image MakeImage(string name, Sprite sprite, float size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(root.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(size, size);
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        img.preserveAspect = true;
        return img;
    }

    private TextMeshProUGUI MakeText(string name, TMP_FontAsset font, float size, Vector2 anchor, Vector2 pos, Vector2 box, TextAlignmentOptions align)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(root.transform, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = box;

        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.fontSize = size;
        t.alignment = align;
        t.color = Color.white;
        t.raycastTarget = false;
        t.outlineWidth = 0.2f;       // viền đen cho dễ đọc trên nền sáng
        t.outlineColor = new Color32(0, 0, 0, 200);
        return t;
    }

    private static TMP_FontAsset FindFont()
    {
        foreach (TMP_Text t in FindObjectsByType<TMP_Text>(FindObjectsSortMode.None))
            if (t.font != null) return t.font;
        return TMP_Settings.defaultFontAsset;
    }

    /// <summary>PlayerUI chưa có ô chữ (HUD mới không tạo) -> gắn ô chữ của crosshair vào.</summary>
    private void InjectIntoPlayerUI()
    {
        if (!TryGetComponent(out PlayerUI ui)) return;
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

        FieldInfo promptField = typeof(PlayerUI).GetField("interactionPrompt", flags);
        FieldInfo hintField = typeof(PlayerUI).GetField("playerHint", flags);

        if (promptField != null && promptField.GetValue(ui) as TMP_Text == null) promptField.SetValue(ui, prompt);
        else prompt.gameObject.SetActive(false); // đã có ô chữ riêng trong scene

        if (hintField != null && hintField.GetValue(ui) as TMP_Text == null) hintField.SetValue(ui, hint);
        else hint.gameObject.SetActive(false);
    }

    // ================================================================ Sprite vẽ bằng code

    private static Sprite MakeDotSprite()
    {
        const int s = 32;
        var tex = NewTexture(s);
        var px = new Color32[s * s];
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s * 0.5f, s * 0.5f)) - s * 0.3f;
                px[y * s + x] = Shade(d, 3f);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>Bàn tay mở (lòng bàn tay + 4 ngón + ngón cái), trắng viền đen.</summary>
    private static Sprite MakeHandSprite()
    {
        const int s = 64;
        var tex = NewTexture(s);
        var px = new Color32[s * s];
        for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float d = RoundRect(p, new Vector2(33f, 21f), new Vector2(12f, 12f), 5f);           // lòng bàn tay
                d = Mathf.Min(d, Capsule(p, new Vector2(23f, 30f), new Vector2(23f, 50f), 3.6f));   // ngón trỏ
                d = Mathf.Min(d, Capsule(p, new Vector2(30.5f, 31f), new Vector2(30.5f, 55f), 3.6f)); // ngón giữa
                d = Mathf.Min(d, Capsule(p, new Vector2(38f, 31f), new Vector2(38f, 53f), 3.6f));   // ngón áp út
                d = Mathf.Min(d, Capsule(p, new Vector2(45f, 29f), new Vector2(45f, 46f), 3.3f));   // ngón út
                d = Mathf.Min(d, Capsule(p, new Vector2(22f, 18f), new Vector2(11f, 31f), 4f));     // ngón cái
                px[y * s + x] = Shade(d, 3.2f);
            }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100f);
    }

    private static Texture2D NewTexture(int size) =>
        new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };

    /// <summary>d &lt; 0: trong hình (trắng); 0..outline: viền (đen); ngoài: trong suốt. Có khử răng cưa.</summary>
    private static Color32 Shade(float d, float outline)
    {
        float fill = Mathf.Clamp01(0.5f - d);                 // 1 trong hình
        float edge = Mathf.Clamp01(0.5f - (d - outline));     // 1 trong vùng viền
        byte c = (byte)(255f * fill);
        byte a = (byte)(255f * Mathf.Max(fill, edge * 0.85f));
        return new Color32(c, c, c, a);
    }

    private static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        Vector2 pa = p - a, ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
        return (pa - ba * h).magnitude - r;
    }

    private static float RoundRect(Vector2 p, Vector2 center, Vector2 half, float r)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - center.x), Mathf.Abs(p.y - center.y)) - half + new Vector2(r, r);
        return new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }
}
