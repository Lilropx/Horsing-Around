using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Nhà sinh tự động có rất nhiều đèn điểm; cho tất cả đổ bóng thì vượt shadow atlas của URP
/// (giật, log cảnh báo liên tục). Script này chỉ bật bóng đổ cho maxShadowLights đèn
/// đang bật gần camera nhất, còn lại tắt bóng. Gắn cùng PowerSystem.
/// </summary>
public class ShadowBudget : MonoBehaviour
{
    [SerializeField, Min(0)] private int maxShadowLights = 4;
    [SerializeField] private LightShadows shadowType = LightShadows.Soft;
    [SerializeField] private float updateInterval = 0.25f;

    private readonly List<Light> sorted = new List<Light>();
    private float timer;
    private Camera cam;

    private void Update()
    {
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = updateInterval;

        PowerSystem power = PowerSystem.Instance;
        if (power == null) return;

        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        Vector3 eye = cam.transform.position;

        sorted.Clear();
        foreach (Light l in power.Lights)
        {
            if (l != null) sorted.Add(l);
        }
        sorted.Sort((a, b) =>
            (a.transform.position - eye).sqrMagnitude.CompareTo((b.transform.position - eye).sqrMagnitude));

        int budget = maxShadowLights;
        foreach (Light l in sorted)
        {
            bool cast = budget > 0 && l.enabled;
            if (cast) budget--;
            LightShadows want = cast ? shadowType : LightShadows.None;
            if (l.shadows != want) l.shadows = want;
        }
    }
}
