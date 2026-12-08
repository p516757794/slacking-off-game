namespace MiniGameWindow
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Runtime.Serialization;
    using System.Runtime.Serialization.Json;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    internal sealed class AppUpdater : IDisposable
    {
        private const string Repository = "p516757794/slacking-off-game";
        private const long MaximumPackageBytes = 256L * 1024 * 1024;
        private readonly Form owner;
        private readonly string folder;
        private readonly string settingsPath;
        private readonly string checkStatePath;
        private DateTime lastCheckUtc;
        private DateTime apiRetryUtc;
        private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        private readonly CancellationToken lifetimeToken;
        private readonly List<ToolStripMenuItem> checks = new List<ToolStripMenuItem>();
        private readonly List<ToolStripMenuItem> startupChoices = new List<ToolStripMenuItem>();
        private bool startupCheck = true;
        private bool checking;
        private bool disposed;

        internal AppUpdater(Form owner, string folder)
        {
            lifetimeToken = lifetime.Token;
            this.owner = owner;
            this.folder = Path.GetDirectoryName(Path.Combine(Path.GetFullPath(folder), "MiniGameWindow.exe"));
            settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MiniGameWindow", "UpdateSettings.txt");
            try
            {
                if (File.Exists(settingsPath)) startupCheck = File.ReadAllText(settingsPath).Trim() != "0";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            checkStatePath = Path.Combine(Path.GetDirectoryName(settingsPath), "UpdateCheckState.txt");
            try
            {
                string[] times = File.ReadAllLines(checkStatePath);
                if (times.Length == 2)
                {
                    lastCheckUtc = ReadTime(times[0]);
                    apiRetryUtc = ReadTime(times[1]);
                    DateTime now = DateTime.UtcNow;
                    if (lastCheckUtc > now) lastCheckUtc = DateTime.MinValue;
                    if (apiRetryUtc > now.AddDays(1)) apiRetryUtc = now.AddHours(1);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal void AddMenu(ContextMenuStrip menu, Action beforeCheck)
        {
            menu.Items.Add(new ToolStripSeparator());
            var check = new ToolStripMenuItem("检查更新 · " + ReleaseVersion.Tag);
            check.Click += delegate { beforeCheck(); CheckAsync(true); };
            checks.Add(check);
            menu.Items.Add(check);
            var automatic = new ToolStripMenuItem("启动时检查更新")
            {
                CheckOnClick = true, Checked = startupCheck
            };
            startupChoices.Add(automatic);
            automatic.CheckedChanged += delegate
            {
                if (startupCheck == automatic.Checked) return;
                bool previous = startupCheck;
                startupCheck = automatic.Checked;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(settingsPath));
                    string temporary = settingsPath + ".tmp";
                    File.WriteAllText(temporary, startupCheck ? "1" : "0", Encoding.ASCII);
                    if (File.Exists(settingsPath)) File.Replace(temporary, settingsPath, null);
                    else File.Move(temporary, settingsPath);
                }
                catch (Exception error)
                {
                    startupCheck = previous;
                    MessageBox.Show(owner, "更新设置保存失败。\r\n" + error.Message, "检查更新");
                }
                foreach (var item in startupChoices) item.Checked = startupCheck;
            };
            menu.Items.Add(automatic);
        }

        internal void CheckOnStartup()
        {
            if (startupCheck && lastCheckUtc <= DateTime.UtcNow.AddHours(-6)) CheckAsync(false);
        }

        private async void CheckAsync(bool manual)
        {
            if (checking || disposed) return;
            checking = true;
            foreach (var item in checks) item.Enabled = false;
            try
            {
                lastCheckUtc = DateTime.UtcNow;
                SaveCheckState();
                Release release = await GetLatestReleaseAsync();
                if (disposed) return;
                if (release == null)
                {
                    foreach (var item in checks) item.Text = "检查更新 · " + ReleaseVersion.Tag;
                    if (manual) MessageBox.Show(owner,
                        "仓库暂未发布正式版本。发布正式 Release 和便携包附件后才能获取更新。", "检查更新");
                    return;
                }
                Version latest;
                if (release == null || release.Draft || release.Prerelease ||
                    !TryVersion(release.Tag, out latest))
                    throw new InvalidDataException("无法读取正式版本信息。");
                Version current;
                if (!TryVersion(ReleaseVersion.Tag, out current))
                    throw new InvalidDataException("当前版本号无效。");
                if (latest <= current)
                {
                    foreach (var item in checks) item.Text = "检查更新 · " + ReleaseVersion.Tag;
                    if (manual) MessageBox.Show(owner, "当前已是最新版本 " + ReleaseVersion.Tag, "检查更新");
                    return;
                }
                foreach (var item in checks) item.Text = "发现新版 " + release.Tag + " · 点击更新";
                if (!manual && (!owner.Visible || owner.WindowState == FormWindowState.Minimized ||
                    Form.ActiveForm != owner)) return;
                string name = "MiniGameWindow-" + release.Tag + "-win-x64.zip";
                var package = (release.Assets ?? new ReleaseAsset[0]).SingleOrDefault(a => a.Name == name);
                var checksum = (release.Assets ?? new ReleaseAsset[0]).SingleOrDefault(a => a.Name == name + ".sha256");
                if (package == null || checksum == null || !IsAssetAddress(package.Url, release.Tag, name) ||
                    !IsAssetAddress(checksum.Url, release.Tag, name + ".sha256"))
                    throw new InvalidDataException("新版尚未提供完整的 Windows x64 便携包和校验文件。");
                using (var dialog = new UpdateDialog(this, release, package, checksum))
                {
                    if (dialog.ShowDialog(owner) == DialogResult.OK && !disposed) owner.Close();
                }
            }
            catch (OperationCanceledException)
            {
                if (manual && !disposed)
                    MessageBox.Show(owner, "检查更新超时，请稍后重试。", "检查更新");
            }
            catch (Exception error)
            {
                if (manual && !disposed)
                    MessageBox.Show(owner, "检查更新失败，可稍后重试。\r\n" + error.Message, "检查更新");
            }
            finally
            {
                checking = false;
                if (!disposed) foreach (var item in checks) item.Enabled = true;
            }
        }

        private static DateTime ReadTime(string text)
        {
            long ticks;
            return Int64.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ticks) &&
                ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks ?
                new DateTime(ticks, DateTimeKind.Utc) : DateTime.MinValue;
        }

        private void SaveCheckState()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(checkStatePath));
                string temporary = checkStatePath + ".tmp";
                File.WriteAllLines(temporary, new[] {
                    lastCheckUtc.Ticks.ToString(CultureInfo.InvariantCulture),
                    apiRetryUtc.Ticks.ToString(CultureInfo.InvariantCulture) }, Encoding.ASCII);
                if (File.Exists(checkStatePath)) File.Replace(temporary, checkStatePath, null);
                else File.Move(temporary, checkStatePath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void RememberApiLimit(HttpResponseMessage response)
        {
            DateTime now = DateTime.UtcNow;
            apiRetryUtc = now.AddHours(1);
            IEnumerable<string> values;
            long seconds;
            if (response.Headers.TryGetValues("X-RateLimit-Reset", out values) &&
                Int64.TryParse(values.FirstOrDefault(), out seconds) && seconds > 0 && seconds < 253402300799L)
                apiRetryUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(seconds);
            var retry = response.Headers.RetryAfter;
            if (retry != null)
            {
                if (retry.Date.HasValue && retry.Date.Value.UtcDateTime > apiRetryUtc)
                    apiRetryUtc = retry.Date.Value.UtcDateTime;
                if (retry.Delta.HasValue && retry.Delta.Value > TimeSpan.Zero &&
                    retry.Delta.Value <= TimeSpan.FromDays(1) && now.Add(retry.Delta.Value) > apiRetryUtc)
                    apiRetryUtc = now.Add(retry.Delta.Value);
            }
            if (apiRetryUtc < now.AddMinutes(1)) apiRetryUtc = now.AddMinutes(1);
            if (apiRetryUtc > now.AddDays(1)) apiRetryUtc = now.AddDays(1);
            SaveCheckState();
        }

        private async Task<Release> GetLatestReleaseAsync()
        {
            lifetimeToken.ThrowIfCancellationRequested();
            using (var client = CreateClient(true))
            {
                if (DateTime.UtcNow >= apiRetryUtc)
                {
                    try
                    {
                        using (var response = await client.GetAsync("https://api.github.com/repos/" +
                            Repository + "/releases/latest", lifetimeToken))
                        {
                            if (response.StatusCode == HttpStatusCode.NotFound) return null;
                            if (response.StatusCode == HttpStatusCode.Forbidden || (int)response.StatusCode == 429)
                                RememberApiLimit(response);
                            else
                            {
                                response.EnsureSuccessStatusCode();
                                using (var stream = await response.Content.ReadAsStreamAsync())
                                    return ReadJson<Release>(stream);
                            }
                        }
                    }
                    catch (HttpRequestException) { }
                    catch (OperationCanceledException)
                    {
                        if (lifetimeToken.IsCancellationRequested) throw;
                    }
                }
                lifetimeToken.ThrowIfCancellationRequested();
                // The public latest redirect does not consume the REST API quota.
                using (var response = await client.GetAsync("https://github.com/" + Repository +
                    "/releases/latest", lifetimeToken))
                {
                    Uri address = response.RequestMessage.RequestUri;
                    string root = "/" + Repository + "/releases";
                    if (address.Scheme != Uri.UriSchemeHttps || address.Host != "github.com")
                        throw new InvalidDataException("更新服务返回了无法识别的地址。");
                    if (response.StatusCode == HttpStatusCode.Forbidden || (int)response.StatusCode == 429)
                        throw new HttpRequestException("GitHub 暂时限制访问，请稍后重试。");
                    if (response.StatusCode == HttpStatusCode.NotFound &&
                        address.AbsolutePath.TrimEnd('/') == root + "/latest") return null;
                    response.EnsureSuccessStatusCode();
                    if (address.AbsolutePath.TrimEnd('/') == root) return null;
                    string prefix = root + "/tag/";
                    string tag = address.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal) ?
                        address.AbsolutePath.Substring(prefix.Length) : null;
                    Version version;
                    if (!TryVersion(tag, out version))
                        throw new InvalidDataException("无法读取正式版本信息。");
                    string name = "MiniGameWindow-" + tag + "-win-x64.zip";
                    string download = "https://github.com/" + Repository + "/releases/download/" + tag + "/";
                    return new Release {
                        Tag = tag,
                        Notes = "已找到正式版本 " + tag + "。更新说明：\r\n" + address.AbsoluteUri,
                        Assets = new[] {
                            new ReleaseAsset { Name = name, Url = download + name },
                            new ReleaseAsset { Name = name + ".sha256", Url = download + name + ".sha256" } }
                    };
                }
            }
        }

        private static void EnsureAssetResponse(HttpResponseMessage response)
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new InvalidDataException("新版尚未提供完整的 Windows x64 便携包和校验文件。");
            response.EnsureSuccessStatusCode();
        }

        private static bool TryVersion(string tag, out Version version)
        {
            version = null;
            return tag != null && Regex.IsMatch(tag, @"\Av[0-9]+\.[0-9]+\.[0-9]+\z") &&
                Version.TryParse(tag.Substring(1), out version);
        }

        private static bool IsAssetAddress(string address, string tag, string name)
        {
            return address == "https://github.com/" + Repository + "/releases/download/" + tag + "/" + name;
        }

        private static HttpClient CreateClient(bool checkingRelease = false)
        {
            var client = new HttpClient { Timeout = checkingRelease ? TimeSpan.FromSeconds(20) : TimeSpan.FromMinutes(5) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("MiniGameWindow/" + ReleaseVersion.Tag.Substring(1));
            return client;
        }

        private static T ReadJson<T>(Stream stream)
        {
            return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream);
        }

        private static string HashFile(string path)
        {
            using (var hash = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        private static bool IsFlatFileName(string name)
        {
            return !String.IsNullOrWhiteSpace(name) && name == Path.GetFileName(name) &&
                name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 && name != "." && name != ".." &&
                !name.EndsWith(".") && !name.EndsWith(" ");
        }

        private static void ExtractPackage(string archive, string payload, string version)
        {
            Directory.CreateDirectory(payload);
            using (var zip = ZipFile.OpenRead(archive))
            {
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long expandedBytes = 0;
                foreach (var entry in zip.Entries)
                {
                    if (!IsFlatFileName(entry.FullName) || !names.Add(entry.FullName) ||
                        ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000)
                        throw new InvalidDataException("便携包文件结构无效。");
                    expandedBytes += entry.Length;
                    if (expandedBytes > MaximumPackageBytes || names.Count > 128)
                        throw new InvalidDataException("便携包超出支持的大小。");
                    entry.ExtractToFile(Path.Combine(payload, entry.FullName));
                }
            }
            PackageManifest manifest;
            using (var stream = File.OpenRead(Path.Combine(payload, "update-manifest.json")))
                manifest = ReadJson<PackageManifest>(stream);
            if (manifest == null || manifest.Version != version || manifest.Files == null ||
                manifest.Files.Length == 0)
                throw new InvalidDataException("便携包版本清单无效。");
            var expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.Files)
            {
                if (!IsFlatFileName(file.Name) || file.Name == "update-manifest.json" ||
                    !expected.Add(file.Name) || file.Hash == null || !Regex.IsMatch(file.Hash, @"\A[0-9a-f]{64}\z"))
                    throw new InvalidDataException("便携包文件清单无效。");
                string path = Path.Combine(payload, file.Name);
                if (!File.Exists(path) || new FileInfo(path).Length != file.Size || HashFile(path) != file.Hash)
                    throw new InvalidDataException("文件校验失败：" + file.Name);
            }
            string[] required = { "MiniGameWindow.exe", "MiniGameWindow.exe.config", "Apply-Update.ps1",
                "Microsoft.Web.WebView2.Core.dll", "Microsoft.Web.WebView2.WinForms.dll", "WebView2Loader.dll",
                "Show4399Game.js", "Show4399Login.js", "Show4399FlashGame.js", "Hide4399GameAds.js", "ShowDouyin.js" };
            if (required.Any(name => !expected.Contains(name)) ||
                Directory.GetFiles(payload).Length != expected.Count + 1 ||
                FileVersionInfo.GetVersionInfo(Path.Combine(payload, "MiniGameWindow.exe")).FileVersion !=
                    version.Substring(1) + ".0")
                throw new InvalidDataException("便携包文件不完整或程序版本不匹配。");
        }

        private bool IsPortable
        {
            get
            {
                return String.Equals(Process.GetCurrentProcess().MainModule.FileName,
                    Path.Combine(folder, "MiniGameWindow.exe"), StringComparison.OrdinalIgnoreCase);
            }
        }

        private void StartReplacement(string stage, string version)
        {
            string helper = Path.Combine(folder, "Apply-Update.ps1");
            if (!File.Exists(helper)) throw new FileNotFoundException("缺少更新程序，请重新解压便携包。", helper);
            string helperCopy = Path.Combine(stage, "Apply-Update.ps1");
            File.Copy(helper, helperCopy);
            using (var process = Process.GetCurrentProcess())
            {
                var plan = new UpdatePlan
                {
                    InstallPath = folder, ParentId = process.Id, Version = version,
                    ParentStartTicks = process.StartTime.ToUniversalTime().Ticks.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                };
                string planPath = Path.Combine(stage, "plan.json");
                using (var stream = File.Create(planPath))
                    new DataContractJsonSerializer(typeof(UpdatePlan)).WriteObject(stream, plan);
                string powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
                    @"WindowsPowerShell\v1.0\powershell.exe");
                using (var helperProcess = Process.Start(new ProcessStartInfo(powershell,
                    "-NoProfile -ExecutionPolicy Bypass -File \"" + helperCopy + "\" -PlanPath \"" + planPath + "\"")
                    { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden }))
                {
                    if (helperProcess == null) throw new IOException("无法启动更新程序。");
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { lifetime.Cancel(); }
            finally { lifetime.Dispose(); }
        }

        private sealed class UpdateDialog : Form
        {
            private readonly AppUpdater updater;
            private readonly Release release;
            private readonly ReleaseAsset package;
            private readonly ReleaseAsset checksum;
            private readonly Label status;
            private readonly ProgressBar progress;
            private readonly Button update;
            private readonly Button later;
            private readonly CancellationTokenSource cancel = new CancellationTokenSource();
            private bool downloading;
            private bool closeRequested;
            private bool handedOff;

            internal UpdateDialog(AppUpdater updater, Release release, ReleaseAsset package, ReleaseAsset checksum)
            {
                this.updater = updater;
                this.release = release;
                this.package = package;
                this.checksum = checksum;
                Text = "游戏小窗 · 发现新版";
                StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ClientSize = new Size(420, 310);
                AutoScaleMode = AutoScaleMode.Dpi;
                BackColor = WindowCaptionBar.ToolbarBackground;
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12),
                    ColumnCount = 1, RowCount = 4 };
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
                status = new Label { AutoSize = true, Dock = DockStyle.Fill, MaximumSize = new Size(390, 0),
                    Text = ReleaseVersion.Tag + " → " + release.Tag +
                        (updater.IsPortable ? "\r\n下载完成后可退出并重启更新。" :
                            "\r\n当前从源码启动，可下载便携包后解压使用。") };
                var notes = new TextBox { Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
                    ScrollBars = ScrollBars.Vertical, Text = release.Notes ?? "此版本未提供更新说明。",
                    BackColor = BackColor, BorderStyle = BorderStyle.FixedSingle };
                progress = new ProgressBar { Dock = DockStyle.Fill, Visible = false };
                update = new Button { Text = updater.IsPortable ? "下载更新" : "下载便携包", AutoSize = true };
                update.Click += Download;
                later = new Button { Text = "稍后", AutoSize = true };
                later.Click += delegate { Close(); };
                var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
                buttons.Controls.Add(update);
                buttons.Controls.Add(later);
                layout.Controls.Add(status, 0, 0);
                layout.Controls.Add(notes, 0, 1);
                layout.Controls.Add(progress, 0, 2);
                layout.Controls.Add(buttons, 0, 3);
                Controls.Add(layout);
                FormClosing += delegate(object sender, FormClosingEventArgs e)
                {
                    if (downloading) { e.Cancel = true; closeRequested = true; cancel.Cancel(); }
                };
            }

            private async void Download(object sender, EventArgs args)
            {
                string savePath = null;
                if (!updater.IsPortable)
                {
                    using (var picker = new SaveFileDialog { FileName = package.Name,
                        Filter = "ZIP 压缩包|*.zip", OverwritePrompt = true })
                    {
                        if (picker.ShowDialog(this) != DialogResult.OK) return;
                        savePath = picker.FileName;
                    }
                }
                downloading = true;
                update.Enabled = false;
                later.Text = "取消";
                progress.Visible = true;
                progress.Style = ProgressBarStyle.Blocks;
                progress.Value = 0;
                string stage = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MiniGameWindow", "Updates", Guid.NewGuid().ToString("N"));
                try
                {
                    Directory.CreateDirectory(stage);
                    string archive = Path.Combine(stage, package.Name);
                    using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token, updater.lifetimeToken))
                    using (var client = CreateClient())
                    {
                        linked.CancelAfter(TimeSpan.FromMinutes(5));
                        var token = linked.Token;
                        string hashText;
                        using (var response = await client.GetAsync(checksum.Url, token))
                        {
                            EnsureAssetResponse(response);
                            hashText = await response.Content.ReadAsStringAsync();
                        }
                        var match = Regex.Match(hashText.Trim(), @"\A(?<hash>[0-9a-fA-F]{64})\s+\*?" +
                            Regex.Escape(package.Name) + @"\z");
                        if (!match.Success) throw new InvalidDataException("校验文件格式无效。");
                        using (var response = await client.GetAsync(package.Url, HttpCompletionOption.ResponseHeadersRead, token))
                        {
                            EnsureAssetResponse(response);
                            long total = response.Content.Headers.ContentLength ?? package.Size;
                            if (total < 0 || total > MaximumPackageBytes || package.Size < 0 ||
                                package.Size > MaximumPackageBytes)
                                throw new InvalidDataException("便携包大小无效。");
                            progress.Style = total > 0 ? ProgressBarStyle.Blocks : ProgressBarStyle.Marquee;
                            using (var input = await response.Content.ReadAsStreamAsync())
                            using (var output = File.Create(archive))
                            {
                                var buffer = new byte[81920];
                                long received = 0;
                                int count;
                                while ((count = await input.ReadAsync(buffer, 0, buffer.Length, token)) > 0)
                                {
                                    received += count;
                                    if (received > MaximumPackageBytes)
                                        throw new InvalidDataException("便携包超过大小限制。");
                                    await output.WriteAsync(buffer, 0, count, token);
                                    if (total > 0) progress.Value = (int)Math.Min(100, received * 100 / total);
                                    status.Text = "正在下载 " + release.Tag + " · " + (total > 0 ?
                                        progress.Value + "%" : (received / 1024) + " KB");
                                }
                                if (received == 0 || (package.Size > 0 && received != package.Size) ||
                                    (total > 0 && received != total))
                                    throw new InvalidDataException("下载文件不完整，请重试。");
                            }
                        }
                        status.Text = "正在校验更新包…";
                        await Task.Run(delegate
                        {
                            token.ThrowIfCancellationRequested();
                            if (HashFile(archive) != match.Groups["hash"].Value.ToLowerInvariant())
                                throw new InvalidDataException("下载文件校验失败，请重试。");
                            ExtractPackage(archive, Path.Combine(stage, "payload"), release.Tag);
                            token.ThrowIfCancellationRequested();
                        }, token);
                        if (savePath != null)
                        {
                            string temporary = savePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                            try
                            {
                                File.Copy(archive, temporary);
                                if (File.Exists(savePath)) File.Replace(temporary, savePath, null);
                                else File.Move(temporary, savePath);
                            }
                            finally { if (File.Exists(temporary)) File.Delete(temporary); }
                            status.Text = "便携包已保存，完整解压后运行 MiniGameWindow.exe。";
                            update.Visible = false;
                            return;
                        }
                        if (MessageBox.Show(this, "更新包已下载并通过校验。现在退出小窗并安装 " + release.Tag +
                            " 吗？\r\n正在进行的游戏和视频会关闭。", "安装更新",
                            MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                        {
                            status.Text = "已取消安装，可稍后重新更新。";
                            return;
                        }
                        updater.StartReplacement(stage, release.Tag);
                        handedOff = true;
                    }
                }
                catch (OperationCanceledException) { status.Text = "下载已取消或超时，可稍后重试。"; }
                catch (Exception error) { status.Text = "更新失败，可重试。\r\n" + error.Message; }
                finally
                {
                    downloading = false;
                    progress.Style = ProgressBarStyle.Blocks;
                    update.Enabled = true;
                    later.Text = "关闭";
                    if (!handedOff)
                    {
                        // Only this operation's generated staging directory is removed.
                        try { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    if (handedOff) DialogResult = DialogResult.OK;
                    if (handedOff || closeRequested) Close();
                }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) cancel.Dispose();
                base.Dispose(disposing);
            }
        }

        [DataContract]
        internal sealed class Release
        {
            [DataMember(Name = "tag_name")] public string Tag { get; set; }
            [DataMember(Name = "body")] public string Notes { get; set; }
            [DataMember(Name = "draft")] public bool Draft { get; set; }
            [DataMember(Name = "prerelease")] public bool Prerelease { get; set; }
            [DataMember(Name = "assets")] public ReleaseAsset[] Assets { get; set; }
        }

        [DataContract]
        internal sealed class ReleaseAsset
        {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "browser_download_url")] public string Url { get; set; }
            [DataMember(Name = "size")] public long Size { get; set; }
        }

        [DataContract]
        internal sealed class PackageManifest
        {
            [DataMember(Name = "version")] public string Version { get; set; }
            [DataMember(Name = "files")] public PackageFile[] Files { get; set; }
        }

        [DataContract]
        internal sealed class PackageFile
        {
            [DataMember(Name = "name")] public string Name { get; set; }
            [DataMember(Name = "sha256")] public string Hash { get; set; }
            [DataMember(Name = "size")] public long Size { get; set; }
        }

        [DataContract]
        internal sealed class UpdatePlan
        {
            [DataMember(Name = "installPath")] public string InstallPath { get; set; }
            [DataMember(Name = "parentId")] public int ParentId { get; set; }
            [DataMember(Name = "parentStartTicks")] public string ParentStartTicks { get; set; }
            [DataMember(Name = "version")] public string Version { get; set; }
        }
    }
}
