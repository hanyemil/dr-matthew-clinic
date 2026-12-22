using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("Dr. Matthew Clinic Launcher")]
[assembly: AssemblyDescription("Checks GitHub for a newer Clinic-App.exe, downloads it with progress, and starts it.")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ClinicLauncher
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    /// <summary>
    /// Small launcher window: checks the latest GitHub release of the clinic app, downloads
    /// Clinic-App.exe (with a progress bar) when the release is newer than the installed version
    /// (stored in %APPDATA%\com.btech.clinic\app-version.txt), then starts it. Offline it simply
    /// starts the current Clinic-App.exe. If the app is already running it brings it to the front.
    /// </summary>
    internal sealed class LauncherForm : Form
    {
        private const string RepoOwner = "hanyemil";
        private const string RepoName = "dr-matthew-clinic";
        private const string AppExeName = "Clinic-App.exe";
        private const string LauncherVersion = "1.0.0";
        private const string UserAgent = "ClinicLauncher/1.0";

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private readonly Label lblTitle = new Label();
        private readonly Label lblStatus = new Label();
        private readonly Label lblVersion = new Label();
        private readonly ProgressBar bar = new ProgressBar();
        private readonly Button btnRetry = new Button();
        private readonly string baseDir;
        private readonly string targetExe;
        private readonly string dataDir;
        private readonly string versionFile;
        private readonly string logFile;
        private int working = 0;

        private sealed class ReleaseInfo
        {
            public string Version;
            public string AssetUrl;
            public string Sha256;
            public List<string> Notes = new List<string>();
        }

        public LauncherForm()
        {
            baseDir = Path.GetDirectoryName(Application.ExecutablePath);
            // The app lives with its data in %APPDATA%\com.btech.clinic\ (Clinic-App.exe,
            // clinic.sqlite3, tunnel\, whatsapp\, app-version.txt). The launcher can sit anywhere.
            dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "com.btech.clinic");
            try { Directory.CreateDirectory(dataDir); } catch { }
            targetExe = Path.Combine(dataDir, AppExeName);
            versionFile = Path.Combine(dataDir, "app-version.txt");
            logFile = Path.Combine(dataDir, "launcher.log");

            Text = "Dr. Matthew Clinic";
            ClientSize = new Size(440, 210);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            lblTitle.Text = "Dr. Matthew Clinic";
            lblTitle.Font = new Font("Segoe UI", 17f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(11, 31, 58);
            lblTitle.Location = new Point(24, 20);
            lblTitle.Size = new Size(392, 36);

            lblStatus.Text = "Starting…";
            lblStatus.ForeColor = Color.FromArgb(70, 80, 100);
            lblStatus.Location = new Point(26, 64);
            lblStatus.Size = new Size(388, 44);
            lblStatus.AutoEllipsis = true;

            bar.Location = new Point(26, 116);
            bar.Size = new Size(388, 18);
            bar.Style = ProgressBarStyle.Marquee;
            bar.MarqueeAnimationSpeed = 30;

            btnRetry.Text = "Try again";
            btnRetry.Location = new Point(230, 152);
            btnRetry.Size = new Size(112, 34);
            btnRetry.FlatStyle = FlatStyle.Flat;
            btnRetry.BackColor = Color.FromArgb(18, 92, 70);
            btnRetry.ForeColor = Color.White;
            btnRetry.FlatAppearance.BorderSize = 0;
            btnRetry.Visible = false;
            btnRetry.Click += delegate { BeginWork(); };

            lblVersion.Text = "Launcher v" + LauncherVersion;
            lblVersion.ForeColor = Color.FromArgb(140, 150, 165);
            lblVersion.Font = new Font("Segoe UI", 8.5f);
            lblVersion.Location = new Point(26, 164);
            lblVersion.Size = new Size(180, 20);

            Controls.Add(lblTitle);
            Controls.Add(lblStatus);
            Controls.Add(bar);
            Controls.Add(btnRetry);
            Controls.Add(lblVersion);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            BeginWork();
        }

        private void BeginWork()
        {
            if (Interlocked.CompareExchange(ref working, 1, 0) != 0) return;
            btnRetry.Visible = false;
            SetStatus("Checking for updates…", -1);
            Thread t = new Thread(Work);
            t.IsBackground = true;
            t.Start();
        }

        private void SetStatus(string text, int percent)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string, int>(SetStatus), text, percent); } catch { }
                return;
            }
            if (IsDisposed) return;
            lblStatus.ForeColor = Color.FromArgb(70, 80, 100);
            lblStatus.Text = text;
            if (percent < 0)
            {
                if (bar.Style != ProgressBarStyle.Marquee) { bar.Style = ProgressBarStyle.Marquee; bar.MarqueeAnimationSpeed = 30; }
            }
            else
            {
                if (bar.Style != ProgressBarStyle.Continuous) bar.Style = ProgressBarStyle.Continuous;
                int v = percent;
                if (v < 0) v = 0;
                if (v > 100) v = 100;
                bar.Value = v;
            }
        }

        private void ShowError(string message)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<string>(ShowError), message); } catch { }
                return;
            }
            if (IsDisposed) return;
            lblStatus.ForeColor = Color.FromArgb(180, 40, 40);
            lblStatus.Text = message;
            if (bar.Style != ProgressBarStyle.Continuous) bar.Style = ProgressBarStyle.Continuous;
            bar.Value = 0;
            btnRetry.Visible = true;
            Interlocked.Exchange(ref working, 0);
        }

        private void LogError(string message)
        {
            try
            {
                File.AppendAllText(logFile, "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        private void CloseLauncher()
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(CloseLauncher)); } catch { }
                return;
            }
            Close();
        }

        private string ReadInstalledVersion()
        {
            try
            {
                if (File.Exists(versionFile))
                {
                    string s = File.ReadAllText(versionFile).Trim();
                    if (s.Length > 0) return s.TrimStart('v', 'V');
                }
            }
            catch { }
            return "0.0.0";
        }

        private static int[] ParseVersion(string s)
        {
            int[] r = new int[4];
            if (s == null) return r;
            string[] parts = s.Trim().TrimStart('v', 'V').Split(new char[] { '.', '-', '+' });
            for (int i = 0; i < 4 && i < parts.Length; i++)
            {
                int n;
                if (int.TryParse(parts[i], out n)) r[i] = n;
            }
            return r;
        }

        private static int CompareVersions(string a, string b)
        {
            int[] pa = ParseVersion(a);
            int[] pb = ParseVersion(b);
            for (int i = 0; i < 4; i++)
            {
                if (pa[i] != pb[i]) return pa[i] < pb[i] ? -1 : 1;
            }
            return 0;
        }

        /// <summary>
        /// Reads the release manifest published by the release tool (pushed over SSH to the
        /// "releases" branch of the repo) — no GitHub API, no token, no rate limits:
        ///   https://raw.githubusercontent.com/OWNER/REPO/releases/latest.json
        ///   { "version": "1.1.0", "file": "Clinic-App.exe", "sha256": "...",
        ///     "notes": ["point 1", "point 2"] }
        /// </summary>
        private ReleaseInfo FetchLatestRelease()
        {
            string url = "https://raw.githubusercontent.com/" + RepoOwner + "/" + RepoName + "/refs/heads/releases/latest.json?t=" + DateTime.UtcNow.Ticks;
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UserAgent;
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            string text;
            using (WebResponse resp = req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                text = sr.ReadToEnd();
            }
            JavaScriptSerializer js = new JavaScriptSerializer();
            js.MaxJsonLength = 4 * 1024 * 1024;
            Dictionary<string, object> root = (Dictionary<string, object>)js.DeserializeObject(text);
            ReleaseInfo info = new ReleaseInfo();
            object v;
            if (root.TryGetValue("version", out v) && v != null) info.Version = v.ToString().Trim().TrimStart('v', 'V');
            if (string.IsNullOrEmpty(info.Version)) throw new Exception("latest.json has no version");
            object sha;
            if (root.TryGetValue("sha256", out sha) && sha != null) info.Sha256 = sha.ToString().Trim().ToLowerInvariant();
            string file = AppExeName;
            object f;
            if (root.TryGetValue("file", out f) && f != null && f.ToString().Trim().Length > 0) file = f.ToString().Trim();
            object notesObj;
            if (root.TryGetValue("notes", out notesObj) && notesObj is object[])
            {
                foreach (object o in (object[])notesObj)
                {
                    if (o == null) continue;
                    string s = o.ToString().Trim();
                    if (s.Length > 0) info.Notes.Add(s);
                }
            }
            // Download from the tag-pinned URL (vX.Y.Z): a brand-new path for every release, so
            // raw.githubusercontent's CDN can never hand out the previous version's EXE.
            string tag = "v" + info.Version;
            object tagObj;
            if (root.TryGetValue("tag", out tagObj) && tagObj != null && tagObj.ToString().Trim().Length > 0) tag = tagObj.ToString().Trim();
            info.AssetUrl = "https://raw.githubusercontent.com/" + RepoOwner + "/" + RepoName + "/" + Uri.EscapeDataString(tag) + "/" + file;
            return info;
        }

        private static string Sha256OfFile(string path)
        {
            using (FileStream fs = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder();
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        /// <summary>Hands the release notes to the app: it shows them once on its first run.</summary>
        private void WritePendingNotes(ReleaseInfo latest)
        {
            try
            {
                Dictionary<string, object> payload = new Dictionary<string, object>();
                payload["version"] = latest.Version;
                payload["notes"] = latest.Notes;
                JavaScriptSerializer js = new JavaScriptSerializer();
                File.WriteAllText(Path.Combine(dataDir, "update-notes.json"), js.Serialize(payload), new UTF8Encoding(false));
            }
            catch (Exception ex) { LogError("notes write failed: " + ex.Message); }
        }

        private void Download(string url, string dest, string version)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = UserAgent;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 60000;
            req.AllowAutoRedirect = true;
            using (WebResponse resp = req.GetResponse())
            {
                long total = resp.ContentLength;
                using (Stream input = resp.GetResponseStream())
                using (FileStream output = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] buffer = new byte[65536];
                    long done = 0;
                    int lastPercent = -1;
                    DateTime lastUi = DateTime.MinValue;
                    int n;
                    while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, n);
                        done += n;
                        int percent = total > 0 ? (int)(done * 100 / total) : 0;
                        if (percent != lastPercent && (percent == 100 || (DateTime.UtcNow - lastUi).TotalMilliseconds > 120))
                        {
                            lastPercent = percent;
                            lastUi = DateTime.UtcNow;
                            string text = "Downloading update v" + version + "…  " + percent + "%";
                            if (total > 0)
                            {
                                text += "  (" + (done / 1048576.0).ToString("0.0") + " / " + (total / 1048576.0).ToString("0.0") + " MB)";
                            }
                            SetStatus(text, percent);
                        }
                    }
                }
            }
        }

        private void LaunchAndClose()
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = targetExe;
            psi.WorkingDirectory = dataDir;
            psi.UseShellExecute = true;
            Process.Start(psi);
            Thread.Sleep(200);
            CloseLauncher();
        }

        private void Work()
        {
            try
            {
                // 0) Already running? Bring the existing window to the front instead of starting a second copy.
                Process[] running = Process.GetProcessesByName("Clinic-App");
                bool any = false;
                foreach (Process p in running)
                {
                    any = true;
                    try
                    {
                        if (p.MainWindowHandle != IntPtr.Zero)
                        {
                            ShowWindow(p.MainWindowHandle, 9); // SW_RESTORE
                            SetForegroundWindow(p.MainWindowHandle);
                        }
                    }
                    catch { }
                }
                if (any)
                {
                    SetStatus("Dr. Matthew Clinic is already running.", 100);
                    Thread.Sleep(450);
                    CloseLauncher();
                    return;
                }

                // One-time migration from the old layout (Clinic-App.exe next to the launcher).
                try
                {
                    string legacy = Path.Combine(baseDir, AppExeName);
                    if (!File.Exists(targetExe) && File.Exists(legacy) && !string.Equals(legacy, targetExe, StringComparison.OrdinalIgnoreCase))
                    {
                        File.Move(legacy, targetExe);
                    }
                }
                catch (Exception ex) { LogError("migrate failed: " + ex.Message); }

                string installed = ReadInstalledVersion();
                ReleaseInfo latest = null;
                try { latest = FetchLatestRelease(); }
                catch (Exception ex) { LogError("check failed: " + ex.Message); }

                if (latest == null)
                {
                    if (File.Exists(targetExe))
                    {
                        SetStatus("Couldn't check for updates — starting the current version…", 100);
                        Thread.Sleep(500);
                        LaunchAndClose();
                    }
                    else
                    {
                        ShowError("Couldn't check for updates. Check the internet connection and try again.");
                    }
                    return;
                }

                bool needUpdate = CompareVersions(latest.Version, installed) > 0 || !File.Exists(targetExe);
                if (!needUpdate)
                {
                    SetStatus("Up to date (v" + installed + "). Starting…", 100);
                    Thread.Sleep(350);
                    LaunchAndClose();
                    return;
                }

                if (string.IsNullOrEmpty(latest.AssetUrl))
                {
                    if (File.Exists(targetExe))
                    {
                        SetStatus("The release has no " + AppExeName + " — starting the current version…", 100);
                        Thread.Sleep(600);
                        LaunchAndClose();
                    }
                    else
                    {
                        ShowError("The latest release has no " + AppExeName + " file to download.");
                    }
                    return;
                }

                string tmp = targetExe + ".download";
                try
                {
                    Download(latest.AssetUrl, tmp, latest.Version);
                }
                catch (Exception ex)
                {
                    LogError("download failed: " + ex.Message);
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    if (File.Exists(targetExe))
                    {
                        SetStatus("Update download failed — starting the current version…", 100);
                        Thread.Sleep(900);
                        LaunchAndClose();
                    }
                    else
                    {
                        ShowError("Update download failed. Check the internet connection and try again.");
                    }
                    return;
                }

                // Verify the download against the sha256 from latest.json before touching the app.
                if (!string.IsNullOrEmpty(latest.Sha256))
                {
                    string actual = Sha256OfFile(tmp);
                    if (!string.Equals(actual, latest.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        LogError("sha256 mismatch: expected " + latest.Sha256 + " got " + actual);
                        try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                        if (File.Exists(targetExe))
                        {
                            SetStatus("Update file was corrupted — starting the current version…", 100);
                            Thread.Sleep(900);
                            LaunchAndClose();
                        }
                        else
                        {
                            ShowError("The downloaded update file is corrupted. Try again.");
                        }
                        return;
                    }
                }

                // Replace the app exe (the app is not running — checked at the start).
                try
                {
                    if (File.Exists(targetExe)) File.Delete(targetExe);
                    File.Move(tmp, targetExe);
                }
                catch (Exception ex)
                {
                    LogError("replace failed: " + ex.Message);
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                    if (File.Exists(targetExe))
                    {
                        SetStatus("Couldn't replace " + AppExeName + " — starting the current version…", 100);
                        Thread.Sleep(900);
                        LaunchAndClose();
                    }
                    else
                    {
                        ShowError("Couldn't replace " + AppExeName + ". Close the clinic app and try again.");
                    }
                    return;
                }
                try { File.WriteAllText(versionFile, latest.Version, new UTF8Encoding(false)); } catch { }
                // The app shows these points once, on its first run after the update.
                WritePendingNotes(latest);

                SetStatus("Updated to v" + latest.Version + ". Starting…", 100);
                Thread.Sleep(500);
                LaunchAndClose();
            }
            catch (Exception ex)
            {
                LogError("unexpected: " + ex);
                if (File.Exists(targetExe))
                {
                    try { LaunchAndClose(); return; } catch { }
                }
                ShowError("Something went wrong. Check the internet connection and try again.");
            }
        }
    }
}
