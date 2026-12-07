using TMPro;
using UnityEngine;

/// <summary>
/// Laptop trên bàn trong xe tải: [E] mở trang HauntMart. Màn hình laptop hiện logo + tiền của đội (nhấp nháy con trỏ).
/// LobbyDirector tự dựng (không cần sửa scene).
/// </summary>
public class ShopComputer : Interactable
{
    private TextMeshPro screenText;
    private float blink;

    public override string OnLook() => $"[E] Open HauntMart  (crew funds ${CrewStore.Wallet})";

    protected override void Interact() => ShopUI.Open();

    /// <summary>Dựng laptop (đế + màn hình mở nghiêng) tại 'pos', mặt hướng 'facing'.</summary>
    public static ShopComputer Create(Transform parent, Vector3 pos, Vector3 facing)
    {
        var root = new GameObject("HauntMartLaptop");
        root.transform.SetParent(parent, true);
        root.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-facing, Vector3.up)); // +Z của laptop = phía sau màn hình
        int layer = LayerMask.NameToLayer("Interactable");
        root.layer = layer;

        Material shell = Mat(new Color(0.18f, 0.19f, 0.22f), 0.5f, 0.4f);
        Material keys = Mat(new Color(0.08f, 0.08f, 0.09f), 0.3f, 0f);
        Material glow = Mat(new Color(0.05f, 0.08f, 0.14f), 0.15f, 0f); // mờ: không loá đốm đèn
        glow.EnableKeyword("_EMISSION");
        glow.SetColor("_EmissionColor", new Color(0.08f, 0.12f, 0.25f) * 1.5f);

        Box(root.transform, "Base", new Vector3(0f, 0.01f, 0f), new Vector3(0.34f, 0.02f, 0.24f), Vector3.zero, shell, layer);
        Box(root.transform, "Keys", new Vector3(0f, 0.021f, -0.02f), new Vector3(0.3f, 0.003f, 0.12f), Vector3.zero, keys, layer);
        var lid = new GameObject("Lid").transform;
        lid.SetParent(root.transform, false);
        lid.localPosition = new Vector3(0f, 0.02f, 0.115f);
        lid.localRotation = Quaternion.Euler(105f, 0f, 0f); // mở nghiêng ra sau
        Box(lid, "LidShell", new Vector3(0f, 0f, -0.115f), new Vector3(0.34f, 0.012f, 0.23f), Vector3.zero, shell, layer);
        Box(lid, "Screen", new Vector3(0f, -0.007f, -0.115f), new Vector3(0.31f, 0.002f, 0.2f), Vector3.zero, glow, layer);

        var txt = new GameObject("ScreenText").AddComponent<TextMeshPro>();
        txt.transform.SetParent(lid, false);
        txt.transform.localPosition = new Vector3(0f, -0.0095f, -0.115f);
        txt.transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.back); // chữ đọc được từ phía trước màn hình
        txt.rectTransform.sizeDelta = new Vector2(0.29f, 0.18f);
        txt.fontSize = 0.32f;
        txt.alignment = TextAlignmentOptions.Center;
        txt.color = new Color(1f, 0.85f, 0.35f);

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.11f, 0.05f);
        col.size = new Vector3(0.36f, 0.24f, 0.3f);
        var light = new GameObject("ScreenGlow").AddComponent<Light>();
        light.transform.SetParent(root.transform, false);
        light.transform.localPosition = new Vector3(0f, 0.12f, -0.12f);
        light.type = LightType.Point;
        light.color = new Color(0.45f, 0.6f, 1f);
        light.range = 1.1f;
        light.intensity = 0.6f;
        light.shadows = LightShadows.None;

        ShopComputer pc = root.AddComponent<ShopComputer>();
        pc.screenText = txt;
        return pc;
    }

    private void Update()
    {
        if (screenText == null) return;
        blink += Time.deltaTime;
        string cursor = (blink % 1f) < 0.5f ? "_" : " ";
        screenText.text = $"<b>HAUNT<color=#FFFFFF>MART</color></b>\n<size=60%>crew funds ${CrewStore.Wallet}</size>\n<size=45%>[E] shop now{cursor}</size>";
    }

    private static void Box(Transform parent, string n, Vector3 pos, Vector3 size, Vector3 euler, Material m, int layer)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = n;
        Destroy(b.GetComponent<Collider>());
        b.layer = layer;
        b.transform.SetParent(parent, false);
        b.transform.localPosition = pos;
        b.transform.localScale = size;
        b.transform.localEulerAngles = euler;
        b.GetComponent<Renderer>().sharedMaterial = m;
    }

    private static Material Mat(Color c, float smooth, float metal)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        return m;
    }
}
