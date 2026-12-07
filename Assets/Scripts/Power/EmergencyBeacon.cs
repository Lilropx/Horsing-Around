using UnityEngine;

/// <summary>
/// Đèn khẩn cấp (chạy pin riêng, KHÔNG thuộc PowerSystem): nhấp nháy để người chơi tìm ra phòng cầu dao.
/// Sáng mạnh khi nhà cần reset cầu dao, dịu lại khi điện ổn.
/// RoomModule không gom đèn có component này vào danh sách đèn phòng.
/// </summary>
[RequireComponent(typeof(Light))]
public class EmergencyBeacon : MonoBehaviour
{
    [SerializeField] private float alarmIntensity = 3f;
    [SerializeField] private float calmIntensity = 0.6f;
    [SerializeField] private float pulseSpeed = 2.2f;
    [SerializeField] private Renderer lampRenderer;
    [SerializeField] private Color lampColor = new Color(1f, 0.25f, 0.1f);

    private Light lightComp;
    private MaterialPropertyBlock mpb;
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        lightComp = GetComponent<Light>();
        mpb = new MaterialPropertyBlock();
    }

    private void Update()
    {
        PowerSystem p = PowerSystem.Instance;
        bool alarm = p == null || p.NeedsReset;

        float pulse = alarm ? 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(Time.time * pulseSpeed)) : 1f;
        float k = (alarm ? alarmIntensity : calmIntensity) * pulse;
        lightComp.intensity = k;

        if (lampRenderer != null)
        {
            if (mpb == null) mpb = new MaterialPropertyBlock(); // mất khi script được biên dịch lại lúc đang Play
            lampRenderer.GetPropertyBlock(mpb);
            mpb.SetColor(EmissionId, lampColor * (0.5f + k));
            lampRenderer.SetPropertyBlock(mpb);
        }
    }
}
