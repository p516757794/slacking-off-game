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
        private bool windowMuted = true;
        private bool windowHidden;
        private bool pageHasToolbar = true;
        private bool portrait;
        private bool singleCard;
        private bool inlineCard;
        private Uri previewAddress;
        private int linkRequest;
        private bool MainViewMuted
        {
            get { return windowMuted || windowHidden || !active || (singleCard && !inlineCard); }
        }
        private WebView2 cardPlayer;
        private bool playerInitialized;
        private ulong? cardNavigation;
        private bool startupRetried;
        private bool cardMayAutoplay;
        private bool cardPointerInside;

        internal void SetPlaybackPointerInside(bool inside)
        {
            if (cardPointerInside == inside) return;
            cardPointerInside = inside;
            if (browser != null && browser.CoreWebView2 != null) SendCardPointer(browser.CoreWebView2);
            if (playerInitialized && cardPlayer != null)
                SendCardPointer(cardPlayer.CoreWebView2);
        }

        private void SendCardPointer(CoreWebView2 core)
        {
            try { core.PostWebMessageAsString(cardPointerInside ? "mini-card:pointer-in" : "mini-card:pointer-out"); }
            catch (InvalidOperationException) { }
            catch (COMException) { }
        }
        private string cardVideoId;
        private string preferredCardId;
        private string pageScript;

        internal void SetSingleCard(bool enabled)
        {
            singleCard = enabled;
            inlineCard = false;
            CloseCardPlayer();
            var core = browser == null ? null : browser.CoreWebView2;
            if (core == null) return;
            Uri page;
            preferredCardId = null;
            if (enabled && TryGetDouyinAddress(core.Source, out page) && (IsPlayback(page) || page == previewAddress))
            {
                inlineCard = true;
                var match = System.Text.RegularExpressions.Regex.Match(page.PathAndQuery,
                    @"(?:/(?:video|note)/|[?&]modal_id=)([0-9]{6,22})(?=[/?&#]|$)");
                if (match.Success) preferredCardId = match.Groups[1].Value;
            }
            SendLayout(core);
            core.IsMuted = MainViewMuted;
            if (enabled) BeginInvoke(new Action(delegate
            {
                // The title-bar menu temporarily owns focus. Return the wheel to the active view.
                if (IsDisposed || Disposing || !singleCard || !active || windowHidden || !Visible ||
                    Form.ActiveForm != FindForm() || browser == null) return;
                if (cardPlayer == null && browser.CanFocus) browser.Focus();
            }));
        }

        internal void SetPortrait(bool enabled)
        {
            portrait = enabled;
            if (browser != null && browser.CoreWebView2 != null)
                SendLayout(browser.CoreWebView2);
        }

        private void SendLayout(CoreWebView2 core)
        {
            try
            {
                Uri page;
                if (TryGetDouyinAddress(core.Source, out page) && page.IdnHost == MainHost)
                {
                    core.PostWebMessageAsString(portrait ? "mini-douyin:portrait" : "mini-douyin:auto");
                    core.PostWebMessageAsString(singleCard ? "mini-card:on:" + preferredCardId : "mini-card:off");
                }
            }
            catch (InvalidOperationException) { }
            catch (COMException) { }
        }

        internal bool DraggingSearchSelection
        {
            get { return searchBox.Capture && (Control.MouseButtons & MouseButtons.Left) != 0; }
        }
        internal Control Toolbar { get { return toolbar; } }
        internal bool PageHasToolbar { get { return pageHasToolbar && previewAddress == null && cardVideoId == null; } }

        internal void SetWindowAudio(bool muted, bool hidden)
        {
            bool justHidden = hidden && !windowHidden;
            windowMuted = muted;
            windowHidden = hidden;
            if (justHidden) cardMayAutoplay = false;
            var core = browser == null ? null : browser.CoreWebView2;
            if (core == null)
                return;
            core.IsMuted = MainViewMuted;
            var playback = cardPlayer == null ? null : cardPlayer.CoreWebView2;
            if (playback != null)
            {
                playback.IsMuted = windowMuted || windowHidden || !active;
                if (justHidden) PauseMedia(playback);
            }
            if (justHidden)
                PauseMedia(core);
        }

        private static async void PauseMedia(CoreWebView2 core)
        {
            try
            {
                await core.ExecuteScriptAsync("window.miniGameWindowPauseMedia && window.miniGameWindowPauseMedia()");
            }
            catch (InvalidOperationException) { }
            catch (COMException) { }
        }
        private bool loadFailed;

        internal DouyinView(string profilePath, string scriptPath)
        {
            this.profilePath = profilePath;
            this.scriptPath = scriptPath;

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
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

            var searchBackground = WindowCaptionBar.FieldBackground;
            var searchField = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0), BackColor = searchBackground,
                ColumnCount = 2, RowCount = 1
            };
            WindowSurface.Group(searchField);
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
            var account = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = toolbar.BackColor };
            WindowSurface.Group(account);
            accountName = new Label
            {
                Dock = DockStyle.Fill, Visible = false, AutoEllipsis = true, UseMnemonic = false,
                Padding = new Padding(4, 0, 4, 0), TextAlign = ContentAlignment.MiddleCenter,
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
            layout.Controls.Add(status, 0, 0);
            layout.Controls.Add(content, 0, 1);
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
                return cardVideoId != null || previewAddress != null || (core != null && TryGetDouyinAddress(core.Source, out source) && !IsList(source));
            }
        }

        internal void BackToList()
        {
            if (cardVideoId != null || inlineCard)
            {
                inlineCard = false;
                CloseCardPlayer();
                browser.CoreWebView2.IsMuted = MainViewMuted;
                browser.CoreWebView2.PostWebMessageAsString("mini-card:cover");
                RefreshPage(browser.CoreWebView2);
                return;
            }
            if (browser != null && browser.CoreWebView2 != null)
            {
                if (previewAddress != null)
                    browser.CoreWebView2.PostWebMessageAsString("mini-douyin:close-preview");
                else
                    browser.CoreWebView2.Navigate(lastListAddress);
            }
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
                existing.IsMuted = MainViewMuted;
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
                core.WebMessageReceived += OnPageMessage;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.IsMuted = windowMuted || windowHidden || !active;
                core.LaunchingExternalUriScheme += delegate(object sender, CoreWebView2LaunchingExternalUriSchemeEventArgs args)
                {
                    args.Cancel = true;
                };
                core.NewWindowRequested += OnNewWindowRequested;
                core.NavigationStarting += OnNavigationStarting;
                core.NavigationCompleted += OnNavigationCompleted;
                core.SourceChanged += OnSourceChanged;

                pageScript = File.ReadAllText(scriptPath, Encoding.GetEncoding(936));
                await core.AddScriptToExecuteOnDocumentCreatedAsync(pageScript);
                if (IsDisposed || Disposing)
                    return;

                core.IsMuted = MainViewMuted;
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
            string from = core.Source;
            bool userClick = args.IsUserInitiated;
            int request = ++linkRequest;
            BeginInvoke(new Action(async delegate
            {
                if (request != linkRequest || !active || IsDisposed || Disposing || browser == null) return;
                bool main = browser.CoreWebView2 == core;
                if (!main && (cardPlayer == null || cardPlayer.CoreWebView2 != core)) return;
                if (main && userClick && IsPlayback(destination) && core.Source == from)
                {
                    // A new-window link is opened in this view, so the normal document referrer can be empty.
                    string address = destination.GetComponents(UriComponents.AbsoluteUri, UriFormat.UriEscaped);
                    string encoded = Convert.ToBase64String(Encoding.ASCII.GetBytes(address));
                    try { await core.ExecuteScriptAsync("window.miniWindowConfirmLink && window.miniWindowConfirmLink(atob('" + encoded + "'))"); }
                    catch (InvalidOperationException) { }
                    catch (COMException) { }
                }
                if (request != linkRequest || !active || IsDisposed || Disposing || browser == null ||
                    (main ? browser.CoreWebView2 != core : cardPlayer == null || cardPlayer.CoreWebView2 != core)) return;
                if (core.Source == from) core.Navigate(destination.AbsoluteUri);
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
            if (!args.IsSuccess && args.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled)
            {
                status.Text = String.Empty;
                RefreshPage(core);
                return;
            }
            loadFailed = !args.IsSuccess || !TryGetDouyinAddress(core.Source, out source);
            status.Text = loadFailed ? "抖音页面加载失败，可切换窗口后重试。" : String.Empty;
            if (windowHidden)
                PauseMedia(core);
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
            if (previewAddress != null && (!isDouyin || source != previewAddress)) previewAddress = null;
            if (inlineCard && previewAddress == null && (!isDouyin || !IsPlayback(source)))
            {
                inlineCard = false;
                core.IsMuted = MainViewMuted;
            }
            if (isDouyin && IsList(source))
                lastListAddress = source.AbsoluteUri;

            pageHasToolbar = loadFailed || !isDouyin || !IsPlayback(source);
            searchButton.Enabled = !navigationId.HasValue;
            login.Enabled = !navigationId.HasValue && !loadFailed && isDouyin && source.IdnHost == MainHost;
            var changed = PageChanged;
            if (changed != null)
                changed(this, EventArgs.Empty);
        }

        private void OnPageMessage(object sender, CoreWebView2WebMessageReceivedEventArgs args)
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

            if (message == "mini-douyin:preview-open" || message == "mini-douyin:preview-closed")
            {
                previewAddress = message == "mini-douyin:preview-open" && IsList(page) ? page : null;
                RefreshPage(core);
                return;
            }
            const string playPrefix = "mini-card:play:";
            if (singleCard && active && !windowHidden && message != null && message.StartsWith(playPrefix, StringComparison.Ordinal))
            {
                string id = message.Substring(playPrefix.Length);
                if (System.Text.RegularExpressions.Regex.IsMatch(id, @"\A[0-9]{6,22}\z"))
                    OpenCardPlayer(id);
                return;
            }
            if (singleCard && active && !windowHidden && cardPlayer == null &&
                message == "mini-card:return-list" && (IsPlayback(page) || page == previewAddress))
            {
                if (page == previewAddress) core.PostWebMessageAsString("mini-douyin:close-preview");
                else core.Navigate(lastListAddress);
                return;
            }
            if (singleCard && (message == "mini-card:inline" || message == "mini-card:background"))
            {
                inlineCard = message == "mini-card:inline" && (IsPlayback(page) || page == previewAddress) && cardPlayer == null;
                core.IsMuted = MainViewMuted;
                return;
            }
            if (message == "mini-douyin:layout?")
            {
                SendLayout(core);
                SendCardPointer(core);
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

        private void CloseCardPlayer()
        {
            var old = cardPlayer;
            cardPlayer = null;
            cardVideoId = null;
            playerInitialized = false;
            cardNavigation = null;
            if (old == null) return;
            content.Controls.Remove(old);
            old.Dispose();
        }

        private async void OpenCardPlayer(string id)
        {
            var list = browser.CoreWebView2;
            if (cardVideoId == id) return;
            cardVideoId = id;
            cardNavigation = null;
            startupRetried = false;
            inlineCard = false;
            list.IsMuted = MainViewMuted;
            cardMayAutoplay = active && !windowHidden;
            // Keep the list alive for previous cards, lazy loading and an instant return.
            browser.BringToFront();
            RefreshPage(list);
            var view = cardPlayer;
            try
            {
                if (view == null)
                {
                    view = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
                    cardPlayer = view;
                    content.Controls.Add(view);
                    browser.BringToFront();
                    await view.EnsureCoreWebView2Async(list.Environment);
                    if (view != cardPlayer || IsDisposed) return;
                    var playerCore = view.CoreWebView2;
                    playerCore.Settings.AreDefaultContextMenusEnabled = false;
                    playerCore.Settings.IsWebMessageEnabled = true;
                    playerCore.NewWindowRequested += OnNewWindowRequested;
                    playerCore.LaunchingExternalUriScheme += delegate(object s, CoreWebView2LaunchingExternalUriSchemeEventArgs e) { e.Cancel = true; };
                    string navigatingId = null;
                    playerCore.NavigationStarting += delegate(object s, CoreWebView2NavigationStartingEventArgs e)
                    {
                        Uri target;
                        if (!TryGetDouyinAddress(e.Uri, out target)) { e.Cancel = true; return; }
                        cardNavigation = e.NavigationId;
                        navigatingId = IsCardPage(target, cardVideoId) ? cardVideoId : null;
                    };
                    playerCore.WebMessageReceived += OnCardPlayerMessage;
                    playerCore.NavigationCompleted += delegate(object s, CoreWebView2NavigationCompletedEventArgs e)
                    {
                        if (view != cardPlayer || cardNavigation != e.NavigationId) return;
                        if (windowHidden) PauseMedia(playerCore);
                        if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                        {
                            if (navigatingId == null) { view.BringToFront(); return; }
                            var error = e.WebErrorStatus;
                            bool transient = error == CoreWebView2WebErrorStatus.Timeout || error == CoreWebView2WebErrorStatus.ConnectionReset ||
                                error == CoreWebView2WebErrorStatus.ConnectionAborted || error == CoreWebView2WebErrorStatus.CannotConnect ||
                                error == CoreWebView2WebErrorStatus.HostNameNotResolved || error == CoreWebView2WebErrorStatus.ServerUnreachable ||
                                error == CoreWebView2WebErrorStatus.Disconnected;
                            HandleCardFailure(view, navigatingId, e.NavigationId, transient);
                        }
                        else if (e.IsSuccess)
                        {
                            Uri site;
                            if (TryGetDouyinAddress(playerCore.Source, out site) &&
                                (site.IdnHost != MainHost || !site.AbsolutePath.StartsWith("/video/", StringComparison.Ordinal)))
                                view.BringToFront();
                        }
                    };
                    await playerCore.AddScriptToExecuteOnDocumentCreatedAsync("window.miniDouyinCardPlayer = true;\n" + pageScript);
                    if (view != cardPlayer || IsDisposed) return;
                    view.ZoomFactor = browser.ZoomFactor;
                    playerInitialized = true;
                }
                if (!playerInitialized) return; // The initial continuation opens the most recently requested card.
                var core = view.CoreWebView2;
                core.IsMuted = windowMuted || windowHidden || !active;
                core.Navigate("https://www.douyin.com/video/" + cardVideoId);
            }
            catch (Exception)
            {
                if (view == cardPlayer && !IsDisposed) CardPlaybackFailed();
            }
        }

        private void HandleCardFailure(WebView2 view, string id, ulong? navigation, bool retryStartup)
        {
            if (!navigation.HasValue || IsDisposed || Disposing) return;
            BeginInvoke(new Action(delegate
            {
                if (IsDisposed || Disposing || cardPlayer != view || cardVideoId != id || cardNavigation != navigation) return;
                if (retryStartup && !startupRetried && active && !windowHidden && cardMayAutoplay)
                {
                    startupRetried = true;
                    cardNavigation = null;
                    try
                    {
                        view.CoreWebView2.Navigate("https://www.douyin.com/video/" + id);
                        return;
                    }
                    catch (InvalidOperationException) { }
                    catch (COMException) { }
                }
                CardPlaybackFailed();
            }));
        }

        private static bool IsCardPage(Uri page, string id)
        {
            if (id == null || page.IdnHost != MainHost) return false;
            string path = page.AbsolutePath.TrimEnd('/');
            string modalId = GetVideoModalId(page);
            return (path == "/video/" + id || path == "/note/" + id) && (modalId == null || modalId == id);
        }

        private void CardPlaybackFailed()
        {
            string failedId = cardVideoId;
            CloseCardPlayer();
            if (failedId == null || browser == null || browser.CoreWebView2 == null) return;
            browser.CoreWebView2.PostWebMessageAsString("mini-card:failed:" + failedId);
            RefreshPage(browser.CoreWebView2);
        }

        private void OnCardPlayerMessage(object sender, CoreWebView2WebMessageReceivedEventArgs args)
        {
            var view = cardPlayer;
            if (!singleCard || !active || view == null || view.CoreWebView2 != sender || browser == null) return;
            Uri page, source;
            var core = view.CoreWebView2;
            if (!TryGetDouyinAddress(args.Source, out source) || source.IdnHost != MainHost ||
                !TryGetDouyinAddress(core.Source, out page) || page != source || !IsCardPage(page, cardVideoId)) return;
            string msg;
            try { msg = args.TryGetWebMessageAsString(); }
            catch (ArgumentException) { return; }
            if (msg == "mini-card:can-play?")
            {
                core.PostWebMessageAsString("mini-card:owner:" + cardVideoId);
                core.PostWebMessageAsString(cardMayAutoplay && !windowHidden ? "mini-card:autoplay" : "mini-card:pause");
            }
            else if (msg == "mini-card:ready")
            {
                if (windowHidden) PauseMedia(core);
                bool focusPlayer = !windowHidden && Form.ActiveForm == FindForm() && browser.ContainsFocus;
                view.BringToFront();
                if (focusPlayer && view.CanFocus) view.Focus();
                SendCardPointer(core);
            }
            else if (msg == "mini-card:media-error" || msg == "mini-card:startup-error")
                HandleCardFailure(view, cardVideoId, cardNavigation, msg == "mini-card:startup-error");
            else if (!windowHidden && (msg == "mini-card:next" || msg == "mini-card:previous"))
                browser.CoreWebView2.PostWebMessageAsString(msg);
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

        private static string GetVideoModalId(Uri uri)
        {
            // The curated feed opens a video overlay using modal_id without changing the path.
            foreach (var parameter in uri.Query.TrimStart('?').Split('&'))
            {
                if (parameter.StartsWith("modal_id=", StringComparison.Ordinal) && parameter.Length > "modal_id=".Length)
                    return parameter.Substring("modal_id=".Length);
            }
            return null;
        }

        private static bool IsPlayback(Uri uri)
        {
            return uri.IdnHost == MainHost &&
                (GetVideoModalId(uri) != null || uri.AbsolutePath.StartsWith("/video/", StringComparison.Ordinal) ||
                 uri.AbsolutePath.StartsWith("/note/", StringComparison.Ordinal));
        }

        private static bool IsList(Uri uri)
        {
            if (uri.IdnHost != MainHost || GetVideoModalId(uri) != null)
                return false;

            string path = uri.AbsolutePath;
            return path == "/" || path == "/jingxuan" || path.StartsWith("/jingxuan/", StringComparison.Ordinal) ||
                path == "/search" || path.StartsWith("/search/", StringComparison.Ordinal) ||
                path.StartsWith("/user/", StringComparison.Ordinal) || path.StartsWith("/collection/", StringComparison.Ordinal) ||
                path.StartsWith("/mix/", StringComparison.Ordinal) || path.StartsWith("/series/", StringComparison.Ordinal);
        }
    }
}
