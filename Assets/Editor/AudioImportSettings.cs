using UnityEditor;
using UnityEngine;

/// <summary>
/// SFX thả vào Assets/Resources/Audio được SfxProcessor sơ chế lúc chạy (đọc dữ liệu mẫu bằng GetData),
/// nên phải import dạng Decompress On Load (Streaming / Compressed In Memory không đọc được trong bản build).
/// </summary>
public class AudioImportSettings : AssetPostprocessor
{
    private void OnPreprocessAudio()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/Audio/")) return;
        var imp = (AudioImporter)assetImporter;
        AudioImporterSampleSettings s = imp.defaultSampleSettings;
        if (s.loadType == AudioClipLoadType.DecompressOnLoad && s.preloadAudioData) return;
        s.loadType = AudioClipLoadType.DecompressOnLoad;
        s.preloadAudioData = true;
        imp.defaultSampleSettings = s;
    }
}
