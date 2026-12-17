using UnityEngine;

/// <summary>
/// Hình tấm phủ (chỉ hiển thị): thở phập phồng khi nằm im, dựng cao + run khi lộ, quấn sát khi đang tóm; hơi lạnh bốc lên.
/// Tóm / lộ (pose != 0): vải xé ra cái miệng răng cưa (AngryForm) và thò hai cánh tay gầy nhiều đốt.
/// </summary>
public class SheetLurkerVisual : MonoBehaviour, IProxyVisual
{
    private Transform sheet, handL, handR, angry;
    private Vector3 baseScale;
    private float rise;

    private void Start()
    {
        sheet = transform.Find("Model/Sheet");
        handL = transform.Find("Model/HandL");
        handR = transform.Find("Model/HandR");
        angry = transform.Find("Model/Sheet/AngryForm");
        if (sheet != null) baseScale = sheet.localScale;
    }

    private void Update()
    {
        if (sheet == null) return;
        int pose = ProxyVisualState.Pose(this);
        float t = Time.time;
        rise = Mathf.MoveTowards(rise, pose == 0 ? 0f : 1f, Time.deltaTime * 3f);
        float breath = 1f + Mathf.Sin(t * 1.6f) * 0.035f;
        float shiver = pose == 1 ? Mathf.Sin(t * 37f) * 0.02f : 0f;
        sheet.localScale = new Vector3(baseScale.x * (breath + shiver), baseScale.y * Mathf.Lerp(1f, 1.55f, rise), baseScale.z * breath);
        bool exposed = pose != 0;
        if (handL != null && handL.gameObject.activeSelf != exposed) handL.gameObject.SetActive(exposed);
        if (handR != null && handR.gameObject.activeSelf != exposed) handR.gameObject.SetActive(exposed);
        if (angry != null && angry.gameObject.activeSelf != exposed) angry.gameObject.SetActive(exposed);
    }
}

