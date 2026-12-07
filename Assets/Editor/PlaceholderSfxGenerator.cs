using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Sinh âm thanh TẠM (tổng hợp bằng code, file .wav) để test AI khi chưa có sfx thật,
/// rồi gắn vào các ô âm thanh CÒN TRỐNG của prefab quái (không đè sfx bạn đã gắn).
/// Menu: Tools > Horsing Around > Generate Placeholder SFX.
/// File nằm ở Assets/Audio/Placeholder. Khi có sfx thật: kéo file của bạn đè lên ô tương ứng trong prefab.
/// </summary>
public static class PlaceholderSfxGenerator
{
    private const string Dir = "Assets/Audio/Placeholder";
    private const int Rate = 44100;

    private static System.Random rng;

    [MenuItem("Tools/Horsing Around/Generate Placeholder SFX")]
    private static void Menu()
    {
        int n = GenerateAll();
        EditorUtility.DisplayDialog("Placeholder SFX", $"Đã tạo âm thanh tạm trong {Dir} và gắn vào {n} ô âm thanh còn trống.", "OK");
    }

    public static int GenerateAll()
    {
        rng = new System.Random(1234);
        EnsureFolder(Dir);

        // --- Thợ mù
        var steps = new List<string>();
        for (int i = 0; i < 3; i++) steps.Add(Write($"worker_footstep_{i + 1}", Footstep(0.9f + i * 0.12f)));
        string hum = Write("worker_hum_loop", Hum());
        string alert = Write("worker_alert", Grunt());
        string sniff = Write("worker_sniff", Sniff());
        string attack = Write("worker_attack", Roar());
        string smash = Write("worker_smash", Smash());
        string pickup = Write("worker_pickup", Click());

        // --- Baker Cat
        string meow = Write("cat_meow", Meow(0.45f, 1f));
        string yowl = Write("cat_yowl", Meow(1.3f, 0.8f));
        string purr = Write("cat_purr", Purr());
        string knead = Write("cat_knead", Knead());
        string hiss = Write("cat_hiss", Hiss());

        // --- Shade
        string whisper = Write("shade_whisper", Whisper());
        string appear = Write("shade_appear", Swell());
        string banish = Write("shade_banish", Banish());
        string pop = Write("shade_light_pop", Pop());

        // --- Màn hình kết thúc (gắn vào GameFlow trong scene: ô "End Screen Audio")
        Write("ui_win_sting", Arpeggio(new[] { 261.6f, 329.6f, 392f, 523.3f }, 0.13f, 1.2f));
        Write("ui_lose_sting", LoseSting());
        Write("ui_stamp", Footstep(0.6f));
        Write("ui_tick", Blip(1400f, 0.04f));
        Write("ui_letter_hit", Footstep(0.75f));

        AssetDatabase.Refresh();

        int assigned = 0;
        assigned += Assign<BlindWorker>(LevelPropsGenerator.BlindWorkerPath, so =>
        {
            int a = 0;
            a += SetArrayIfEmpty(so, "footstepClips", steps);
            a += SetIfEmpty(so, "humClip", hum);
            a += SetIfEmpty(so, "alertClip", alert);
            a += SetIfEmpty(so, "sniffClip", sniff);
            a += SetIfEmpty(so, "attackClip", attack);
            a += SetIfEmpty(so, "smashClip", smash);
            a += SetIfEmpty(so, "pickupClip", pickup);
            return a;
        });
        assigned += Assign<BakerCat>(LevelPropsGenerator.BakerCatPath, so =>
            SetIfEmpty(so, "meowClip", meow) + SetIfEmpty(so, "yowlClip", yowl) + SetIfEmpty(so, "purrClip", purr)
            + SetIfEmpty(so, "kneadClip", knead) + SetIfEmpty(so, "hissClip", hiss));
        assigned += Assign<ShadeMonster>(LevelPropsGenerator.ShadePath, so =>
            SetIfEmpty(so, "whisperClip", whisper) + SetIfEmpty(so, "appearClip", appear)
            + SetIfEmpty(so, "banishClip", banish) + SetIfEmpty(so, "lightPopClip", pop));

        Debug.Log($"[PlaceholderSfx] Đã tạo âm thanh tạm trong {Dir}, gắn {assigned} ô còn trống.");
        return assigned;
    }

    // ================================================================ Gắn vào prefab

