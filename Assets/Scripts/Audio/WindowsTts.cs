using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Giọng đọc Windows (System.Speech / SAPI) cho chat. Mono của Unity không gọi thẳng COM được, nên chạy MỘT tiến trình
/// PowerShell ẩn suốt phiên chơi: gửi từng câu qua stdin (chữ mã hoá base64 - không bao giờ bị shell diễn giải),
/// nó đọc ra file WAV tạm, báo lại qua stdout; máy này nạp WAV thành AudioClip rồi xoá file.
/// Mỗi máy tự đọc chữ nhận được (không gửi âm thanh qua mạng). Không phải Windows / lỗi -> Available = false (dùng giọng líu lo).
/// </summary>
public static class WindowsTts
{
    private const string Script = @"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Speech
$s = New-Object System.Speech.Synthesis.SpeechSynthesizer
$voices = @($s.GetInstalledVoices() | Where-Object { $_.Enabled } | ForEach-Object { $_.VoiceInfo.Name })
[Console]::Out.WriteLine('READY|' + $voices.Count)
[Console]::Out.Flush()
while (($line = [Console]::In.ReadLine()) -ne $null) {
  $p = $line.Split('|')
  if ($p.Length -lt 5) { continue }
  try {
    $text = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($p[4]))
    $out = Join-Path $env:TEMP ('ha_tts_' + [int]$p[0] + '.wav')
    if ($voices.Count -gt 0) { $s.SelectVoice($voices[[int]$p[1] % $voices.Count]) }
    $s.Rate = [Math]::Max(-10, [Math]::Min(10, [int]$p[2]))
    $pitch = [Math]::Max(-50, [Math]::Min(80, [int]$p[3]))
    $sign = if ($pitch -ge 0) { '+' } else { '' }
    $ssml = ""<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'><prosody pitch='"" + $sign + $pitch + ""%'>"" + [Security.SecurityElement]::Escape($text) + '</prosody></speak>'
    $s.SetOutputToWaveFile($out)
    $s.SpeakSsml($ssml)
    $s.SetOutputToNull()
    [Console]::Out.WriteLine('DONE|' + [int]$p[0] + '|' + $out)
  } catch {
    try { $s.SetOutputToNull() } catch {}
    [Console]::Out.WriteLine('FAIL|' + [int]$p[0])
  }
  [Console]::Out.Flush()
}
";

    private static Process proc;
    private static Thread reader;
    private static bool started, ready, failed;
    private static int nextId;
    private static readonly ConcurrentQueue<string> lines = new ConcurrentQueue<string>();
    private static readonly Dictionary<int, (Action<AudioClip> done, float deadline)> pending = new Dictionary<int, (Action<AudioClip>, float)>();

    /// <summary>Số giọng Windows cài trên máy (0 khi chưa sẵn sàng).</summary>
    public static int VoiceCount { get; private set; }

    /// <summary>Có thể (hoặc có lẽ sẽ) đọc được: Windows và tiến trình chưa hỏng.</summary>
    public static bool Available
    {
        get
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return !failed;
#else
            return false;
#endif
        }
    }

    public static bool Ready => ready;

    /// <summary>Khởi động sớm (tránh câu đầu tiên bị trễ ~1 giây).</summary>
    public static void Warmup()
    {
        if (!started && Available) Start();
    }

    /// <summary>Đọc câu này; done(null) nếu lỗi / quá hạn (người gọi tự dùng giọng líu lo).</summary>
    public static void Speak(string text, int voiceIndex, int rate, int pitchPercent, float timeout, Action<AudioClip> done)
    {
        if (!Available || string.IsNullOrWhiteSpace(text)) { done(null); return; }
        if (!started) Start();
        if (failed) { done(null); return; }
        int id = ++nextId;
        pending[id] = (done, Time.realtimeSinceStartup + timeout);
        string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        try
        {
            proc.StandardInput.WriteLine($"{id}|{Mathf.Max(0, voiceIndex)}|{rate}|{pitchPercent}|{b64}");
            proc.StandardInput.Flush();
        }
        catch (Exception e)
        {
            Fail("gửi câu: " + e.Message);
        }
    }

    /// <summary>Gọi mỗi frame (ChatSystem): nhận kết quả từ tiến trình, xử lý quá hạn.</summary>
    public static void Pump()
    {
        while (lines.TryDequeue(out string line))
        {
            string[] p = line.Split('|');
            if (p[0] == "READY")
            {
                ready = true;
                VoiceCount = p.Length > 1 && int.TryParse(p[1], out int n) ? n : 0;
                if (VoiceCount == 0) Fail("máy không có giọng đọc Windows nào");
                continue;
            }
            if (p.Length < 2 || !int.TryParse(p[1], out int id) || !pending.TryGetValue(id, out var job)) continue;
            pending.Remove(id);
            AudioClip clip = null;
            if (p[0] == "DONE" && p.Length >= 3)
            {
                string path = line.Substring(line.IndexOf('|', 5) + 1);
                try
                {
                    clip = LoadWav(File.ReadAllBytes(path), "tts_" + id);
                    File.Delete(path);
                }
                catch (Exception e) { Debug.LogWarning("[WindowsTts] Không đọc được WAV: " + e.Message); }
            }
            job.done(clip);
        }

        if (pending.Count == 0) return;
        float now = Time.realtimeSinceStartup;
        List<int> late = null;
        foreach (var kv in pending) if (now > kv.Value.deadline) (late ??= new List<int>()).Add(kv.Key);
        if (late == null) return;
        foreach (int id in late)
        {
            Action<AudioClip> d = pending[id].done;
            pending.Remove(id);
            d(null); // quá hạn: người gọi dùng giọng líu lo
        }
    }

    public static void Shutdown()
    {
        try { if (proc != null && !proc.HasExited) { proc.StandardInput.Close(); proc.Kill(); } } catch { }
        proc = null;
        started = ready = false;
    }

    private static void Start()
    {
        started = true;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " +
                            Convert.ToBase64String(Encoding.Unicode.GetBytes(Script)),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            proc = Process.Start(psi);
            if (proc == null) { Fail("không chạy được powershell.exe"); return; }
            Process p = proc;
            reader = new Thread(() =>
            {
                try
                {
                    string l;
                    while ((l = p.StandardOutput.ReadLine()) != null) lines.Enqueue(l.Trim());
                }
                catch { }
            }) { IsBackground = true, Name = "WindowsTts" };
            reader.Start();
            Application.quitting -= Shutdown;
            Application.quitting += Shutdown;
        }
        catch (Exception e)
        {
            Fail(e.Message);
        }
    }

    private static void Fail(string why)
    {
        if (failed) return;
        failed = true;
        Debug.LogWarning("[WindowsTts] Tắt giọng đọc Windows, dùng giọng líu lo: " + why);
        foreach (var kv in pending) kv.Value.done(null);
        pending.Clear();
        Shutdown();
    }

    /// <summary>WAV PCM 16-bit (System.Speech mặc định 22050 Hz mono) -> AudioClip.</summary>
    public static AudioClip LoadWav(byte[] b, string name)
    {
        int channels = BitConverter.ToInt16(b, 22);
        int rate = BitConverter.ToInt32(b, 24);
        int bits = BitConverter.ToInt16(b, 34);
        if (bits != 16) throw new Exception("WAV không phải 16-bit");
        int pos = 12;
        while (pos + 8 <= b.Length)
        {
            string id = Encoding.ASCII.GetString(b, pos, 4);
            int size = BitConverter.ToInt32(b, pos + 4);
            if (id == "data")
            {
                int n = Mathf.Min(size, b.Length - pos - 8) / 2;
                var data = new float[n];
                for (int i = 0; i < n; i++) data[i] = BitConverter.ToInt16(b, pos + 8 + i * 2) / 32768f;
                var clip = AudioClip.Create(name, n / Mathf.Max(1, channels), channels, rate, false);
                clip.SetData(data, 0);
                return clip;
            }
            pos += 8 + size + (size & 1);
        }
        throw new Exception("WAV không có khối data");
    }
}
