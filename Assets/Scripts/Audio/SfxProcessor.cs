using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "Sơ chế" file SFX người dùng thả vào Resources/Audio (thường cắt từ video: có khoảng lặng dài, nhiều tiếng
/// trong 1 file, âm lượng lung tung) cho khớp với cách game dùng từng thư mục:
///  - Trim : cắt khoảng lặng đầu / cuối, giới hạn độ dài, fade out.
///  - Slice: tách 1 file thành nhiều tiếng riêng lẻ (vd. 1 đoạn đi bộ -> từng bước chân; 3 tiếng bóng vỡ -> 3 clip).
///            AudioLibrary.Pick bốc ngẫu nhiên giữa các lát -> mỗi lần nghe một tiếng khác.
///  - Loop : cắt lặng rồi trộn chéo (crossfade) đuôi vào đầu -> lặp không bị "khựng".
/// Tất cả được chuẩn hoá âm lượng; âm 1 lần được trộn về MONO (âm 3D định vị chuẩn hơn).
/// Clip gốc không bị sửa. Kết quả được cache theo clip (file giống nhau ở nhiều thư mục chỉ xử lý 1 lần).
/// Yêu cầu: clip import dạng Decompress On Load (AudioImportSettings tự đặt) để đọc được dữ liệu mẫu.
/// </summary>
public static class SfxProcessor
{
    public enum Mode { Trim, Slice, Loop }

    public struct Profile
    {
        public Mode mode;
        public float mergeGap;    // Slice: 2 tiếng cách nhau ít hơn thế này thì gộp làm một
        public float minLen;      // Slice: lát ngắn hơn thì bỏ
        public float maxLen;      // độ dài tối đa của 1 clip (0 = không giới hạn)
        public float minPeakRel;  // Slice: lát nhỏ hơn tỉ lệ này so với tiếng to nhất thì bỏ (tiếng vọng, tạp âm)
        public float loopFade;    // Loop: thời lượng trộn chéo
        public float targetPeak;  // âm 1 lần: đỉnh sau chuẩn hoá
        public float targetRms;   // Loop: độ to trung bình sau chuẩn hoá
        public bool keepStereo;   // Loop nền 2D giữ stereo
        public float fadeOut;     // fade cuối clip
    }

    private static Profile Trim(float maxLen = 0f, float peak = 0.9f, float fadeOut = 0.05f) =>
        new Profile { mode = Mode.Trim, maxLen = maxLen, targetPeak = peak, fadeOut = fadeOut };

    private static Profile Slice(float gap, float minLen, float maxLen, float minPeak = 0.3f, float peak = 0.9f) =>
        new Profile { mode = Mode.Slice, mergeGap = gap, minLen = minLen, maxLen = maxLen, minPeakRel = minPeak, targetPeak = peak, fadeOut = 0.04f };

    private static Profile Loop(float fade, float rms, bool stereo = false) =>
        new Profile { mode = Mode.Loop, loopFade = fade, targetRms = rms, keepStereo = stereo, targetPeak = 0.95f };

    /// <summary>Cách xử lý theo thư mục (khớp với chỗ game dùng thư mục đó).</summary>
    public static Profile For(string folder)
    {
        if (folder.StartsWith("Ambience/Loops")) return Loop(1.5f, 0.08f, stereo: true);   // nền lặp 2D
        if (folder.StartsWith("Ambience/Footsteps")) return Slice(0.06f, 0.06f, 0.45f, 0.3f); // 1 bước / clip
        if (folder.StartsWith("Ambience/Creaks")) return Slice(0.3f, 0.25f, 3f, 0.3f);
        if (folder.StartsWith("Ambience/Knocks")) return Slice(0.45f, 0.1f, 2.5f, 0.3f);    // 1 tràng gõ / clip
        if (folder.StartsWith("Ambience/Whispers")) return Slice(0.45f, 0.35f, 4f, 0.25f, 0.8f); // 1 câu thì thầm
        if (folder.StartsWith("Ambience/Rooms")) return Slice(0.35f, 0.05f, 4f, 0.25f, 0.8f);
        if (folder.StartsWith("Doors/Creak")) return Loop(0.25f, 0.2f);                    // lặp khi kéo cửa
        if (folder.StartsWith("Doors/Slam")) return Trim(2.5f, 0.95f, 0.3f);
        if (folder.StartsWith("Doors/Locked")) return Slice(0.2f, 0.3f, 2.2f, 0.3f);        // 1 lần lắc cửa
        if (folder.StartsWith("Lights/Buzz")) return Loop(0.3f, 0.12f);
        if (folder.StartsWith("Lights/Pop")) return Slice(0.5f, 0.1f, 2.5f, 0.2f, 0.95f);   // 1 tiếng vỡ
        if (folder.StartsWith("Hallucinations")) return Trim(7f, 0.9f, 0.6f);
        if (folder.EndsWith("/Rumble")) return Loop(0.5f, 0.15f);
        if (folder.StartsWith("Monsters") && folder.EndsWith("/Hum")) return Loop(0.5f, 0.15f);              // tiếng ư ử lặp của thợ mù
        if (folder.StartsWith("Monsters") && folder.EndsWith("/Footsteps")) return Slice(0.06f, 0.06f, 0.6f, 0.3f); // 1 bước / clip
        if (folder.StartsWith("Monsters")) return Trim(5f, 0.85f, 0.4f);

        // Người chơi: tiếng ngắn lặp đi lặp lại -> tách từng tiếng; tiếng dài (lắp kính, có điện...) -> chỉ cắt lặng
        if (folder.StartsWith("Player/Footsteps")) return Slice(0.06f, 0.06f, 0.45f, 0.3f);
        if (folder == PlayerSfx.Mop) return Trim(0.6f, 0.85f, 0.08f); // đã cắt sẵn từng nhát chà ~0.45 s: giữ nguyên cho liền tiếng (phát ~3 lần / giây)
        if (folder == PlayerSfx.Nail || folder == PlayerSfx.HammerHit || folder == PlayerSfx.BoardHit ||
            folder == PlayerSfx.WallHit || folder == PlayerSfx.HammerSwing || folder == PlayerSfx.Throw ||
            folder == PlayerSfx.Land || folder == PlayerSfx.Drop || folder == PlayerSfx.Pickup ||
            folder == PlayerSfx.LightSwitch || folder == PlayerSfx.Flashlight || folder == PlayerSfx.SwitchSlot ||
            folder == PlayerSfx.Jump || folder == PlayerSfx.Hurt || folder == PlayerSfx.Bonk)
            return Slice(0.15f, 0.04f, 1.2f, 0.3f);
        if (folder.StartsWith("Player/")) return Trim(3f, 0.9f, 0.25f);
        return Trim();
    }

    private static readonly Dictionary<string, AudioClip[]> Done = new Dictionary<string, AudioClip[]>();

    /// <summary>Xử lý 1 clip gốc theo thư mục. Lỗi / không đọc được dữ liệu thì trả lại clip gốc.</summary>
    public static AudioClip[] Process(string folder, AudioClip src)
    {
        Profile pf = For(folder);
        string key = src.name + "|" + src.samples + "|" + src.channels + "|" + folder.Split('/')[0] + "|" + pf.mode + pf.maxLen + pf.mergeGap;
        if (Done.TryGetValue(key, out AudioClip[] cached)) return cached;

        AudioClip[] result;
        try { result = Run(src, pf); }
        catch (System.Exception e)
        {
            Debug.LogWarning($"[SfxProcessor] Không xử lý được '{src.name}' ({folder}): {e.Message}. Dùng nguyên bản.");
            result = null;
        }
        if (result == null) result = new[] { src }; // lỗi -> dùng nguyên bản (mảng rỗng = cố ý bỏ qua)
        Done[key] = result;
        return result;
    }

    public static void ClearCache() => Done.Clear();

    // ================================================================ Lõi

    private static AudioClip[] Run(AudioClip src, Profile pf)
    {
        if (src.loadState != AudioDataLoadState.Loaded) src.LoadAudioData();
        int ch = src.channels, sr = src.frequency, frames = src.samples;
        var raw = new float[frames * ch];
        if (!src.GetData(raw, 0)) return null;

        // Âm 1 lần -> mono; loop nền giữ nguyên kênh
        bool stereo = pf.mode == Mode.Loop && pf.keepStereo && ch > 1;
        int outCh = stereo ? ch : 1;
        float[] data;
        if (outCh == ch) data = raw;
        else
        {
            data = new float[frames];
            for (int f = 0; f < frames; f++)
            {
                float s = 0f;
                for (int c = 0; c < ch; c++) s += raw[f * ch + c];
                data[f] = s / ch;
            }
        }

        // Đường bao RMS cửa sổ 10ms
        int win = Mathf.Max(1, sr / 100);
        int nWin = frames / win;
        if (nWin < 3) return null;
        var env = new float[nWin];
        for (int w = 0; w < nWin; w++)
        {
            double acc = 0;
            int a = w * win * outCh, b = (w + 1) * win * outCh;
            for (int i = a; i < b; i++) acc += data[i] * data[i];
            env[w] = Mathf.Sqrt((float)(acc / (b - a)));
        }
        var sorted = (float[])env.Clone();
        System.Array.Sort(sorted);
        float floor = sorted[nWin / 10], top = sorted[nWin - 1];
        if (top <= 1e-6f) return null; // file câm
        float Thr(float k) => floor + (top - floor) * k;

        var parts = new List<(int start, int end)>(); // theo cửa sổ
        switch (pf.mode)
        {
            case Mode.Slice:
                // Tiếng nền đều đều (ù phòng, mưa...) không tách được thành tiếng riêng: đặt nhầm thư mục tiếng 1 lần
                if (IsContinuousBed(env, sorted, sr, frames))
                {
                    Debug.LogWarning($"[SfxProcessor] '{src.name}' là tiếng nền liên tục, không hợp với thư mục tiếng phát 1 lần -> bỏ qua. " +
                                     "Hãy chuyển nó sang Ambience/Loops/<Phòng>.");
                    return new AudioClip[0];
                }
                FindSlices(env, Thr, pf, parts);
                if (parts.Count == 0) goto case Mode.Trim;
                break;
            case Mode.Trim:
            case Mode.Loop:
            {
                int s = 0, e = nWin - 1;
                float k = pf.mode == Mode.Loop ? 0.03f : 0.08f;
                while (s < nWin - 1 && env[s] < Thr(k)) s++;
                while (e > s && env[e] < Thr(k * 0.5f)) e--;
                s = Mathf.Max(0, s - 2);
                e = Mathf.Min(nWin - 1, e + (pf.mode == Mode.Loop ? 0 : 15));
                if (pf.maxLen > 0f) e = Mathf.Min(e, s + Mathf.RoundToInt(pf.maxLen * 100f));
                parts.Clear();
                parts.Add((s, e));
                break;
            }
        }

        var clips = new List<AudioClip>();
        for (int p = 0; p < parts.Count; p++)
        {
            int f0 = parts[p].start * win, f1 = Mathf.Min(frames, (parts[p].end + 1) * win);
            int len = f1 - f0;
            if (len < win * 3) continue;
            var seg = new float[len * outCh];
            System.Array.Copy(data, f0 * outCh, seg, 0, seg.Length);

            if (pf.mode == Mode.Loop) seg = CrossfadeLoop(seg, outCh, Mathf.RoundToInt(pf.loopFade * sr));
            Normalize(seg, pf);
            if (pf.mode != Mode.Loop)
                Fade(seg, outCh, Mathf.RoundToInt(0.004f * sr), Mathf.RoundToInt(pf.fadeOut * sr));

            AudioClip clip = AudioClip.Create(src.name + (parts.Count > 1 ? "_" + (p + 1) : "") + "_sfx",
                seg.Length / outCh, outCh, sr, false);
            clip.SetData(seg, 0);
            clips.Add(clip);
        }
        return clips.Count > 0 ? clips.ToArray() : null;
    }

    /// <summary>File dài, gần như lúc nào cũng có tiếng và độ to ít dao động -> tiếng nền, không phải các tiếng rời.</summary>
    private static bool IsContinuousBed(float[] env, float[] sorted, int sr, int frames)
    {
        if (frames / (float)sr < 8f) return false;
        int n = sorted.Length;
        float median = sorted[n / 2], high = sorted[n * 95 / 100];
        return median > 0f && high / median < 2.5f;
    }

    private static void FindSlices(float[] env, System.Func<float, float> thr, Profile pf, List<(int, int)> parts)
    {
        int n = env.Length;
        float on = thr(0.22f), tail = thr(0.05f);
        int gap = Mathf.Max(1, Mathf.RoundToInt(pf.mergeGap * 100f));

        // Các đoạn vượt ngưỡng, gộp đoạn sát nhau
        var runs = new List<(int s, int e)>();
        for (int i = 0; i < n; i++)
        {
            if (env[i] < on) continue;
            int s = i;
            while (i < n && env[i] >= on) i++;
            int e = i - 1;
            if (runs.Count > 0 && s - runs[runs.Count - 1].e <= gap) runs[runs.Count - 1] = (runs[runs.Count - 1].s, e);
            else runs.Add((s, e));
        }

        float best = 0f;
        var peaks = new float[runs.Count];
        for (int r = 0; r < runs.Count; r++)
        {
            for (int i = runs[r].s; i <= runs[r].e; i++) peaks[r] = Mathf.Max(peaks[r], env[i]);
            best = Mathf.Max(best, peaks[r]);
        }

        int maxW = pf.maxLen > 0f ? Mathf.RoundToInt(pf.maxLen * 100f) : int.MaxValue;
        for (int r = 0; r < runs.Count; r++)
        {
            if (peaks[r] < best * pf.minPeakRel) continue;
            int s = Mathf.Max(0, runs[r].s - 2);
            int limit = r + 1 < runs.Count ? runs[r + 1].s - 2 : n - 1;
            int e = runs[r].e;
            while (e < limit && env[e + 1] >= tail) e++; // giữ phần ngân / vọng
            e = Mathf.Min(e + 3, limit);
            e = Mathf.Min(e, s + maxW);
            if ((e - s + 1) / 100f < pf.minLen) continue;
            parts.Add((s, e));
        }
    }

    /// <summary>Trộn đuôi vào đầu (equal power) -> điểm nối của vòng lặp liền mạch.</summary>
    private static float[] CrossfadeLoop(float[] seg, int ch, int fadeFrames)
    {
        int frames = seg.Length / ch;
        int x = Mathf.Clamp(fadeFrames, 0, frames / 3);
        if (x < 16) return seg;
        int outFrames = frames - x;
        var o = new float[outFrames * ch];
        System.Array.Copy(seg, 0, o, 0, o.Length);
        for (int f = 0; f < x; f++)
        {
            float t = (float)f / x;
            float gin = Mathf.Sin(t * Mathf.PI * 0.5f), gout = Mathf.Cos(t * Mathf.PI * 0.5f);
            for (int c = 0; c < ch; c++)
                o[f * ch + c] = seg[f * ch + c] * gin + seg[(outFrames + f) * ch + c] * gout;
        }
        return o;
    }

    private static void Normalize(float[] seg, Profile pf)
    {
        float peak = 0f;
        double acc = 0;
        foreach (float v in seg) { peak = Mathf.Max(peak, Mathf.Abs(v)); acc += v * v; }
        if (peak <= 1e-6f) return;
        float rms = Mathf.Sqrt((float)(acc / seg.Length));
        float gain = pf.mode == Mode.Loop && pf.targetRms > 0f ? pf.targetRms / Mathf.Max(rms, 1e-6f) : pf.targetPeak / peak;
        gain = Mathf.Min(gain, pf.targetPeak / peak, 40f); // không vỡ tiếng, không khuếch đại tạp âm quá đà
        for (int i = 0; i < seg.Length; i++) seg[i] *= gain;
    }

    private static void Fade(float[] seg, int ch, int inFrames, int outFrames)
    {
        int frames = seg.Length / ch;
        inFrames = Mathf.Min(inFrames, frames / 4);
        outFrames = Mathf.Min(outFrames, frames / 2);
        for (int f = 0; f < inFrames; f++)
            for (int c = 0; c < ch; c++) seg[f * ch + c] *= (float)f / inFrames;
        for (int f = 0; f < outFrames; f++)
        {
            float g = (float)f / outFrames;
            int idx = (frames - 1 - f) * ch;
            for (int c = 0; c < ch; c++) seg[idx + c] *= g * g;
        }
    }
}
