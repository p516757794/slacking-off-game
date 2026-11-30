namespace MiniGameWindow
{
    using System;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Windows.Forms;
    using Microsoft.Web.WebView2.Core;
    using Microsoft.Web.WebView2.WinForms;

    internal sealed class DouyinView : UserControl
    {
        private const string ListAddress = "https://www.douyin.com/jingxuan";
        private const string SearchAddress = "https://www.douyin.com/search/";
        private const string MainHost = "www.douyin.com";
        private const int SetCueBanner = 0x1501;
        private const string AccountMessagePrefix = "douyin-account:";
        private readonly string profilePath;
        private readonly string scriptPath;
        private readonly Panel content;
        private readonly TableLayoutPanel toolbar;
        private readonly Label status;
        private readonly TextBox searchBox;
        private readonly Button searchButton;
        private readonly Button login;
        private readonly Label accountName;
        private WebView2 browser;
        private string lastListAddress = ListAddress;
        private ulong? navigationId;
        private bool starting;
        private bool active;
        private bool loadFailed;

        internal DouyinView(string profilePath, string scriptPath)
        {
            this.profilePath = profilePath;
            this.scriptPath = scriptPath;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            toolbar = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty,
                Padding = new Padding(8, 3, 8, 3), BackColor = WindowCaptionBar.ToolbarBackground,
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 82));
            toolbar.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));

            var searchBackground = SystemInformation.HighContrast
                ? SystemColors.Window : Color.FromArgb(247, 244, 239);
            var searchField = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0), BackColor = searchBackground,
                ColumnCount = 2, RowCount = 1
            };
            searchField.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            searchField.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 27));
            searchField.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            searchBox = new TextBox
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(7, 0, 0, 0),
                BorderStyle = BorderStyle.None, BackColor = searchBackground,
                ForeColor = SystemInformation.HighContrast ? SystemColors.WindowText : WindowCaptionBar.ToolbarText,
                AccessibleName = "搜索抖音视频", MaxLength = 120
            };
            searchBox.HandleCreated += delegate
            {
                SendMessageW(searchBox.Handle, SetCueBanner, IntPtr.Zero, searchBox.AccessibleName);
            };
            searchBox.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.KeyCode == Keys.Enter)
                {
                    args.SuppressKeyPress = true;
                    SearchVideos();
                }
            };
            searchButton = WindowCaptionBar.CreateToolbarButton(String.Empty, searchBackground);
            searchButton.AccessibleName = "搜索";
            searchButton.Enabled = false;
            searchButton.Paint += DrawSearchIcon;
            searchButton.Click += delegate { SearchVideos(); };
            login = WindowCaptionBar.CreateToolbarButton("登录抖音", toolbar.BackColor);
            login.Enabled = false;
            login.Click += OpenLogin;
            var account = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            accountName = new Label
            {
                Dock = DockStyle.Fill, Visible = false, AutoEllipsis = true, UseMnemonic = false,
                Padding = new Padding(3, 0, 4, 0), TextAlign = ContentAlignment.MiddleRight,
                ForeColor = WindowCaptionBar.ToolbarText
            };
            account.Controls.Add(login);
            account.Controls.Add(accountName);
            searchField.Controls.Add(searchBox, 0, 0);
            searchField.Controls.Add(searchButton, 1, 0);
            toolbar.Controls.Add(searchField, 0, 0);
            toolbar.Controls.Add(account, 1, 0);

            status = new Label
            {
                Dock = DockStyle.Fill, AutoSize = true, Visible = false,
                Margin = new Padding(8, 0, 8, 3), TextAlign = ContentAlignment.MiddleLeft
            };
            status.TextChanged += delegate { status.Visible = status.Text.Length != 0; };
            content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            layout.Controls.Add(toolbar, 0, 0);
            layout.Controls.Add(status, 0, 1);
            layout.Controls.Add(content, 0, 2);
            Controls.Add(layout);
        }

        private static void DrawSearchIcon(object sender, PaintEventArgs args)
        {
            var button = (Button)sender;
            int size = Math.Max(6, Math.Min(button.Width, button.Height) / 3);
            int left = (button.Width - size) / 2 - 1;
            int top = (button.Height - size) / 2 - 1;
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(button.Enabled ? button.ForeColor : SystemColors.GrayText, 1.4f))
            {
                args.Graphics.DrawEllipse(pen, left, top, size, size);
                args.Graphics.DrawLine(pen, left + size - 1, top + size - 1, left + size + 3, top + size + 3);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern IntPtr SendMessageW(IntPtr window, int message, IntPtr wParam, string text);

        internal event EventHandler PageChanged;

        internal bool CanReturnToList
        {
            get
            {
                Uri source;
                var core = browser == null ? null : browser.CoreWebView2;
                return core != null && TryGetDouyinAddress(core.Source, out source) && !IsList(source);
            }
        }

        internal void BackToList()
        {
            if (browser != null && browser.CoreWebView2 != null)
                browser.CoreWebView2.Navigate(lastListAddress);
        }

        private void SearchVideos()
        {
            if (!searchButton.Enabled || browser == null || browser.CoreWebView2 == null)
                return;

            string keyword = searchBox.Text.Trim();
            if (keyword.Length == 0)
            {
                browser.CoreWebView2.Navigate(ListAddress);
                return;
            }

            if (keyword == "." || keyword == "..")
            {
                status.Text = "请输入视频关键词。";
                return;
            }

            string escapedKeyword;
            try
            {
                escapedKeyword = Uri.EscapeDataString(keyword);
            }
            catch (UriFormatException)
            {
                status.Text = "搜索词包含无法识别的字符。";
                return;
            }

            browser.CoreWebView2.Navigate(SearchAddress + escapedKeyword + "?type=video");
        }

        internal async void Open()
        {
            active = true;
            if (starting)
                return;

            if (browser != null)
            {
                var existing = browser.CoreWebView2;
                existing.IsMuted = false;
                if (loadFailed)
                    BackToList();
                return;
            }

            starting = true;
            status.Text = "正在打开抖音…";
            WebView2 view = null;
            try
            {
                view = new WebView2
                {
                    Dock = DockStyle.Fill,
                    CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = profilePath }
                };
                browser = view;
                content.Controls.Add(view);
                await view.EnsureCoreWebView2Async(null);
                if (IsDisposed || Disposing)
                    return;

                var core = view.CoreWebView2;
                core.Settings.IsWebMessageEnabled = true;
                core.WebMessageReceived += OnAccountMessage;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.IsMuted = !active;
                core.LaunchingExternalUriScheme += delegate(object sender, CoreWebView2LaunchingExternalUriSchemeEventArgs args)
                {
                    args.Cancel = true;
                };
                core.NewWindowRequested += OnNewWindowRequested;
                core.NavigationStarting += OnNavigationStarting;
                core.NavigationCompleted += OnNavigationCompleted;
                core.SourceChanged += OnSourceChanged;

                string script = File.ReadAllText(scriptPath, Encoding.GetEncoding(936));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
                if (IsDisposed || Disposing)
                    return;

                core.IsMuted = !active;
                view.ZoomFactor = 0.7;
                core.Navigate(ListAddress);
            }
            catch (Exception)
            {
                if (IsDisposed || Disposing)
                    return;
                browser = null;
                if (view != null)
                {
                    content.Controls.Remove(view);
                    view.Dispose();
                }
                status.Text = "抖音加载失败，可切换窗口后重试。";
            }
            finally
            {
                starting = false;
            }
        }

        internal void DeactivateView()
        {
            active = false;
            if (browser != null && browser.CoreWebView2 != null)
                browser.CoreWebView2.IsMuted = true;
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs args)
        {
            args.Handled = true;
            Uri destination;
            if (!active || !TryGetDouyinAddress(args.Uri, out destination))
                return;

            var core = (CoreWebView2)sender;
            BeginInvoke(new Action(delegate
            {
                if (active && !IsDisposed && !Disposing)
                    core.Navigate(destination.AbsoluteUri);
            }));
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs args)
        {
            Uri destination;
            if (!TryGetDouyinAddress(args.Uri, out destination))
            {
                args.Cancel = true;
                return;
            }

            navigationId = args.NavigationId;
            loadFailed = false;
            searchButton.Enabled = false;
            login.Enabled = false;
            status.Text = "正在加载…";
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs args)
        {
            if (args.NavigationId != navigationId)
                return;

            navigationId = null;
            Uri source;
            var core = (CoreWebView2)sender;
            loadFailed = !args.IsSuccess || !TryGetDouyinAddress(core.Source, out source);
            status.Text = loadFailed ? "抖音页面加载失败，可切换窗口后重试。" : String.Empty;
            RefreshPage(core);
        }

        private void OnSourceChanged(object sender, CoreWebView2SourceChangedEventArgs args)
        {
            RefreshPage((CoreWebView2)sender);
        }

        private void RefreshPage(CoreWebView2 core)
        {
            Uri source;
            bool isDouyin = TryGetDouyinAddress(core.Source, out source);
            if (isDouyin && IsList(source))
                lastListAddress = source.AbsoluteUri;

            toolbar.Visible = loadFailed || !isDouyin || !IsPlayback(source);
            searchButton.Enabled = !navigationId.HasValue;
            login.Enabled = !navigationId.HasValue && !loadFailed && isDouyin && source.IdnHost == MainHost;
            var changed = PageChanged;
            if (changed != null)
                changed(this, EventArgs.Empty);
        }

        private void OnAccountMessage(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            Uri source;
            Uri page;
            var core = (CoreWebView2)sender;
            if (!TryGetDouyinAddress(args.Source, out source) || source.IdnHost != MainHost ||
                !TryGetDouyinAddress(core.Source, out page) || source != page)
                return;

            string message;
            try
            {
                message = args.TryGetWebMessageAsString();
            }
            catch (ArgumentException)
            {
                return;
            }

            if (message == null || !message.StartsWith(AccountMessagePrefix, StringComparison.Ordinal) ||
                message.Length > AccountMessagePrefix.Length + 200)
                return;

            string nickname = message.Substring(AccountMessagePrefix.Length).Trim();
            accountName.Text = nickname;
            accountName.Visible = nickname.Length > 0;
            login.Visible = nickname.Length == 0;
        }

        private async void OpenLogin(object sender, EventArgs args)
        {
            if (browser == null || browser.CoreWebView2 == null)
                return;

            var core = browser.CoreWebView2;
            string address = core.Source;
            login.Enabled = false;
            string message;
            try
            {
                string result = await core.ExecuteScriptAsync(
                    "typeof window.miniGameWindowDouyinLogin === 'function' && window.miniGameWindowDouyinLogin()");
                message = result == "true" ? String.Empty : "抖音页面未提供登录入口。";
            }
            catch (Exception)
            {
                message = "抖音登录入口暂不可用，请稍后重试。";
            }

            if (!IsDisposed && !Disposing && browser != null && core == browser.CoreWebView2 && core.Source == address)
            {
                status.Text = message;
                RefreshPage(core);
            }
        }

        private static bool TryGetDouyinAddress(string address, out Uri uri)
        {
            return Uri.TryCreate(address, UriKind.Absolute, out uri) &&
                uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
                (uri.IdnHost == "douyin.com" || uri.IdnHost.EndsWith(".douyin.com", StringComparison.Ordinal));
        }

        private static bool HasVideoModal(Uri uri)
        {
            // The curated feed opens a video overlay using modal_id without changing the path.
            foreach (var parameter in uri.Query.TrimStart('?').Split('&'))
            {
                if (parameter.StartsWith("modal_id=", StringComparison.Ordinal) && parameter.Length > "modal_id=".Length)
                    return true;
            }
            return false;
        }

        private static bool IsPlayback(Uri uri)
        {
            return uri.IdnHost == MainHost &&
                (HasVideoModal(uri) || uri.AbsolutePath.StartsWith("/video/", StringComparison.Ordinal) ||
                 uri.AbsolutePath.StartsWith("/note/", StringComparison.Ordinal));
        }

        private static bool IsList(Uri uri)
        {
            if (uri.IdnHost != MainHost || HasVideoModal(uri))
                return false;

            string path = uri.AbsolutePath;
            return path == "/" || path == "/jingxuan" || path.StartsWith("/jingxuan/", StringComparison.Ordinal) ||
                path == "/search" || path.StartsWith("/search/", StringComparison.Ordinal);
        }
    }
}