    private static int Assign<T>(string prefabPath, Func<SerializedObject, int> apply) where T : Component
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) return 0;

        GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
        try
        {
            if (!root.TryGetComponent(out T comp)) return 0;
            var so = new SerializedObject(comp);
            int n = apply(so);
            so.ApplyModifiedPropertiesWithoutUndo();
            if (n > 0) PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return n;
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static int SetIfEmpty(SerializedObject so, string field, string clipPath)
    {
        SerializedProperty p = so.FindProperty(field);
        if (p == null || p.objectReferenceValue != null) return 0;
        p.objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
        return p.objectReferenceValue != null ? 1 : 0;
    }

    private static int SetArrayIfEmpty(SerializedObject so, string field, List<string> clipPaths)
    {
        SerializedProperty p = so.FindProperty(field);
        if (p == null || p.arraySize > 0) return 0;
        p.arraySize = clipPaths.Count;
        for (int i = 0; i < clipPaths.Count; i++)
            p.GetArrayElementAtIndex(i).objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPaths[i]);
        return 1;
    }

    // ================================================================ Tổng hợp âm thanh

    private static float Noise() => (float)rng.NextDouble() * 2f - 1f;
    private static float Saw(float phase) => 2f * (phase - Mathf.Floor(phase + 0.5f));

    private static float[] Buffer(float seconds) => new float[Mathf.CeilToInt(seconds * Rate)];

    private static float[] Footstep(float pitch)
    {
        var b = Buffer(0.3f);
        float lp = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            lp += 0.08f * (Noise() - lp);
            float thump = Mathf.Sin(2f * Mathf.PI * 65f * pitch * t) * Mathf.Exp(-t * 22f);
            b[i] = thump * 0.9f + lp * 2.5f * Mathf.Exp(-t * 35f);
        }
        return b;
    }

    /// <summary>Tiếng ậm ừ trầm, lặp liền mạch (2.5s, tần số chia hết theo chu kỳ).</summary>
    private static float[] Hum()
    {
        var b = Buffer(2.5f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float lfo = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 0.8f * t);           // 2 chu kỳ / 2.5s
            float wobble = Mathf.Sin(2f * Mathf.PI * 2.4f * t) * 0.02f;
            float f = 110f * (1f + wobble);
            float v = 0f;
            for (int h = 1; h <= 5; h++) v += Mathf.Sin(2f * Mathf.PI * f * h * t) / h;
            b[i] = v * 0.35f * lfo;
        }
        return b;
    }

    private static float[] Grunt()
    {
        var b = Buffer(0.6f);
        float phase = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float f = Mathf.Lerp(190f, 85f, t / 0.6f);
            phase += f / Rate;
            float env = Mathf.Min(1f, t * 30f) * Mathf.Exp(-t * 4f);
            b[i] = (Saw(phase) * 0.7f + Noise() * 0.25f) * env;
        }
        return b;
    }

    private static float[] Sniff()
    {
        var b = Buffer(0.8f);
        float prev = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float local = t % 0.25f;
            float env = local < 0.12f ? Mathf.Sin(Mathf.PI * local / 0.12f) : 0f;
            float n = Noise();
            float hp = n - prev; // lọc cao: tiếng hít khò khè
            prev = n;
            b[i] = hp * 0.5f * env;
        }
        return b;
    }

    private static float[] Roar()
    {
        var b = Buffer(1f);
        float phase = 0f, lp = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            phase += Mathf.Lerp(70f, 55f, t) / Rate;
            lp += 0.2f * (Noise() - lp);
            float env = Mathf.Min(1f, t * 20f) * Mathf.Exp(-t * 2.2f);
            b[i] = (Saw(phase) * 0.6f + lp * 1.5f) * env;
        }
        return b;
    }

    private static float[] Smash()
    {
        var b = Buffer(0.9f);
        var pings = new (float f, float d)[6];
        for (int k = 0; k < pings.Length; k++) pings[k] = (2000f + (float)rng.NextDouble() * 3500f, 0.02f + (float)rng.NextDouble() * 0.25f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float v = Noise() * Mathf.Exp(-t * 12f);
            foreach (var (f, d) in pings)
                if (t > d) v += Mathf.Sin(2f * Mathf.PI * f * (t - d)) * 0.25f * Mathf.Exp(-(t - d) * 18f);
            b[i] = v * 0.8f;
        }
        return b;
    }

    private static float[] Click()
    {
        var b = Buffer(0.15f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            b[i] = (Mathf.Sin(2f * Mathf.PI * 800f * t) * 0.6f + Noise() * 0.4f) * Mathf.Exp(-t * 60f);
        }
        return b;
    }

    private static float[] Meow(float seconds, float pitch)
    {
        var b = Buffer(seconds);
        float phase = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float k = t / seconds;
            float f = pitch * (k < 0.35f ? Mathf.Lerp(520f, 820f, k / 0.35f) : Mathf.Lerp(820f, 480f, (k - 0.35f) / 0.65f));
            phase += f / Rate;
            float env = Mathf.Sin(Mathf.PI * k);
            b[i] = (Mathf.Sin(2f * Mathf.PI * phase) + 0.4f * Mathf.Sin(4f * Mathf.PI * phase) + 0.2f * Saw(phase)) * env * 0.5f;
        }
        return b;
    }

    private static float[] Purr()
    {
        var b = Buffer(1.5f);
        float lp = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            lp += 0.05f * (Noise() - lp);
            float flutter = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 25f * t);
            b[i] = lp * 4f * flutter * Mathf.Sin(Mathf.PI * t / 1.5f);
        }
        return b;
    }

    private static float[] Knead()
    {
        var b = Buffer(1.2f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float local = t % 0.3f;
            b[i] = Mathf.Sin(2f * Mathf.PI * 90f * local) * Mathf.Exp(-local * 25f) * 0.8f + Noise() * 0.1f * Mathf.Exp(-local * 40f);
        }
        return b;
    }

    private static float[] Hiss()
    {
        var b = Buffer(0.7f);
        float prev = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float n = Noise();
            b[i] = (n - prev * 0.6f) * 0.6f * Mathf.Min(1f, t * 25f) * Mathf.Exp(-t * 3f);
            prev = n;
        }
        return b;
    }

    private static float[] Whisper()
    {
        var b = Buffer(1.4f);
        float lp = 0f, prev = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            float n = Noise();
            float hp = n - prev;
            prev = n;
            lp += 0.3f * (hp - lp);
            float syll = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * 4.5f * t);
            b[i] = lp * syll * Mathf.Sin(Mathf.PI * t / 1.4f) * 0.9f;
        }
        return b;
    }

    private static float[] Swell()
    {
        var b = Buffer(1.6f);
        float lp = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            lp += 0.02f * (Noise() - lp);
            float env = Mathf.Pow(t / 1.6f, 2f) * (t < 1.45f ? 1f : (1.6f - t) / 0.15f);
            b[i] = (Mathf.Sin(2f * Mathf.PI * 45f * t) * 0.7f + lp * 3f) * env;
        }
        return b;
    }

    private static float[] Banish()
    {
        var b = Buffer(0.8f);
        float phase = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            phase += Mathf.Lerp(900f, 120f, t / 0.8f) / Rate;
            b[i] = (Saw(phase) * 0.4f + Noise() * 0.3f) * Mathf.Exp(-t * 4f);
        }
        return b;
    }

    private static float[] Pop()
    {
        var b = Buffer(0.4f);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            b[i] = Noise() * Mathf.Exp(-t * 30f) + Mathf.Sin(2f * Mathf.PI * 3200f * t) * 0.2f * Mathf.Exp(-t * 15f);
        }
        return b;
    }

    private static float[] Arpeggio(float[] notes, float step, float tail)
    {
        var b = Buffer(step * notes.Length + tail);
        for (int n = 0; n < notes.Length; n++)
        {
            int start = Mathf.RoundToInt(n * step * Rate);
            for (int i = start; i < b.Length; i++)
            {
                float t = (i - start) / (float)Rate;
                float env = Mathf.Min(1f, t * 200f) * Mathf.Exp(-t * (n == notes.Length - 1 ? 2.2f : 5f));
                b[i] += (Mathf.Sin(2f * Mathf.PI * notes[n] * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[n] * t)) * env * 0.4f;
            }
        }
        return b;
    }

    private static float[] LoseSting()
    {
        var b = Buffer(2.2f);
        float[] f = { 55f, 58.3f, 82.4f, 87.3f }; // cụm nốt nghịch tai
        float lp = 0f;
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            lp += 0.03f * (Noise() - lp);
            float env = Mathf.Min(1f, t * 8f) * Mathf.Exp(-t * 1.3f);
            float v = 0f;
            foreach (float x in f) v += Saw(x * t);
            b[i] = (v * 0.25f + lp * 2f) * env;
        }
        return b;
    }

    private static float[] Blip(float freq, float seconds)
    {
        var b = Buffer(seconds);
        for (int i = 0; i < b.Length; i++)
        {
            float t = i / (float)Rate;
            b[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Exp(-t * 80f);
        }
        return b;
    }

    // ================================================================ Ghi file WAV (PCM 16-bit mono)

    private static string Write(string name, float[] samples)
    {
        float peak = 0.0001f;
        foreach (float s in samples) peak = Mathf.Max(peak, Mathf.Abs(s));
        float gain = 0.8f / peak;

        string path = $"{Dir}/{name}.wav";
        using (var fs = new FileStream(path, FileMode.Create))
        using (var w = new BinaryWriter(fs))
        {
            int dataBytes = samples.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + dataBytes);
            w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' });
            w.Write(16);
            w.Write((short)1);      // PCM
            w.Write((short)1);      // mono
            w.Write(Rate);
            w.Write(Rate * 2);      // byte rate
            w.Write((short)2);      // block align
            w.Write((short)16);     // bits
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write(dataBytes);
            foreach (float s in samples)
                w.Write((short)Mathf.Clamp(Mathf.RoundToInt(s * gain * 32767f), short.MinValue, short.MaxValue));
        }
        return path;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
