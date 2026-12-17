using UnityEngine;

/// <summary>
/// Ván sàn lỏng: giẫm lên kêu cót két + phát tiếng động (quái nghe thấy). Đóng búa 3 lần (3 đinh) -> chắc lại, hết kêu.
/// Gốc: trigger (layer Ignore Raycast) bắt bước chân; con "Plank" có collider mỏng layer Hitable cho búa đập trúng.
/// </summary>
public class SqueakyBoard : ChoreTask, IDamageable
{
    [SerializeField] private Renderer board;
    private TaskTell tell;
    [SerializeField] private GameObject[] nailHeads;
    [SerializeField] private int hitsNeeded = 3;
    [SerializeField] private float noiseRadius = 9f;
    [SerializeField] private Color fixedColor = new Color(0.55f, 0.4f, 0.25f);

    private float nextCreak;
    private bool warned;

    public override int Steps => hitsNeeded;

    protected override void Start()
    {
        base.Start();
        if (nailHeads != null) foreach (GameObject n in nailHeads) if (n != null) n.SetActive(false);
        // Bụi bốc qua khe ván; dằm gỗ + đinh cong biến mất khi đã đóng đinh xong
        Transform splinters = transform.Find("Splinters") ?? (board != null ? board.transform.Find("Splinters") : null);
        Transform oldNail = transform.Find("OldNail");
        tell = TaskTell.Add(gameObject, TaskTell.Kind.Dust, () => !IsDone, new Bounds(new Vector3(0f, 0.03f, 0f), new Vector3(0.36f, 0.02f, 1.3f)),
            splinters != null ? splinters.gameObject : null, oldNail != null ? oldNail.gameObject : null);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (IsDone || Time.time < nextCreak || other.GetComponentInParent<PlayerMotor>() == null) return;
        nextCreak = Time.time + 0.8f;
        NetSfx.Shared("Chores/Creak", "Creak", transform.position, 0.9f, 14f, 0.15f);
        tell?.Burst(14); // giẫm lên: bụi phụt qua khe
        NoiseSystem.Emit(transform.position, noiseRadius, NoiseType.Impact, gameObject); // client: tự chuyển cho host
        if (!warned)
        {
            warned = true;
            ScreenOverlay.Instance?.Toast("*CREEEAK* - loose floorboard! Nail it down with a HAMMER", 2.5f);
        }
    }

    public void TakeDamage(float amount, Vector3 point, Vector3 direction)
    {
        if (IsDone) return;
        NetSfx.Player(PlayerSfx.HammerHit, point, 0.9f, 14f, 0.1f);
        Advance(); // online: host quyết (client nhận lại State qua Op.ChoreState)
    }

    protected override void OnStep(int state)
    {
        if (nailHeads != null && state - 1 < nailHeads.Length && nailHeads[state - 1] != null) nailHeads[state - 1].SetActive(true);
    }

    protected override void OnCompleted()
    {
        if (board != null)
        {
            board.transform.localRotation = Quaternion.identity; // hết vênh
            var mpb = new MaterialPropertyBlock();
            board.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", fixedColor);
            board.SetPropertyBlock(mpb);
        }
        ScreenOverlay.Instance?.Toast("Floorboard fixed - no more creaking", 2f);
    }
}
