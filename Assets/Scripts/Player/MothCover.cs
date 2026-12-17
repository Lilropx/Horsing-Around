using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Bướm Đèn bám mặt (máy của chính người bị bám). Bật / tắt qua MothCover.Set (host gọi qua PlayerTarget.SetMoths).
///  - Che dần 35% -> 75% màn hình bằng bướm vỗ cánh, tiếng vo ve; vẫn đi lại được nhưng gần như mù.
///  - Bấm [E] 5 lần để tự phủi (tương tác đồ vật bị khoá lúc này). Online: đồng đội nhìn vào mình bấm [E] là gỡ giùm.
///  - Phủi xong -> báo host (LampMoth.BrushOff), bướm bay đi.
/// </summary>
[DisallowMultipleComponent]
public class MothCover : MonoBehaviour
{
    private const int PressesToBrush = 5;
    private const float PressWindow = 3f;

    private Canvas canvas;
    private readonly List<RectTransform> moths = new List<RectTransform>();
    private readonly List<Vector2> anchors = new List<Vector2>();
    private AudioSource buzz;
    private float since, lastPress;
    private int presses;
    private bool on, sentBrush;
    private PlayerInteract interact;
    private bool interactWasEnabled;

    public bool On => on;
    public float Coverage { get; private set; }

    public static void Set(GameObject player, bool value)
    {
        if (player == null) return;
        MothCover c = player.GetComponent<MothCover>();
        if (c == null) { if (!value) return; c = player.AddComponent<MothCover>(); }
        c.SetOn(value);
    }

    private void SetOn(bool value)
    {
        if (on == value) return;
        on = value;
        EnsureUi();
        canvas.enabled = on;
        presses = 0;
        sentBrush = false;
        since = 0f;
        if (on) { if (!buzz.isPlaying) buzz.Play(); }
        else buzz.Stop();

        if (interact == null) interact = GetComponent<PlayerInteract>();
        if (interact != null)
        {
            if (on) { interactWasEnabled = interact.enabled; interact.enabled = false; } // bấm E là phủi bướm, không tương tác đồ
            else if (interactWasEnabled) interact.enabled = true;
        }
        if (NetPlayerAvatar.Local != null) NetPlayerAvatar.Local.SetMothsFlag(on);
        ScreenOverlay.Instance.SetHint(on ? "MOTHS ON YOUR FACE!  Mash [E] to brush them off" : null);
    }

    private void Update()
    {
        if (!on) return;
        float dt = Time.deltaTime;
        since += dt;
        Coverage = Mathf.Lerp(0.35f, 0.75f, Mathf.Clamp01(since / 6f));

        // Vỗ cánh + bò lổm ngổm
        for (int i = 0; i < moths.Count; i++)
        {
            bool show = i < Mathf.RoundToInt(moths.Count * Coverage);
            moths[i].gameObject.SetActive(show);
            if (!show) continue;
            float flap = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(Time.time * (18f + i % 5) + i));
            moths[i].localScale = new Vector3(flap, 1f, 1f);
            moths[i].anchoredPosition = anchors[i] + new Vector2(Mathf.PerlinNoise(i, Time.time * 0.8f) - 0.5f, Mathf.PerlinNoise(Time.time * 0.8f, i) - 0.5f) * 40f;
        }
        buzz.volume = 0.25f + Coverage * 0.5f;

