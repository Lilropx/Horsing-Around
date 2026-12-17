using UnityEngine;

/// <summary>
/// Giọng "ngựa líu lo" cho chat (kiểu Animal Crossing): không đọc chữ mà phát âm tiết vô nghĩa theo nhịp câu.
///  - Mỗi âm tiết lấy một nguyên âm trong chữ (a/e/i/o/u, kể cả có dấu tiếng Việt) -> formant khác nhau.
///  - Cao độ gốc riêng từng người (seed), ngữ điệu: câu hỏi lên giọng cuối, câu cảm thán to + hí ngắn ở cuối.
///  - Nguồn âm: xung răng cưa + 2 bộ lọc cộng hưởng (formant) + rung nhẹ.
/// Giống nhau trên mọi máy với cùng chữ + seed (không cần gửi âm thanh qua mạng).
/// </summary>
public static class BabbleVoice
{
    private const int Rate = 22050;

    /// <summary>Cao độ gốc (Hz) của người chơi này: 150..260.</summary>
    public static float BasePitch(int seed) => 150f + Mathf.Abs(seed % 1000) / 1000f * 110f;

    public static AudioClip Make(string text, int seed)
    {
        text = string.IsNullOrEmpty(text) ? "..." : text.Trim();
        var rng = new System.Random(seed ^ text.GetHashCode());
        float basePitch = BasePitch(seed);
        bool question = text.EndsWith("?");
        bool exclaim = text.EndsWith("!") || IsShouting(text);

        // Âm tiết: ~1 mỗi 2,6 chữ cái, tối đa 34
        string vowels = VowelsOf(text);
        int syllables = Mathf.Clamp(Mathf.CeilToInt(LetterCount(text) / 2.6f), 1, 34);
        float sylLen = 0.085f, gapLen = 0.03f;
        float neigh = exclaim ? 0.45f : 0f;
        int total = Mathf.CeilToInt(Rate * (syllables * (sylLen + gapLen) + neigh + 0.05f));
        var data = new float[total];

        int pos = 0;
        float phase = 0f;
        var f1 = new Resonator();
        var f2 = new Resonator();
        for (int s = 0; s < syllables; s++)
        {
            char v = vowels.Length > 0 ? vowels[s % vowels.Length] : "aeiou"[rng.Next(5)];
            Formants(v, out float fa, out float fb);
            float t01 = syllables > 1 ? (float)s / (syllables - 1) : 0f;
            float contour = question ? Mathf.Lerp(0.95f, 1.35f, t01 * t01) : Mathf.Lerp(1.08f, 0.9f, t01);
            float pitch = basePitch * contour * (0.9f + (float)rng.NextDouble() * 0.22f);
            float len = sylLen * (0.75f + (float)rng.NextDouble() * 0.5f);
            int n = Mathf.Min(total - pos, Mathf.CeilToInt(len * Rate));
            float amp = exclaim ? 0.5f : 0.38f;
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                float env = Mathf.Min(1f, k * 12f) * Mathf.Min(1f, (1f - k) * 6f);
                float p = pitch * (1f + 0.04f * Mathf.Sin(2f * Mathf.PI * 6f * (pos + i) / Rate)) * (1f + (k - 0.5f) * 0.12f);
                phase += p / Rate;
                if (phase >= 1f) phase -= 1f;
                float src = (phase * 2f - 1f) * 0.6f + (phase < 0.3f ? 0.4f : -0.17f); // răng cưa + xung
                float y = f1.Process(src, fa, 9f) * 0.7f + f2.Process(src, fb, 12f) * 0.45f;
                data[pos + i] = Mathf.Clamp(y * env * amp, -0.95f, 0.95f);
            }
            pos += n + Mathf.CeilToInt(gapLen * Rate * (0.6f + (float)rng.NextDouble() * 0.8f));
            if (pos >= total) break;
        }

