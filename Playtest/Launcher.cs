using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class Launcher : Form
{
    private const string Feed = "https://github.com/yoens/NaWaBa/releases/";
    private static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NaWaBa", "Playtest");
    private readonly Label status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter };
    private readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Bottom };
    private readonly WebClient web = new WebClient();
    private bool installing = true;
    private bool closing;

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        using (var mutex = new Mutex(false, "Local\\NaWaBaPlaytestLauncher"))
        {
            try { if (!mutex.WaitOne(0)) return; }
            catch (AbandonedMutexException) { }
            try { Application.Run(new Launcher()); }
            finally { mutex.ReleaseMutex(); }
        }
    }

    private Launcher()
    {
        Text = "NaWaBa 설치 및 업데이트";
        ClientSize = new Size(440, 120);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        Controls.Add(status);
        Controls.Add(progress);
        web.Headers[HttpRequestHeader.UserAgent] = "NaWaBa-Playtest-Launcher";
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        web.DownloadProgressChanged += delegate(object sender, DownloadProgressChangedEventArgs e) {
            progress.Value = Math.Min(100, Math.Max(0, e.ProgressPercentage));
        };
        Shown += async delegate { await Run(); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (installing)
            {
                closing = true;
                e.Cancel = true;
                status.Text = "설치를 마무리하고 닫는 중…";
                web.CancelAsync();
            }
        };
    }

    private static bool ValidDigest(string value) { return Regex.IsMatch(value, @"\A[a-f0-9]{64}\z"); }

    private static string FindGame(string digest)
    {
        if (!ValidDigest(digest)) return null;
        string exe = Path.Combine(Root, digest, "NaWaBa.exe");
        return File.Exists(exe) ? exe : null;
    }

    internal static void Extract(string zip, string destination, string digest)
    {
        using (var hash = SHA256.Create())
        using (var input = File.OpenRead(zip))
        {
            string actual = BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
            if (actual != digest) throw new InvalidDataException("다운로드한 파일의 검사값이 다릅니다. 다시 실행해 주세요.");
        }
        ZipFile.ExtractToDirectory(zip, destination);
        if (!File.Exists(Path.Combine(destination, "NaWaBa.exe")) ||
            !File.Exists(Path.Combine(destination, "UnityPlayer.dll")) ||
            !Directory.Exists(Path.Combine(destination, "NaWaBa_Data")) ||
            !File.Exists(Path.Combine(destination, "NaWaBaServer.txt")))
            throw new InvalidDataException("배포 파일에 필요한 게임 파일이 없습니다.");
    }

    private async Task Run()
    {
        string previous = null;
        string work = null;
        try
        {
            Directory.CreateDirectory(Root);
            string pointer = Path.Combine(Root, "current.txt");
            if (File.Exists(pointer)) previous = FindGame(File.ReadAllText(pointer).Trim());
            status.Text = "최신 게임 버전을 확인하고 있습니다…";
            string manifest = await web.DownloadStringTaskAsync(Feed + "latest/download/release.txt");
            if (closing) return;
            string[] lines = manifest.Trim().Split('\n');
            string tag = lines[0].Trim();
            if (lines.Length != 2 || !Regex.IsMatch(tag, @"\Aplaytest-p[0-9]+-v[0-9]+(\.[0-9]+){1,3}\z") ||
                !ValidDigest(lines[1].Trim())) throw new InvalidDataException("배포 버전 정보가 올바르지 않습니다.");
            string digest = lines[1].Trim();
            work = Path.Combine(Root, "install-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            if (FindGame(digest) == null)
            {
                status.Text = tag + "\n게임을 다운로드하고 있습니다…";
                string zip = Path.Combine(work, "download.zip");
                await web.DownloadFileTaskAsync(new Uri(Feed + "download/" + tag + "/NaWaBa-Windows.zip"), zip);
                if (closing) return;
                status.Text = "파일을 검사하고 설치하고 있습니다…";
                string stage = Path.Combine(work, "game");
                await Task.Run(() => Extract(zip, stage, digest));
                if (closing) return;
                Directory.Move(stage, Path.Combine(Root, digest));
            }
            string next = Path.Combine(work, "current.txt");
            File.WriteAllText(next, digest);
            if (File.Exists(pointer)) File.Replace(next, pointer, null);
            else File.Move(next, pointer);
            string menu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "NaWaBa Playtest.exe");
            if (!string.Equals(Application.ExecutablePath, menu, StringComparison.OrdinalIgnoreCase))
                File.Copy(Application.ExecutablePath, menu, true);
            StartGame(FindGame(digest));
        }
        catch (Exception error)
        {
            if (closing) return;
            string message = "설치 또는 업데이트를 완료할 수 없습니다.\n" + error.Message;
            if (previous != null && MessageBox.Show(message + "\n\n기존 버전을 실행할까요?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                try { StartGame(previous); }
                catch (Exception launchError) { MessageBox.Show(launchError.Message, Text); }
            }
            else if (previous == null) MessageBox.Show(message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            installing = false;
            if (work != null && Directory.Exists(work))
            {
                try { Directory.Delete(work, true); } catch (IOException) { }
            }
            web.Dispose();
            Close();
        }
    }

    private static void StartGame(string exe)
    {
        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false });
    }
}
