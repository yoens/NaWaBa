using System;
using System.IO;
using UnityEngine;

// Where a game player connects (wss://<server>/player). No secret is involved:
//  1. nawaba-host.local.json beside the project / .exe (host and development PCs): its serverUrl
//     with the path changed to /player. Only that field is read; the host key is never touched.
//  2. Resources/NaWaBaServer.txt: the server origin for builds handed to players, e.g.
//     "wss://nawaba.onrender.com" (one line; an ws:// address works for a local test server).
public static class GameServerAddress
{
    public const string ResourceName = "NaWaBaServer";

    [Serializable]
    private class HostConfigUrl { public string serverUrl; }

    public static bool TryGet(out Uri address, out string problem)
    {
        address = null;
        problem = "";
        string fromHostFile = ReadHostConfigUrl();
        if (TryPlayerUrl(fromHostFile, out address)) return true;
        var asset = Resources.Load<TextAsset>(ResourceName);
        string text = asset != null ? asset.text.Trim() : "";
        if (TryPlayerUrl(text, out address)) return true;
        problem = "NO SERVER ADDRESS";
        Debug.LogError("[NaWaBa Game] No server address: write the server (e.g. wss://your-app.onrender.com) " +
                       $"into Assets/Resources/{ResourceName}.txt, or put nawaba-host.local.json beside the game.");
        return false;
    }

    private static string ReadHostConfigUrl()
    {
        try
        {
            string path = Path.Combine(Path.GetDirectoryName(Application.dataPath), "nawaba-host.local.json");
            if (!File.Exists(path)) return "";
            var config = JsonUtility.FromJson<HostConfigUrl>(File.ReadAllText(path));
            return config != null ? config.serverUrl ?? "" : "";
        }
        catch (Exception) { return ""; }
    }

    // Any ws/wss address of the server (with or without /host) -> the same server's /player.
    private static bool TryPlayerUrl(string text, out Uri address)
    {
        address = null;
        if (string.IsNullOrWhiteSpace(text) ||
            !Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri parsed) ||
            (parsed.Scheme != "ws" && parsed.Scheme != "wss") || !string.IsNullOrEmpty(parsed.UserInfo))
            return false;
        address = new UriBuilder(parsed.Scheme, parsed.Host, parsed.Port, "/player").Uri;
        return true;
    }
}
