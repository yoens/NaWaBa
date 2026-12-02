using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public class NaWaBaHostBuildHelper : EditorWindow
{
    private string relay = "wss://";

    [MenuItem("NaWaBa/친구 배포용 Windows 패키지 만들기")]
    private static void Open() => GetWindow<NaWaBaHostBuildHelper>(true, "친구 배포용 Windows 패키지");

    private void OnGUI()
    {
        EditorGUILayout.LabelField("공개 게임 서버 주소 (wss://…)");
        relay = EditorGUILayout.TextField(relay);
        EditorGUILayout.LabelField($"게임 {PlayerSettings.bundleVersion} / 프로토콜 {RemoteInputGateway.ProtocolVersion}");
        if (!GUILayout.Button("Windows 빌드와 업데이트 파일 만들기")) return;
        try { Package(); }
        catch (Exception error)
        {
            Debug.LogException(error);
            EditorUtility.DisplayDialog("배포 파일 생성 실패", error.Message, "확인");
        }
    }

    private void Package()
    {
        if (!Uri.TryCreate(relay.Trim(), UriKind.Absolute, out Uri address) || address.Scheme != "wss" ||
            address.IsLoopback || address.AbsolutePath != "/" || address.Query != "" ||
            address.Fragment != "" || address.UserInfo != "")
            throw new InvalidOperationException("공개 서버의 wss:// 주소만 입력하세요.");
        string version = PlayerSettings.bundleVersion;
        if (!Regex.IsMatch(version, @"\A[0-9]+(\.[0-9]+){1,3}\z"))
            throw new InvalidOperationException("Player Settings의 Version을 0.1.1 같은 숫자 버전으로 설정하세요.");
        string tag = $"playtest-p{RemoteInputGateway.ProtocolVersion}-v{version}";
        string output = Path.GetFullPath(Path.Combine("Builds", tag));
        string work = Path.GetFullPath(Path.Combine("Builds", ".stage-" + Guid.NewGuid().ToString("N")));
        string game = Path.Combine(work, "player");
        string release = Path.Combine(work, "release");
        Directory.CreateDirectory(game);
        Directory.CreateDirectory(release);
        try
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                locationPathName = Path.Combine(game, "NaWaBa.exe"), target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded) throw new IOException("Unity Windows 빌드 실패");
            File.WriteAllText(Path.Combine(game, "NaWaBaServer.txt"), address.GetLeftPart(UriPartial.Authority));
            string zip = Path.Combine(release, "NaWaBa-Windows.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                foreach (string file in Directory.EnumerateFiles(game, "*", SearchOption.AllDirectories))
                {
                    string name = file.Substring(game.Length + 1).Replace('\\', '/');
                    string leaf = Path.GetFileName(file);
                    if (leaf.Equals("nawaba-host.local.json", StringComparison.OrdinalIgnoreCase) ||
                        leaf.Equals(".env", StringComparison.OrdinalIgnoreCase) || leaf.StartsWith(".env.", StringComparison.OrdinalIgnoreCase))
                        throw new IOException("배포 폴더에 비공개 설정 파일이 있습니다.");
                    if (name.Split('/').Any(part => part.EndsWith("_DoNotShip", StringComparison.OrdinalIgnoreCase) ||
                        part.EndsWith("_BackUpThisFolder_ButDontShipItWithYourGame", StringComparison.OrdinalIgnoreCase))) continue;
                    archive.CreateEntryFromFile(file, name, System.IO.Compression.CompressionLevel.Fastest);
                }
            }
            string digest;
            using (var hash = SHA256.Create())
            using (var source = File.OpenRead(zip))
                digest = BitConverter.ToString(hash.ComputeHash(source)).Replace("-", "").ToLowerInvariant();
            File.WriteAllLines(Path.Combine(release, "release.txt"), new[] { tag, digest }, new UTF8Encoding(false));
            string backup = null;
            if (Directory.Exists(output))
            {
                backup = Path.Combine(Path.GetDirectoryName(output), "Backups", tag + "-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                Directory.Move(output, backup);
            }
            try { Directory.Move(release, output); }
            catch
            {
                if (backup != null && !Directory.Exists(output)) Directory.Move(backup, output);
                throw;
            }
            EditorUtility.RevealInFinder(Path.Combine(output, "release.txt"));
            EditorUtility.DisplayDialog("배포 파일 완성", $"GitHub Release 태그 {tag}\n업로드할 두 파일은 {output}에 있습니다.", "확인");
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
    }

    [MenuItem("NaWaBa/호스트 설정 파일 위치 열기")]
    private static void RevealConfig()
    {
        string path = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "nawaba-host.local.json");
        if (File.Exists(path)) EditorUtility.RevealInFinder(path);
        else EditorUtility.DisplayDialog("NaWaBa", "개발용 로컬 설정 파일이 없습니다.", "확인");
    }
}
