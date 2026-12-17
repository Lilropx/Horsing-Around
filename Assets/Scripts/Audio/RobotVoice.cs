using UnityEngine;

/// <summary>
/// Biến giọng đọc thành giọng ROBOT kiểu R.E.P.O. (xử lý thẳng trên mẫu âm của clip, một lần mỗi câu, không tốn CPU lúc phát).
/// Chuỗi hiệu ứng:
///  1. Chuẩn hoá âm lượng.
///  2. Ring modulation (nhân với sóng sin 55..95 Hz) -> tiếng kim loại rung đặc trưng của robot.
///  3. Comb filter (trễ ~4 ms + phản hồi) -> cộng hưởng như nói trong hộp thiếc.
///  4. Giảm mẫu + giảm bit nhẹ -> rè số.
///  5. Méo mềm (tanh) + lọc dải 280 Hz..3,6 kHz -> loa nhỏ.
/// Cao độ nâng lên ở AudioSource (PitchFor) - mỗi người một giọng, giống nhau trên mọi máy (theo seed).
/// </summary>
public static class RobotVoice
{
    /// <summary>Nâng cao độ khi phát: 1.10..1.25 theo người chơi.</summary>
    public static float PitchFor(int seed) => 1.10f + Mathf.Abs(seed % 97) / 97f * 0.15f;

    public static AudioClip Apply(AudioClip clip, int seed, float strength = 1f)
    {
        if (clip == null) return null;
        int ch = clip.channels, rate = clip.frequency, n = clip.samples * ch;
        var x = new float[n];
        clip.GetData(x, 0);

        Normalize(x, 0.9f);

        float carrier = 55f + Mathf.Abs(seed % 41); // 55..95 Hz
        float ringMix = 0.55f * strength;
        int combDelay = Mathf.Max(1, Mathf.RoundToInt(rate * (0.0035f + Mathf.Abs(seed % 13) * 0.0001f))) * ch;
        float combFb = 0.42f * strength;
        int hold = rate >= 22050 ? 2 : 1;
        float levels = Mathf.Lerp(4096f, 96f, strength); // giảm bit
        var y = new float[n];

        // Lọc dải (1 cực mỗi bên, 2 tầng)
        float hpA = Mathf.Exp(-2f * Mathf.PI * 280f / rate);
        float lpA = Mathf.Exp(-2f * Mathf.PI * 3600f / rate);
        float hpPrevX = 0f, hpPrevY = 0f, hp2X = 0f, hp2Y = 0f, lp1 = 0f, lp2 = 0f, held = 0f;

        for (int i = 0; i < n; i++)
        {
            float t = (i / ch) / (float)rate;
            float s = x[i];

            // 2. Ring mod
            float ring = Mathf.Sin(2f * Mathf.PI * carrier * t);
            s = s * (1f - ringMix) + s * ring * ringMix * 1.6f;

            // 3. Comb filter
            float c = s + (i >= combDelay ? y[i - combDelay] * combFb : 0f);
            y[i] = c;

            // 4. Giảm mẫu + giảm bit
            if ((i / ch) % hold == 0) held = Mathf.Round(c * levels) / levels;
            s = held;

            // 5. Méo mềm + lọc dải
            s = (float)System.Math.Tanh(s * 1.8f) * 0.8f;
            float hp = hpA * (hpPrevY + s - hpPrevX); hpPrevX = s; hpPrevY = hp;
            float hp2 = hpA * (hp2Y + hp - hp2X); hp2X = hp; hp2Y = hp2;
            lp1 += (1f - lpA) * (hp2 - lp1);
            lp2 += (1f - lpA) * (lp1 - lp2);
            x[i] = lp2;
        }

        Normalize(x, 0.85f);
        var outClip = AudioClip.Create(clip.name + "_robot", clip.samples, ch, rate, false);
        outClip.SetData(x, 0);
        return outClip;
    }

    private static void Normalize(float[] d, float peak)
    {
        float m = 0f;
        for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
        if (m < 1e-4f) return;
        float g = peak / m;
        for (int i = 0; i < d.Length; i++) d[i] *= g;
    }
}