        // Tự phủi
        PlayerHealth h = GetComponent<PlayerHealth>();
        if (h != null && h.IsDead) { SetOn(false); return; }
        InputManager input = GetComponent<InputManager>();
        bool pressed = input != null && input.enabled && input.HasInput && input.onFoot.Interact.triggered && !ChatSystem.Typing;
        if (pressed)
        {
            if (Time.time - lastPress > PressWindow) presses = 0;
            lastPress = Time.time;
            presses++;
            NetSfx.Player("Player/Body/Hurt", transform.position + Vector3.up, 0.3f, 6f, 0.2f);
            ScreenOverlay.Instance.SetHint($"MOTHS ON YOUR FACE!  Mash [E] {presses}/{PressesToBrush}");
            if (presses >= PressesToBrush && !sentBrush) BrushOff();
        }
    }

    /// <summary>Báo host là đã phủi xong (host tắt lớp che bằng SetMoths(false)). Tự tắt luôn cho khỏi trễ mạng.</summary>
    private void BrushOff()
    {
        sentBrush = true;
        NetPlayerAvatar me = NetPlayerAvatar.Local;
        if (me != null) me.BrushMothsRpc();
        else LampMoth.BrushOff(PlayerTarget.LocalTarget != null ? PlayerTarget.LocalTarget.ClientId : 0UL);
        SetOn(false);
    }

    private void EnsureUi()
    {
        if (canvas != null) return;
        var go = new GameObject("MothCoverUI");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 38;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        var rng = new System.Random(1234);
        for (int i = 0; i < 26; i++)
        {
            var m = new GameObject("Moth" + i, typeof(RectTransform), typeof(Image));
            m.transform.SetParent(go.transform, false);
            var rt = (RectTransform)m.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            // Tập trung ở giữa màn hình (mặt), lan ra ngoài
            float ang = (float)rng.NextDouble() * Mathf.PI * 2f, rad = Mathf.Sqrt((float)rng.NextDouble()) * 620f;
            Vector2 a = new Vector2(Mathf.Cos(ang) * rad * 1.4f, Mathf.Sin(ang) * rad * 0.8f);
            rt.anchoredPosition = a;
            float s = 160f + (float)rng.NextDouble() * 220f;
            rt.sizeDelta = new Vector2(s, s * 0.7f);
            rt.localRotation = Quaternion.Euler(0f, 0f, (float)rng.NextDouble() * 360f);
            var img = m.GetComponent<Image>();
            img.sprite = ProceduralSprites.SoftCircle;
            float shade = 0.18f + (float)rng.NextDouble() * 0.15f;
            img.color = new Color(shade * 1.3f, shade * 1.05f, shade * 0.75f, 0.97f); // nâu xám như cánh bướm đêm
            img.raycastTarget = false;
            moths.Add(rt);
            anchors.Add(a);
        }
        canvas.enabled = false;

        buzz = gameObject.AddComponent<AudioSource>();
        buzz.clip = AudioLibrary.Pick("Monsters/LampMoth/Flutter", () => ProceduralAudio.WingBuzz());
        buzz.loop = true;
        buzz.spatialBlend = 0f;
        buzz.playOnAwake = false;
    }
}

/// <summary>
/// (Máy khác) Gỡ bướm giùm đồng đội: nhìn vào người đang bị bướm bám, bấm [E]. NetPlayerAvatar tự gắn lên capsule người khác.
/// Collider chỉ bật khi người đó đang bị bám.
/// </summary>
public class MothBrushTarget : Interactable
{
    private NetPlayerAvatar avatar;
    private Collider col;

    public static void Ensure(NetPlayerAvatar a)
    {
        if (a == null || a.IsOwner || a.GetComponentInChildren<MothBrushTarget>() != null) return;
        var go = new GameObject("MothBrushTarget");
        go.transform.SetParent(a.transform, false);
        go.transform.localPosition = Vector3.up * 0.9f;
        int layer = LayerMask.NameToLayer("Interactable");
        if (layer >= 0) go.layer = layer;
        var c = go.AddComponent<SphereCollider>();
        c.isTrigger = true;
        c.radius = 0.45f;
        c.enabled = false;
        var t = go.AddComponent<MothBrushTarget>();
        t.avatar = a;
        t.col = c;
    }

    private void Update()
    {
        bool want = avatar != null && avatar.MothsOn && !avatar.IsDead;
        if (col != null && col.enabled != want) col.enabled = want;
    }

    public override string OnLook() => avatar != null && avatar.MothsOn ? "Brush the moths off " + avatar.PlayerName : string.Empty;

    protected override void Interact()
    {
        if (avatar != null && avatar.MothsOn && avatar.IsSpawned) avatar.BrushMothsRpc();
    }
}
