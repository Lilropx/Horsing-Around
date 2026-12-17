using System.Collections.Generic;
using UnityEngine;

/// <summary>Hình bầy bướm (chỉ hiển thị): các con bướm bay vòng quanh tâm, vỗ cánh; bám mặt thì túm sát lại ở tầm đầu.</summary>
public class LampMothVisual : MonoBehaviour, IProxyVisual
{
    private Transform[] moths;
    private float[] seed;

    private void Start()
    {
        var list = new List<Transform>();
        foreach (Transform c in transform) if (c.name.StartsWith("Moth")) list.Add(c);
        moths = list.ToArray();
        seed = new float[moths.Length];
        for (int i = 0; i < moths.Length; i++) seed[i] = i * 2.31f;
    }

    private void Update()
    {
        if (moths == null) return;
        int pose = ProxyVisualState.Pose(this); // 0 lượn, 1 bị hút, 2 bám mặt, 3 bỏ chạy
        float t = Time.time;
        float radius = pose == 2 ? 0.28f : pose == 1 ? 0.6f : 0.9f;
        float height = pose == 2 ? 1.45f : 1.3f;
        float speed = pose == 0 ? 1.2f : 3.2f;
        for (int i = 0; i < moths.Length; i++)
        {
            if (moths[i] == null) continue;
            float a = t * speed + seed[i];
            Vector3 p = new Vector3(Mathf.Cos(a) * radius, height + Mathf.Sin(a * 1.7f) * 0.25f, Mathf.Sin(a * 1.3f) * radius);
            moths[i].localPosition = p;
            Vector3 vel = new Vector3(-Mathf.Sin(a), Mathf.Cos(a * 1.7f) * 0.4f, Mathf.Cos(a * 1.3f));
            if (vel.sqrMagnitude > 0.001f) moths[i].localRotation = Quaternion.LookRotation(vel);
            float flap = 0.25f + 0.75f * Mathf.Abs(Mathf.Sin(t * 28f + seed[i]));
            moths[i].localScale = new Vector3(flap, 1f, 1f) * 0.16f;
        }
    }
}
