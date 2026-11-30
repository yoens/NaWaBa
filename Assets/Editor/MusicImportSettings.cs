using UnityEditor;
using UnityEngine;

// Music dropped into Assets/Resources/NaWaBaBGM/ is imported as a streamed, compressed track
// (long files would otherwise be decoded into memory and stall the scene load). Applied the
// first time a file is imported there; change it in the Inspector afterwards if needed.
public class MusicImportSettings : AssetPostprocessor
{
    private const string Folder = "Assets/Resources/" + NaWaBaAudio.MusicFolder + "/";

    private void OnPreprocessAudio()
    {
        if (!assetPath.StartsWith(Folder)) return;
        var importer = (AudioImporter)assetImporter;
        if (importer.importSettingsMissing == false) return;   // keep what was set by hand
        importer.loadInBackground = true;
        importer.forceToMono = false;
        AudioImporterSampleSettings settings = importer.defaultSampleSettings;
        settings.loadType = AudioClipLoadType.Streaming;
        settings.compressionFormat = AudioCompressionFormat.Vorbis;
        settings.quality = 0.7f;
        importer.defaultSampleSettings = settings;
    }
}
