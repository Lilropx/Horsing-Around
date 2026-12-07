using UnityEngine;

/// <summary>
/// Hiệu ứng cho giọng một người chơi (gắn cạnh AudioSource của Vivox participant tap, chạy trên luồng âm thanh):
///  1. Tự cân âm lượng (AGC): mic nhỏ được kéo lên, mic to được hạ xuống -> ai cũng nghe rõ như nhau.
///  2. Méo tiếng: RADIO = băng hẹp như bộ đàm + méo nhẹ; BROKEN = méo nặng + rè số (giảm mẫu / giảm bit).
/// gain = âm lượng voice chat x âm lượng riêng người đó (0..2), ProximityVoice cập nhật.
/// </summary>
public class VoiceFx : MonoBehaviour
{
    public volatile float gain = 1f;
    public volatile int mode = 1; // 0 = tắt, 1 = radio, 2 = broken
    /// <summary>Độ to giọng nói (0..1, sau cân âm lượng) - để model há miệng theo.</summary>
    public float Level => level;
    private volatile float level;

    private const float TargetRms = 0.11f;
    private float agc = 1f;
    private int rate = 48000;
    private readonly float[] hpIn = new float[8], hpOut = new float[8], lp1 = new float[8], lp2 = new float[8], hold = new float[8];
    private int holdCount;

    private void Awake() => rate = AudioSettings.outputSampleRate;

    private void OnAudioFilterRead(float[] data, int channels)
    {
        if (channels <= 0 || channels > 8) return;
        // Đo độ to của khối này để cân âm lượng (bỏ qua lúc im lặng để không khuếch đại tiếng ồn nền)
        double sum = 0;
        for (int i = 0; i < data.Length; i++) sum += data[i] * data[i];
        float rms = Mathf.Sqrt((float)(sum / Mathf.Max(1, data.Length)));
        level = Mathf.Clamp01(rms * agc * 5f); // ~0.2 rms sau cân = mở hết cỡ
        if (rms > 0.004f)
        {
            float want = Mathf.Clamp(TargetRms / rms, 0.5f, 8f); // mic nhỏ được kéo lên tới ~18 dB
            agc += (want - agc) * (want < agc ? 0.3f : 0.04f); // giảm nhanh (chống chói), tăng từ từ
        }

        int m = mode;
        float g = gain * agc;
        float drive = m == 2 ? 7f : 2.2f;
        float norm = 1f / Tanh(drive);
        // Hệ số lọc 1 cực: thông cao ~300 Hz, thông thấp ~3.2 kHz (RADIO) / ~2.2 kHz (BROKEN)
        float hpA = Mathf.Exp(-2f * Mathf.PI * 300f / rate);
        float lpA = 1f - Mathf.Exp(-2f * Mathf.PI * (m == 2 ? 2200f : 3200f) / rate);
        int frames = data.Length / channels;
        for (int f = 0; f < frames; f++)
        {
            bool sampleNew = true;
            if (m == 2)
            {
                holdCount++;
                sampleNew = holdCount % 3 == 0; // giảm tần số mẫu -> rè số
            }
            for (int c = 0; c < channels; c++)
            {
                int i = f * channels + c;
                float x = data[i] * g;
                if (m > 0)
                {
                    float hp = hpA * (hpOut[c] + x - hpIn[c]);
                    hpIn[c] = x;
                    hpOut[c] = hp;
                    lp1[c] += (hp - lp1[c]) * lpA;
                    lp2[c] += (lp1[c] - lp2[c]) * lpA;
                    x = Tanh(lp2[c] * drive) * norm * 0.9f;
                    if (m == 2)
                    {
                        if (sampleNew) hold[c] = Mathf.Round(x * 24f) / 24f; // ~5 bit
                        x = hold[c] * 0.42f; // méo nặng to hơn hẳn -> hạ về ngang chế độ khác
                    }
                }
                data[i] = Mathf.Clamp(x, -1f, 1f);
            }
        }
    }

    private static float Tanh(float x)
    {
        float e = Mathf.Exp(2f * Mathf.Clamp(x, -10f, 10f));
        return (e - 1f) / (e + 1f);
    }
}
