using UnityEngine;

/// <summary>
/// Mảng tường bong tróc / bị vẽ bậy. Cầm con lăn ("paint_roller", không bị tiêu hao), nhìn vào tường, [E] lăn 1 lượt.
/// Đủ số lượt thì tường sạch như mới; vết vẽ bậy mờ dần theo từng lượt.
/// </summary>
public class PaintPatch : ChoreTask
{
    public const string RollerId = "paint_roller";

    [SerializeField] private Renderer patch;
    [SerializeField] private Renderer[] graffiti;
    [SerializeField] private Color fresh = new Color(0.82f, 0.8f, 0.74f);
    [SerializeField] private int strokes = 6;

    private Color start;
    private MaterialPropertyBlock mpb;

    public override int Steps => strokes;

    protected override void Start()
    {
        base.Start();
        if (patch != null && patch.sharedMaterial != null) start = patch.sharedMaterial.GetColor("_BaseColor");
        TaskTell.Add(gameObject, TaskTell.Kind.Flakes, () => !IsDone, new Bounds(Vector3.zero, new Vector3(1.0f, 0.75f, 0.01f))); // vảy sơn rơi
    }

    public override string OnLook()
    {
        if (IsDone) return string.Empty;
        int pct = Mathf.RoundToInt(100f * State / Steps);
        return HeldItem(RollerId) != null ? $"[E] Roll on paint ({pct}%)" : "Peeling wall - needs a PAINT ROLLER";
    }

    protected override void Interact()
    {
        if (IsDone) return;
        if (HeldItem(RollerId) == null)
        {
            ScreenOverlay.Instance?.Toast("You need to hold a paint roller (entrance hall)", 2.5f);
            return;
        }
        Advance(); // con lăn không bị tiêu hao
    }

    protected override void OnStep(int state)
    {
        float t = (float)state / Steps;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        if (patch != null)
        {
            patch.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", Color.Lerp(start, fresh, t));
            patch.SetPropertyBlock(mpb);
        }
        if (graffiti != null)
            foreach (Renderer g in graffiti)
                if (g != null) g.enabled = t < 0.5f;
        AudioLibrary.PlayAt("Chores/Paint", transform.position, 0.5f, 6f, ProceduralAudio.Footstep, 0.2f);
    }

    protected override void OnCompleted()
    {
        gameObject.layer = 0; // hết tương tác
        ScreenOverlay.Instance?.Toast("Fresh coat of paint!", 2f);
    }
}
