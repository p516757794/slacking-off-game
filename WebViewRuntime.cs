namespace MiniGameWindow
{
    using System;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Net.Http;
    using System.Runtime.InteropServices;
    using System.Security.Cryptography.X509Certificates;
    using System.Threading.Tasks;
    using System.Windows.Forms;
    using Microsoft.Web.WebView2.Core;

    internal static class WebViewRuntime
    {
        private const string BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
        private const string DownloadPage = "https://developer.microsoft.com/microsoft-edge/webview2/#download-section";

        internal static bool EnsureAvailable()
        {
            if (IsAvailable())
                return true;

            using (var dialog = new RuntimeSetupDialog())
                return dialog.ShowDialog() == DialogResult.OK;
        }

        private static bool IsAvailable()
        {
            try
            {
                return !String.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString());
            }
            catch (WebView2RuntimeNotFoundException)
            {
                return false;
            }
        }

        private sealed class RuntimeSetupDialog : Form
        {
            private readonly Label status;
            private readonly Button download;
            private readonly Button later;
            private readonly LinkLabel manual;
            private bool busy;

            internal RuntimeSetupDialog()
            {
                Text = "游戏小窗首次运行";
                AutoScaleMode = AutoScaleMode.Dpi;
                StartPosition = FormStartPosition.CenterScreen;
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = false;
                MinimizeBox = false;
                ClientSize = new Size(416, 166);

                status = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = "缺少 Microsoft Edge WebView2 Runtime。\r\n点击下方按钮即可下载并打开微软官方安装程序。"
                };
                download = new Button { Text = "下载并安装", AutoSize = true };
                download.Click += DownloadAndInstall;
                later = new Button { Text = "稍后", DialogResult = DialogResult.Cancel, AutoSize = true };
                manual = new LinkLabel { Text = "微软官方下载页", AutoSize = true };
                manual.LinkClicked += delegate
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(DownloadPage) { UseShellExecute = true });
                    }
                    catch (Exception error)
                    {
                        status.Text = "无法打开下载页。\r\n" + error.Message;
                    }
                };

                var buttons = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
                    WrapContents = false
                };
                buttons.Controls.Add(download);
                buttons.Controls.Add(later);
                var layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill, Padding = new Padding(14), ColumnCount = 1, RowCount = 3
                };
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                layout.Controls.Add(status, 0, 0);
                layout.Controls.Add(manual, 0, 1);
                layout.Controls.Add(buttons, 0, 2);
                Controls.Add(layout);
                AcceptButton = download;
                CancelButton = later;
            }

            protected override void OnFormClosing(FormClosingEventArgs args)
            {
                if (busy && args.CloseReason == CloseReason.UserClosing)
                    args.Cancel = true;
                base.OnFormClosing(args);
            }

            private async void DownloadAndInstall(object sender, EventArgs args)
            {
                if (busy)
                    return;

                busy = true;
                download.Enabled = later.Enabled = manual.Enabled = false;
                string folder = Path.Combine(Path.GetTempPath(), "MiniGameWindow-WebView2-" + Guid.NewGuid().ToString("N"));
                string installer = Path.Combine(folder, "MicrosoftEdgeWebview2Setup.exe");
                bool installed = false;
                try
                {
                    if (!IsAvailable())
                    {
                        status.Text = "正在从微软下载 WebView2 安装程序…";
                        Directory.CreateDirectory(folder);
                        using (var client = new HttpClient())
                        {
                            client.Timeout = TimeSpan.FromMinutes(2);
                            client.MaxResponseContentBufferSize = 16 * 1024 * 1024;
                            byte[] content = await client.GetByteArrayAsync(BootstrapperUrl);
                            using (var file = File.Open(installer, FileMode.CreateNew))
                                await file.WriteAsync(content, 0, content.Length);
                        }

                        status.Text = "正在验证安装程序的微软数字签名…";
                        await Task.Run(() => VerifyMicrosoftInstaller(installer));
                        status.Text = "请按微软安装程序的提示完成安装…";
                        var start = new ProcessStartInfo(installer, "/install")
                        {
                            UseShellExecute = true,
                            WorkingDirectory = folder
                        };
                        using (var process = Process.Start(start))
                        {
                            if (process == null)
                                throw new InvalidOperationException("无法启动 WebView2 安装程序。");
                            await Task.Run(() => process.WaitForExit());
                            if (!IsAvailable())
                                throw new InvalidOperationException("安装后仍未检测到 WebView2，安装程序退出代码为 " + process.ExitCode + "。");
                        }
                    }
                    installed = true;
                }
                catch (Exception error)
                {
                    status.Text = "WebView2 安装未完成，可重试或从微软官方下载。\r\n" + error.Message;
                }
                finally
                {
                    busy = false;
                    if (!IsDisposed)
                        download.Enabled = later.Enabled = manual.Enabled = true;
                    try
                    {
                        File.Delete(installer);
                        if (Directory.Exists(folder))
                            Directory.Delete(folder);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }

                if (installed && !IsDisposed)
                    DialogResult = DialogResult.OK;
            }
        }

        private static void VerifyMicrosoftInstaller(string path)
        {
            var file = new WinTrustFile
            {
                Size = Marshal.SizeOf(typeof(WinTrustFile)),
                FilePath = path
            };
            IntPtr info = Marshal.AllocHGlobal(file.Size);
            bool initialized = false;
            try
            {
                Marshal.StructureToPtr(file, info, false);
                initialized = true;
                var action = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
                var trust = new WinTrustData
                {
                    Size = Marshal.SizeOf(typeof(WinTrustData)),
                    UiChoice = 2, // WTD_UI_NONE
                    UnionChoice = 1, // WTD_CHOICE_FILE
                    File = info,
                    StateAction = 1, // WTD_STATEACTION_VERIFY
                    ProviderFlags = 0x80 // WTD_REVOCATION_CHECK_CHAIN_EXCLUDE_ROOT
                };
                int result;
                try
                {
                    result = WinVerifyTrust(IntPtr.Zero, ref action, ref trust);
                }
                finally
                {
                    trust.StateAction = 2; // WTD_STATEACTION_CLOSE
                    WinVerifyTrust(IntPtr.Zero, ref action, ref trust);
                }
                if (result != 0)
                    throw new InvalidOperationException("安装程序数字签名验证失败（0x" + result.ToString("X8") + "）。");

                using (var certificate = X509Certificate.CreateFromSignedFile(path))
                using (var signer = new X509Certificate2(certificate))
                {
                    if (!String.Equals(signer.GetNameInfo(X509NameType.SimpleName, false),
                        "Microsoft Corporation", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("安装程序的数字签名发布者不是 Microsoft Corporation。");
                }
            }
            finally
            {
                if (initialized)
                    Marshal.DestroyStructure(info, typeof(WinTrustFile));
                Marshal.FreeHGlobal(info);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WinTrustFile
        {
            internal int Size;
            [MarshalAs(UnmanagedType.LPWStr)]
            internal string FilePath;
            internal IntPtr FileHandle;
            internal IntPtr KnownSubject;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WinTrustData
        {
            internal int Size;
            internal IntPtr PolicyCallbackData;
            internal IntPtr SipClientData;
            internal int UiChoice;
            internal int RevocationChecks;
            internal int UnionChoice;
            internal IntPtr File;
            internal int StateAction;
            internal IntPtr StateData;
            internal IntPtr UrlReference;
            internal int ProviderFlags;
            internal int UiContext;
            internal IntPtr SignatureSettings;
        }

        [DllImport("wintrust.dll", ExactSpelling = true)]
        private static extern int WinVerifyTrust(IntPtr owner, ref Guid action, ref WinTrustData data);
    }
}
