using System.Collections;
using UnityEngine;

/// <summary>
/// Bánh quy gừng nằm trên sàn = người chơi bị Baker Cat nhào chết (online). NetPlayerAvatar sinh ra thay cho xác.
/// Đồng đội còn sống nhìn vào + [E]: cầm lên ăn (hoạt cảnh 3 miếng cắn) -> hồi máu. Người-biến-thành-bánh vẫn nói được
/// (camera của họ nằm ở cái bánh, giọng phát ra từ đó) nhưng không làm gì khác; bị ăn rồi thì chuyển sang dead cam.
/// </summary>
public class BiscuitPickup : Interactable
{
    public const float HealAmount = 40f;

    private NetPlayerAvatar owner;

    public void Init(NetPlayerAvatar avatar) => owner = avatar;

    private static PlayerHealth LocalHealth()
    {
        PlayerMotor m = FindFirstObjectByType<PlayerMotor>();
        return m != null ? m.GetComponent<PlayerHealth>() : null;
    }

    public override string OnLook()
    {
        PlayerHealth h = LocalHealth();
        if (h == null || h.IsDead || owner == null || owner.IsOwner) return string.Empty;
        return $"[E] Eat {owner.PlayerName}... (+{HealAmount:0} HP)";
    }

    protected override void Interact()
    {
        PlayerHealth h = LocalHealth();
        if (h == null || h.IsDead || owner == null || owner.IsOwner || BiscuitEater.Busy) return;
        BiscuitEater.Begin(h, this);
        owner.EatBiscuitRpc();        // chủ cái bánh biết mình đã bị ăn -> mọi máy xoá bánh
        gameObject.SetActive(false);  // máy mình ẩn ngay cho khỏi trễ
    }
}

/// <summary>Hoạt cảnh ăn bánh ở góc nhìn thứ nhất: đưa bánh lên miệng, cắn 3 miếng (đầu, 2 tay, thân + chân), vụn rơi, hồi máu.</summary>
public class BiscuitEater : MonoBehaviour
{
    public static bool Busy { get; private set; }

    public static void Begin(PlayerHealth eater, BiscuitPickup biscuit)
    {
        if (Busy || eater == null || biscuit == null) return;
        PlayerLook look = eater.GetComponent<PlayerLook>();
        Camera cam = look != null ? look.cam : Camera.main;
        if (cam == null) return;
        var e = eater.gameObject.AddComponent<BiscuitEater>();
        e.StartCoroutine(e.Eat(eater, cam, biscuit.gameObject));
    }

    private IEnumerator Eat(PlayerHealth eater, Camera cam, GameObject source)
    {
        PlayerAnimEvents.Fire(AvatarAction.Eat);
        Busy = true;
        int held = LayerMask.NameToLayer("HeldItem");
        GameObject b = Instantiate(source, cam.transform);
        b.SetActive(true);
        b.name = "BiscuitInHand";
        foreach (Component c in b.GetComponentsInChildren<Component>(true))
            if (c is Collider || c is Rigidbody || c is BiscuitPickup) Destroy(c);
        foreach (Transform t in b.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = held >= 0 ? held : 0;
        b.transform.localScale = Vector3.one * 0.6f; // camera tay cầm có near clip 0.3 m -> đặt xa hơn, to hơn cho cùng cỡ nhìn
        b.transform.localRotation = Quaternion.Euler(-12f, 0f, 10f); // mặt bánh (-Z) quay về phía mắt

        Vector3 low = new Vector3(0.1f, -0.85f, 1.0f), up = new Vector3(0f, -0.22f, 0.85f), mouth = new Vector3(0f, -0.14f, 0.66f);
        yield return Move(b.transform, low, up, 0.35f);

        string[][] bites = { new[] { "Head" }, new[] { "ArmL", "ArmR" }, new[] { "Torso", "LegL", "LegR" } };
        foreach (string[] bite in bites)
        {
            yield return Move(b.transform, up, mouth, 0.12f);
            foreach (string part in bite)
            {
                Transform p = b.transform.Find(part);
                if (p != null) p.gameObject.SetActive(false);
            }
            AudioLibrary.PlayAt("Player/Eat", cam.transform.position, 0.8f, 6f, ProceduralAudio.Knock, 0.15f, 0f);
            NetSfx.Others("Player/Eat", "Knock", cam.transform.position, 0.8f, 6f, 0.15f); // đồng đội nghe tiếng nhai ở chỗ mình
            Crumbs(cam.transform.position + cam.transform.forward * 0.45f - Vector3.up * 0.12f);
            yield return Move(b.transform, mouth, up, 0.18f);
            yield return new WaitForSeconds(0.28f);
        }
        Destroy(b);

        if (eater != null && !eater.IsDead)
        {
            eater.Heal(BiscuitPickup.HealAmount);
            ScreenOverlay.Instance?.Toast($"+{BiscuitPickup.HealAmount:0} HP - tastes like a coworker...", 3f);
        }
        Busy = false;
        Destroy(this);
    }

    private void OnDestroy() => Busy = false;

    private static IEnumerator Move(Transform t, Vector3 from, Vector3 to, float time)
    {
        for (float k = 0f; k < 1f; k += Time.deltaTime / time)
        {
            if (t == null) yield break;
            float e = 1f - (1f - k) * (1f - k);
            t.localPosition = Vector3.LerpUnclamped(from, to, e);
            yield return null;
        }
        if (t != null) t.localPosition = to;
    }

    /// <summary>Vụn bánh rơi lả tả trước mặt.</summary>
    private static void Crumbs(Vector3 at)
    {
        Material m = null;
        for (int i = 0; i < 7; i++)
        {
            GameObject c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = "Crumb";
            c.layer = LayerMask.NameToLayer("Debris") >= 0 ? LayerMask.NameToLayer("Debris") : 0;
            c.transform.position = at + Random.insideUnitSphere * 0.05f;
            c.transform.localScale = Vector3.one * Random.Range(0.008f, 0.02f);
            c.transform.rotation = Random.rotation;
            Renderer r = c.GetComponent<Renderer>();
            if (m == null)
            {
                m = new Material(r.sharedMaterial);
                m.SetColor("_BaseColor", new Color(0.62f, 0.38f, 0.16f));
            }
            r.sharedMaterial = m;
            var rb = c.AddComponent<Rigidbody>();
            rb.mass = 0.01f;
            rb.linearVelocity = Random.insideUnitSphere * 0.6f + Vector3.down * 0.4f;
            Destroy(c, 2.5f);
        }
    }
}