        // Câu cảm thán: hí ngắn (cao độ vút lên rồi rung xuống, nguyên âm "i" -> "e")
        if (exclaim && pos < total)
        {
            int n = Mathf.Min(total - pos, Mathf.CeilToInt(neigh * Rate));
            for (int i = 0; i < n; i++)
            {
                float k = (float)i / n;
                float p = basePitch * Mathf.Lerp(2.2f, 1.3f, k) * (1f + 0.12f * Mathf.Sin(2f * Mathf.PI * 22f * i / Rate));
                phase += p / Rate;
                if (phase >= 1f) phase -= 1f;
                float src = phase * 2f - 1f;
                Formants(k < 0.4f ? 'i' : 'e', out float fa, out float fb);
                float env = Mathf.Min(1f, k * 20f) * (1f - k);
                float y = f1.Process(src, fa, 10f) * 0.6f + f2.Process(src, fb, 14f) * 0.5f;
                data[pos + i] = Mathf.Clamp(y * env * 0.55f, -0.95f, 0.95f);
            }
        }

        var clip = AudioClip.Create("babble", total, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Có chữ tiếng Việt có dấu (giọng Windows tiếng Anh sẽ đọc sai) -> dùng giọng líu lo.</summary>
    public static bool HasVietnamese(string text)
    {
        foreach (char c in text)
            if ((c >= 'À' && c <= 'ɏ') || (c >= 'Ḁ' && c <= 'ỿ') || c == '̀' || c == '́' || c == '̃' || c == '̉' || c == '̣')
                return true;
        return false;
    }

    private static bool IsShouting(string t)
    {
        int up = 0, letters = 0;
        foreach (char c in t) if (char.IsLetter(c)) { letters++; if (char.IsUpper(c)) up++; }
        return letters >= 4 && up >= letters * 0.8f;
    }

    private static int LetterCount(string t)
    {
        int n = 0;
        foreach (char c in t) if (char.IsLetterOrDigit(c)) n++;
        return Mathf.Max(1, n);
    }

    private static string VowelsOf(string t)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in t.ToLowerInvariant())
        {
            char b = BaseVowel(c);
            if (b != '\0') sb.Append(b);
        }
        return sb.ToString();
    }

    /// <summary>Nguyên âm gốc (bỏ dấu tiếng Việt): 'ệ' -> 'e', 'ư' -> 'u'...</summary>
    private static char BaseVowel(char c)
    {
        string s = c.ToString().Normalize(System.Text.NormalizationForm.FormD);
        char b = s.Length > 0 ? s[0] : c;
        switch (b)
        {
            case 'a': case 'e': case 'i': case 'o': case 'u': case 'y': return b == 'y' ? 'i' : b;
            case 'ư': return 'u';
            case 'ơ': return 'o';
            case 'ă': case 'â': return 'a';
            case 'ê': return 'e';
            case 'ô': return 'o';
            default: return '\0';
        }
    }

    private static void Formants(char v, out float f1, out float f2)
    {
        switch (v)
        {
            case 'a': f1 = 800f; f2 = 1250f; break;
            case 'e': f1 = 520f; f2 = 1900f; break;
            case 'i': f1 = 330f; f2 = 2300f; break;
            case 'o': f1 = 520f; f2 = 920f; break;
            default: f1 = 360f; f2 = 850f; break; // u
        }
    }

    /// <summary>Bộ lọc cộng hưởng 2 cực (band-pass) đơn giản.</summary>
    private class Resonator
    {
        private float y1, y2;

        public float Process(float x, float freq, float q)
        {
            float w = 2f * Mathf.PI * freq / Rate;
            float r = Mathf.Exp(-w / (2f * q));
            float a1 = 2f * r * Mathf.Cos(w), a2 = -r * r;
            float y = (1f - r) * x + a1 * y1 + a2 * y2;
            y2 = y1;
            y1 = y;
            return y * 2.5f;
        }
    }
}
