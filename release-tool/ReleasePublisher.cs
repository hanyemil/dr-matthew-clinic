using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Clinic Release Publisher")]
[assembly: System.Reflection.AssemblyDescription("Publishes a new Clinic-App.exe version (with What's-new notes) to GitHub over SSH.")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

namespace ClinicRelease
{
    internal static class Publisher
    {
        public const string RepoOwner = "hanyemil";
        public const string RepoName = "dr-matthew-clinic";
        public const string ReleasesBranch = "releases";
        public const string AppFileName = "Clinic-App.exe";
        public const string RawBase = "https://raw.githubusercontent.com/" + RepoOwner + "/" + RepoName + "/" + ReleasesBranch + "/";
        public const string SshUrl = "git@github.com:" + RepoOwner + "/" + RepoName + ".git";

        public static string NormalizeVersion(string raw)
        {
            if (raw == null) return null;
            string v = raw.Trim().TrimStart('v', 'V').Trim();
            if (!Regex.IsMatch(v, @"^\d+(\.\d+){1,3}$")) return null;
            return v;
        }

        public static int CompareVersions(string a, string b)
        {
            int[] pa = ParseVersion(a);
            int[] pb = ParseVersion(b);
            for (int i = 0; i < 4; i++)
            {
                if (pa[i] != pb[i]) return pa[i] < pb[i] ? -1 : 1;
            }
            return 0;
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

        public static string SuggestNextVersion(string current)
        {
            if (string.IsNullOrEmpty(current)) return "1.0.0";
            int[] p = ParseVersion(current);
            p[2] = p[2] + 1;
            p[3] = 0;
            return p[0] + "." + p[1] + "." + p[2];
        }

        /// <summary>Latest published version from releases/latest.json (null when nothing is published yet).</summary>
        public static string FetchPublishedVersion()
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(RawBase + "latest.json?t=" + DateTime.UtcNow.Ticks);
                req.UserAgent = "ClinicReleaseTool/1.0";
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
                Dictionary<string, object> root = (Dictionary<string, object>)js.DeserializeObject(text);
                object v;
                if (root.TryGetValue("version", out v) && v != null) return v.ToString();
            }
            catch { }
            return null;
        }

        private static string Sha256Hex(string path)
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

        private static string RunGit(string workDir, string arguments, Action<string> log)
        {
            log("git " + arguments);
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = "git";
            psi.Arguments = arguments;
            psi.WorkingDirectory = workDir;
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.StandardOutputEncoding = Encoding.UTF8;
            psi.StandardErrorEncoding = Encoding.UTF8;
            using (Process p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (p.ExitCode != 0)
                {
                    throw new Exception("git " + arguments + " failed: " + (stderr + " " + stdout).Trim());
                }
                return stdout;
            }
        }

        /// <summary>
        /// Publishes a release: builds a fresh single-commit "releases" branch containing
        /// latest.json, CHANGELOG.md and Clinic-App.exe, then force-pushes it to GitHub over SSH.
        /// </summary>
        public static void Publish(string rawVersion, string exePath, IList<string> rawNotes, Action<string> log)
        {
            string version = NormalizeVersion(rawVersion);
            if (version == null) throw new Exception("Version must look like 1.2.3 (numbers and dots).");
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) throw new Exception("App EXE file not found: " + exePath);
            List<string> notes = new List<string>();
            if (rawNotes != null)
            {
                foreach (string n in rawNotes)
                {
                    if (n == null) continue;
                    string s = n.Trim();
                    if (s.Length == 0) continue;
                    // Accept lines that already start with a bullet/dash.
                    s = s.TrimStart('-', '*', '•', ' ').Trim();
                    if (s.Length > 0) notes.Add(s);
                }
            }
            if (notes.Count == 0) throw new Exception("Write at least one point in \"What's new\".");

            string current = FetchPublishedVersion();
            if (current != null)
            {
                log("Current published version: v" + current);
                if (CompareVersions(version, current) <= 0)
                {
                    throw new Exception("Version " + version + " must be greater than the current published version " + current + ".");
                }
            }
            else
            {
                log("No version published yet.");
            }

            string work = Path.Combine(Path.GetTempPath(), "clinic-release-" + Guid.NewGuid().ToString("N").Substring(0, 10));
            Directory.CreateDirectory(work);
            try
            {
                log("Preparing release v" + version + " in " + work);
                RunGit(work, "init -q", log);
                RunGit(work, "remote add origin " + SshUrl, log);
                bool hadBranch = true;
                try { RunGit(work, "fetch -q --depth 1 origin " + ReleasesBranch, log); }
                catch (Exception ex) { hadBranch = false; log("(no previous releases branch: " + ex.Message + ")"); }
                if (hadBranch)
                {
                    try { RunGit(work, "checkout -q FETCH_HEAD -- CHANGELOG.md", log); } catch { }
                }

                string targetExe = Path.Combine(work, AppFileName);
                log("Copying " + exePath);
                File.Copy(exePath, targetExe, true);
                FileInfo fi = new FileInfo(targetExe);
                string sha = Sha256Hex(targetExe);
                string date = DateTime.Now.ToString("yyyy-MM-dd");

                Dictionary<string, object> manifest = new Dictionary<string, object>();
                manifest["version"] = version;
                manifest["tag"] = "v" + version;
                manifest["file"] = AppFileName;
                manifest["sha256"] = sha;
                manifest["size"] = fi.Length;
                manifest["date"] = date;
                manifest["notes"] = notes;
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = 4 * 1024 * 1024;
                File.WriteAllText(Path.Combine(work, "latest.json"), js.Serialize(manifest), new UTF8Encoding(false));

                StringBuilder changelog = new StringBuilder();
                changelog.Append("## v" + version + " — " + date + "\r\n\r\n");
                foreach (string n in notes) changelog.Append("- " + n + "\r\n");
                changelog.Append("\r\n");
                string clPath = Path.Combine(work, "CHANGELOG.md");
                if (File.Exists(clPath)) changelog.Append(File.ReadAllText(clPath));
                else changelog.Append("# Dr. Matthew Clinic — changelog\r\n\r\n");
                File.WriteAllText(clPath, changelog.ToString(), new UTF8Encoding(false));

                log("Staging files (" + notes.Count + " points, " + (fi.Length / 1048576.0).ToString("0.0") + " MB, sha256 " + sha.Substring(0, 12) + "…)");
                RunGit(work, "add -A", log);
                RunGit(work, "-c user.name=\"Clinic Release\" -c user.email=\"hanyemil@users.noreply.github.com\" commit -q -m \"Release v" + version + "\"", log);
                log("Pushing to GitHub over SSH (branch " + ReleasesBranch + ")…");
                RunGit(work, "push -q --force origin HEAD:refs/heads/" + ReleasesBranch, log);
                // Tag the release commit too: the launcher downloads Clinic-App.exe from the
                // tag-pinned raw URL (vX.Y.Z), so a new version can never be served a stale
                // CDN-cached EXE from the branch URL.
                log("Tagging v" + version + "…");
                RunGit(work, "-c user.name=\"Clinic Release\" -c user.email=\"hanyemil@users.noreply.github.com\" tag -a v" + version + " -m \"Release v" + version + "\"", log);
                RunGit(work, "push -q origin refs/tags/v" + version, log);
                log("DONE — v" + version + " is live: " + RawBase + "latest.json");
            }
            finally
            {
                try { Directory.Delete(work, true); } catch { }
            }
        }
    }

    internal sealed class PublisherForm : Form
    {
        private readonly TextBox txtVersion = new TextBox();
        private readonly TextBox txtExe = new TextBox();
        private readonly TextBox txtNotes = new TextBox();
        private readonly TextBox txtLog = new TextBox();
        private readonly Button btnPublish = new Button();
        private readonly Button btnBrowse = new Button();
        private readonly Button btnReload = new Button();
        private readonly Label lblCurrent = new Label();
        private readonly ProgressBar bar = new ProgressBar();
        private int busy = 0;

        public PublisherForm()
        {
            Text = "Clinic Release Publisher";
            ClientSize = new Size(600, 610);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.White;
            Font = new Font("Segoe UI", 9.5f);
            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Label title = new Label();
            title.Text = "Publish a new version";
            title.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
            title.ForeColor = Color.FromArgb(11, 31, 58);
            title.Location = new Point(20, 14);
            title.Size = new Size(560, 32);
            Controls.Add(title);

            lblCurrent.Text = "Current published version: …";
            lblCurrent.ForeColor = Color.FromArgb(90, 100, 120);
            lblCurrent.Location = new Point(22, 50);
            lblCurrent.Size = new Size(556, 20);
            Controls.Add(lblCurrent);

            AddLabel("New version (e.g. 1.0.1)", 82);
            txtVersion.Location = new Point(24, 104);
            txtVersion.Size = new Size(160, 26);
            Controls.Add(txtVersion);

            AddLabel("App EXE to upload", 142);
            txtExe.Location = new Point(24, 164);
            txtExe.Size = new Size(456, 26);
            Controls.Add(txtExe);
            btnBrowse.Text = "Browse…";
            btnBrowse.Location = new Point(488, 162);
            btnBrowse.Size = new Size(88, 29);
            btnBrowse.Click += delegate { BrowseExe(); };
            Controls.Add(btnBrowse);

            AddLabel("What's new — one point per line (the app shows these once on first run after the update)", 206);
            txtNotes.Location = new Point(24, 228);
            txtNotes.Size = new Size(552, 170);
            txtNotes.Multiline = true;
            txtNotes.ScrollBars = ScrollBars.Vertical;
            txtNotes.AcceptsReturn = true;
            Controls.Add(txtNotes);

            btnPublish.Text = "Publish release (SSH)";
            btnPublish.Location = new Point(24, 412);
            btnPublish.Size = new Size(190, 38);
            btnPublish.FlatStyle = FlatStyle.Flat;
            btnPublish.BackColor = Color.FromArgb(18, 92, 70);
            btnPublish.ForeColor = Color.White;
            btnPublish.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            btnPublish.FlatAppearance.BorderSize = 0;
            btnPublish.Click += delegate { StartPublish(); };
            Controls.Add(btnPublish);

            btnReload.Text = "Reload current version";
            btnReload.Location = new Point(224, 414);
            btnReload.Size = new Size(160, 34);
            btnReload.Click += delegate { LoadCurrentVersion(); };
            Controls.Add(btnReload);

            bar.Location = new Point(400, 424);
            bar.Size = new Size(176, 16);
            bar.Style = ProgressBarStyle.Blocks;
            Controls.Add(bar);

            txtLog.Location = new Point(24, 464);
            txtLog.Size = new Size(552, 128);
            txtLog.Multiline = true;
            txtLog.ReadOnly = true;
            txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.FromArgb(246, 248, 251);
            txtLog.Font = new Font("Consolas", 9f);
            Controls.Add(txtLog);
        }

        private void AddLabel(string text, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.ForeColor = Color.FromArgb(40, 50, 70);
            l.Location = new Point(24, y);
            l.Size = new Size(556, 20);
            Controls.Add(l);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (txtExe.Text.Length == 0) txtExe.Text = DefaultExePath();
            LoadCurrentVersion();
        }

        private static string DefaultExePath()
        {
            try
            {
                string toolDir = Path.GetDirectoryName(Application.ExecutablePath);
                string projectRoot = Path.GetDirectoryName(toolDir);
                string built = Path.Combine(projectRoot, "desktop\\src-tauri\\target\\release\\clinic-desktop.exe");
                if (File.Exists(built)) return built;
            }
            catch { }
            try
            {
                string appdata = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "com.btech.clinic\\Clinic-App.exe");
                if (File.Exists(appdata)) return appdata;
            }
            catch { }
            return "";
        }

        private void BrowseExe()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = "Clinic app (Clinic-App.exe)|Clinic-App.exe|Executable (*.exe)|*.exe";
                dlg.Title = "Choose the Clinic-App.exe to upload";
                if (dlg.ShowDialog(this) == DialogResult.OK) txtExe.Text = dlg.FileName;
            }
        }

        private void SetLog(string line)
        {
            if (InvokeRequired) { try { BeginInvoke(new Action<string>(SetLog), line); } catch { } return; }
            txtLog.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line + "\r\n");
        }

        private void LoadCurrentVersion()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            btnReload.Enabled = false;
            lblCurrent.Text = "Current published version: checking…";
            Thread t = new Thread(delegate()
            {
                string current = Publisher.FetchPublishedVersion();
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        lblCurrent.Text = current == null ? "Current published version: (none yet)" : "Current published version: v" + current;
                        txtVersion.Text = Publisher.SuggestNextVersion(current);
                        btnReload.Enabled = true;
                        Interlocked.Exchange(ref busy, 0);
                    }));
                }
                catch { Interlocked.Exchange(ref busy, 0); }
            });
            t.IsBackground = true;
            t.Start();
        }

        private void StartPublish()
        {
            if (Interlocked.CompareExchange(ref busy, 1, 0) != 0) return;
            string version = txtVersion.Text.Trim();
            string exe = txtExe.Text.Trim();
            string[] notes = txtNotes.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            btnPublish.Enabled = false;
            btnBrowse.Enabled = false;
            btnReload.Enabled = false;
            bar.Style = ProgressBarStyle.Marquee;
            bar.MarqueeAnimationSpeed = 30;
            txtLog.AppendText("---- Publishing v" + version + " ----\r\n");
            Thread t = new Thread(delegate()
            {
                try
                {
                    Publisher.Publish(version, exe, notes, SetLog);
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            bar.Style = ProgressBarStyle.Blocks;
                            bar.Value = 100;
                            btnPublish.Enabled = true;
                            btnBrowse.Enabled = true;
                            btnReload.Enabled = true;
                            Interlocked.Exchange(ref busy, 0);
                            MessageBox.Show(this, "Published v" + Publisher.NormalizeVersion(version) + ".\r\n\r\nClinic launchers will download it on their next start and show the What's-new points once.", "Clinic Release Publisher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            txtNotes.Text = "";
                            LoadCurrentVersion();
                        }));
                    }
                    catch { }
                }
                catch (Exception ex)
                {
                    SetLog("ERROR: " + ex.Message);
                    try
                    {
                        BeginInvoke(new Action(delegate
                        {
                            bar.Style = ProgressBarStyle.Blocks;
                            btnPublish.Enabled = true;
                            btnBrowse.Enabled = true;
                            btnReload.Enabled = true;
                            Interlocked.Exchange(ref busy, 0);
                            MessageBox.Show(this, ex.Message, "Publish failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }));
                    }
                    catch { }
                }
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            // CLI mode (for automation): --publish --version 1.0.1 --exe path --notes-file notes.txt
            if (args != null && Array.IndexOf(args, "--publish") >= 0)
            {
                string version = null;
                string exe = null;
                string notesFile = null;
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "--version" && i + 1 < args.Length) version = args[++i];
                    else if (args[i] == "--exe" && i + 1 < args.Length) exe = args[++i];
                    else if (args[i] == "--notes-file" && i + 1 < args.Length) notesFile = args[++i];
                }
                try
                {
                    if (notesFile == null || !File.Exists(notesFile)) throw new Exception("--notes-file is required");
                    List<string> notes = new List<string>(File.ReadAllLines(notesFile, Encoding.UTF8));
                    Publisher.Publish(version, exe, notes, delegate(string line) { Console.WriteLine(line); });
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("ERROR: " + ex.Message);
                    return 1;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new PublisherForm());
            return 0;
        }
    }
}
