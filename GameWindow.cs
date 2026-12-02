using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace MiniGameWindow
{
    public sealed class GameWindow : Form
    {
        private const string GamePageBaseAddress = "https://www.4399.com/flash/";
        private const string FishingGamePage = "62436.htm";
        private const string GameSiteOrigin = "https://www.4399.com/";
        private const string FishingFrameAddress = "https://s1.4399.com/4399swf/upload_swf/ftp10/fanyiss/20130503/2/jifen2.htm";
        private const string H5EntryPattern = @"(?:index(?:_https)?|game)\.html?";
        private const string H5ServerPattern = @"(?:s1|sda|szhong|sxiao)\.4399\.com";
        private const string FlashFrameSuffix = ".mini-game-window.html";
        private const string LegacyFlashCheckAddress = "https://www.4399.com/jss/flashopen1.js";
        private const string StandaloneFlashCheckAddress = "https://www.4399.com/jss/flashopen_cpp.js";
        private const string GamePlaySuffixPattern = @"_[1-4]";
        private const string GamePagePattern = @"(?<id>[1-9][0-9]{0,9})(?:" + GamePlaySuffixPattern + @")?\.htm";
        private const int MaxGamePageBytes = 1024 * 1024;
        private const string CatalogImageBaseAddress = "https://imga999.5054399.com/upload_pic/";
        private const string CatalogPageAddress = "https://www.4399.com/special/285_n_";
        private const int FirstCatalogPage = 2;
        private const int CatalogBatchSize = 30;
        private const string SearchPageAddress = "https://so2.4399.com/search/search.php?sort=rel&k=";
        private const string Login4399Address = "https://my.4399.com/account/login";
        private const string LoginRequiredText = "请登录4399";
        private const string BlankPageAddress = "about:blank";
        private const string WindowCaption = "游戏小窗";
        private const string DouyinCaption = "抖音小窗";
        private const string BackCaption = "← 返回  |  ";
        private const string SwitchCaption = "切换窗口  |  ";
        private const int GameIconSize = 32;
        private const int CaptionHit = 2;
        private const int FirstSizingHit = 10;
        private const int LastSizingHit = 18;
        private const int NonClientDoubleClickMessage = 0x00A3;
        private const int RestoreWindow = 9;
        private const int WindowCaptionStyle = 0x00C00000;
        private const int WindowSizingFrameStyle = 0x00040000;
        private const int WindowMinimizeStyle = 0x00020000;
        private const int WindowMaximizeStyle = 0x00010000;

        private static readonly CatalogCategory[] CatalogCategories =
        {
            new CatalogCategory("塔防", 59, true),
            new CatalogCategory("策略", 8),
            new CatalogCategory("双人", 1, true),
            new CatalogCategory("益智", 5),
            new CatalogCategory("动作", 2),
            new CatalogCategory("冒险", 6),
            new CatalogCategory("射击", 4),
            new CatalogCategory("经营", 49),
            new CatalogCategory("休闲", 12),
            new CatalogCategory("体育", 3),
            new CatalogCategory("过关", 90, true),
            new CatalogCategory("棋牌", 7),
            new CatalogCategory("敏捷", 11),
            new CatalogCategory("装扮", 16),
            new CatalogCategory("儿童", 13),
            new CatalogCategory("搞笑", 1),
            new CatalogCategory("综合", 9)
        };

        private static readonly Dictionary<string, string> FlashAssetServers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "server.js", "s1.4399.com" },
            { "server2.js", "s7.4399.com" },
            { "server3.js", "nitrome.com.4399.com" },
            { "server4.js", "s8.4399.com" },
            { "server5.js", "s5.4399.com" },
            { "server8.js", "flashs1.4399.com" },
            { "server9.js", "s2.4399.com" },
            { "server10.js", "s6.4399.com" },
            { "server11.js", "s4.4399.com" },
            { "server12.js", "sbig.4399.com" },
            { "serversda.js", "sda.4399.com" },
            { "serverszhong.js", "szhong.4399.com" },
            { "serversxiao.js", "sxiao.4399.com" },
            { "s15.js", "s15.4399.com" }
        };

        private static readonly int[] OpacityPercentages = { 100, 90, 80, 70, 60, 50, 40, 30, 20 };

        private readonly string gameListPath;
        private readonly string coverCachePath;
        private readonly SemaphoreSlim coverSlots = new SemaphoreSlim(4);
        private readonly string browserDataPath;
        private readonly string gameViewScriptPath;
        private readonly string flashGameScriptPath;
        private readonly string gameAdScriptPath;
        private readonly string loginViewScriptPath;
        private readonly TableLayoutPanel library;
        private readonly Panel player;
        private readonly DouyinView douyin;
        private readonly WindowCaptionBar captionBar;
        private readonly ContextMenuStrip opacityMenu;
        private readonly Label pageStatus;
        private readonly Label homeStatus;
        private readonly Button loginButton;
        private readonly Button importButton;
        private readonly FlowLayoutPanel tiles;
        private readonly ContextMenuStrip gameMenu;
        private readonly GameEntry[] defaultGames;
        private readonly GameEntry[] importCatalog;
        private List<GameEntry> games;
        private bool gameListReadable = true;
        private Button selectedHomeButton;
        private string requestedPageAddress;
        private string loadedPageAddress;
        private string loadedFlashAsset;
        private ulong? navigationId;
        private WebView2 browser;
        private bool loginOpenedManually;
        private WindowShortcuts shortcuts;
        private bool openingPage;
        private bool showingDouyin;
        private bool resumeGamePlayer;
        private FormWindowState expandedState = FormWindowState.Normal;

        public static void Run(string folder)
        {
            using (var singleInstance = new Mutex(false, @"Local\MiniGameWindow.v1"))
            {
                try
                {
                    if (!singleInstance.WaitOne(0))
                    {
                        MessageBox.Show("游戏小窗已打开。可以从任务栏恢复窗口。", "游戏小窗");
                        return;
                    }
                }
                catch (AbandonedMutexException)
                {
                    // 上次退出时未释放互斥锁，本次已取得所有权。
                }

                try
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    if (!WebViewRuntime.EnsureAvailable())
                        return;
                    using (var window = new GameWindow(folder))
                        Application.Run(window);
                }
                finally
                {
                    singleInstance.ReleaseMutex();
                }
            }
        }

        private GameWindow(string folder)
        {
            var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiniGameWindow");
            gameListPath = Path.Combine(appData, "GameList.tsv");
            coverCachePath = Path.Combine(appData, "Icons");
            browserDataPath = Path.Combine(appData, "WebView2");
            gameViewScriptPath = Path.Combine(folder, "Show4399Game.js");
            flashGameScriptPath = Path.Combine(folder, "Show4399FlashGame.js");
            gameAdScriptPath = Path.Combine(folder, "Hide4399GameAds.js");
            loginViewScriptPath = Path.Combine(folder, "Show4399Login.js");
            Text = SwitchCaption + WindowCaption;
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.None;
            Size = new Size(440, 325);
            MinimumSize = new Size(300, 240);
            AutoScaleMode = AutoScaleMode.Dpi;
            BackColor = Color.FromArgb(241, 244, 238);
            Opacity = 0.50;

            library = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = BackColor
            };
            library.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            library.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            library.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var libraryBar = new Panel
            {
                Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(8, 2, 8, 2),
                BackColor = WindowCaptionBar.ToolbarBackground
            };
            loginButton = WindowCaptionBar.CreateToolbarButton("登录4399", libraryBar.BackColor);
            loginButton.Dock = DockStyle.Right;
            loginButton.Width = 70;
            loginButton.Click += delegate
            {
                loginOpenedManually = true;
                OpenPage(loginButton, Login4399Address);
            };
            var clearButton = WindowCaptionBar.CreateToolbarButton("清除后台", libraryBar.BackColor);
            clearButton.Dock = DockStyle.Left;
            clearButton.Width = 66;
            clearButton.Click += delegate { ClearGameBackground(); };
            importButton = WindowCaptionBar.CreateToolbarButton("导入4399游戏", libraryBar.BackColor);
            importButton.Dock = DockStyle.Right;
            importButton.Width = 90;
            importButton.Click += delegate { ShowImportDialog(); };
            homeStatus = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, AutoEllipsis = true,
                ForeColor = WindowCaptionBar.ToolbarText
            };
            libraryBar.Controls.Add(homeStatus);
            libraryBar.Controls.Add(clearButton);
            libraryBar.Controls.Add(importButton);
            libraryBar.Controls.Add(loginButton);
            library.Controls.Add(libraryBar, 0, 0);

            tiles = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill, AutoScroll = true, WrapContents = true, Margin = Padding.Empty,
                BackColor = BackColor, Padding = new Padding(8)
            };

            gameMenu = new ContextMenuStrip();
            var pinItem = gameMenu.Items.Add("置顶", null, delegate { TogglePinnedGame(gameMenu.SourceControl as Button); });
            gameMenu.Items.Add("从列表移除", null, delegate { RemoveGame(gameMenu.SourceControl as Button); });
            gameMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                var tile = gameMenu.SourceControl as Button;
                args.Cancel = !gameListReadable || tile == null;
                if (!args.Cancel)
                    pinItem.Text = ((GameEntry)tile.Tag).IsPinned ? "取消置顶" : "置顶";
            };
            Disposed += delegate { gameMenu.Dispose(); };

            defaultGames = new[]
            {
                new GameEntry("植物大战\n僵尸H5", "242044_3.htm",
                    keywords: "塔防 策略 植物 僵尸 初代", thumbnail: CatalogImageBaseAddress + "2024/6/27/4399_11154408081.jpg"),
                new GameEntry("杂交植物\n大战僵尸", "249857_3.htm",
                    keywords: "塔防 策略 植物 僵尸 杂交版", thumbnail: CatalogImageBaseAddress + "2025/4/10/4399_15275235777.jpg"),
                new GameEntry("植物大战\n僵尸3D版", "256363_2.htm",
                    keywords: "塔防 策略 植物 僵尸 3D", thumbnail: CatalogImageBaseAddress + "2025/11/21/4399_14393013314.jpg"),
                new GameEntry("双人植物\n大战僵尸", "234553_2.htm",
                    keywords: "塔防 策略 植物 僵尸 双人", thumbnail: CatalogImageBaseAddress + "2023/5/31/4399_16360281202.jpg"),
                new GameEntry("超级植物\n僵尸大战", "249442_3.htm",
                    keywords: "塔防 策略 植物 僵尸", thumbnail: CatalogImageBaseAddress + "2025/3/25/4399_14582905249.jpg"),
                new GameEntry("皇城突袭H5", "219311_4.htm",
                    keywords: "塔防 策略 皇家守卫军 王国保卫战", thumbnail: CatalogImageBaseAddress + "2021/4/6/4399_17354634008.jpg"),
                new GameEntry("美食大战\n老鼠H5", "195383_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2018/2/5/4399_15485211172.jpg"),
                new GameEntry("小怪兽塔防\n2H5", "226311_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2013/1/8/4399_08383847771.jpg"),
                new GameEntry("皇家攻防战\n2H5", "226947_3.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2015/6/21/4399_10523264809.jpg"),
                new GameEntry("猫咪王国\n保卫战", "225879_2.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2022/3/7/4399_15493063883.jpg")
            };
            importCatalog = defaultGames.Concat(new[]
            {
                new GameEntry("塔防争霸", "259682_3.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2026/4/11/4399_11490362234.jpg"),
                new GameEntry("合成植物\n大战僵尸", "249364_4.htm",
                    keywords: "塔防 策略 植物 僵尸 合成", thumbnail: CatalogImageBaseAddress + "2025/3/21/4399_14572876245.jpg"),
                new GameEntry("格鲁夫村的\n守卫者H5", "226946_2.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2012/6/29/4399_13385768767.jpg"),
                new GameEntry("格鲁夫村的\n守卫者2H5", "226315_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2014/11/26/4399_13500286300.jpg"),
                new GameEntry("格鲁夫村的\n守卫者3H5", "225448_3.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2015/8/28/4399_10334847926.jpg"),
                new GameEntry("基地超强防御", "241505_3.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2024/6/3/4399_14110025462.jpg"),
                new GameEntry("坦克大塔防", "228004_2.htm",
                    keywords: "塔防 策略 坦克", thumbnail: CatalogImageBaseAddress + "2022/6/23/4399_15524482469.jpg"),
                new GameEntry("陷阱塔防大师", "228952_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2022/8/8/4399_19142975594.jpg"),
                new GameEntry("皇家攻防战H5", "225673_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2013/10/16/4399_17084552860.jpg"),
                new GameEntry("全民塔防大战", "226741_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2022/4/18/4399_19290435822.jpg"),
                new GameEntry("猫猫塔防", "226806_2.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2022/4/20/4399_19153382172.jpg"),
                new GameEntry("正常的塔防游戏", "218055_2.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2021/1/28/4399_11180353564.jpg"),
                new GameEntry("怪物塔防战争", "218699_2.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2021/3/5/4399_16212258026.jpg"),
                new GameEntry("转动塔防", "219308_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2021/4/6/4399_16564766939.jpg"),
                new GameEntry("塔防别嚣张", "220264_2.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2021/5/29/4399_15520251642.jpg"),
                new GameEntry("塔防我最强", "221357_4.htm",
                    keywords: "塔防 策略", thumbnail: CatalogImageBaseAddress + "2021/7/19/4399_15284809881.jpg"),
                new GameEntry("你没玩过的植物大战僵尸考古版", "222584_3.htm",
                    keywords: "植物 僵尸 考古版", thumbnail: CatalogImageBaseAddress + "2021/9/15/4399_14041239923.jpg"),
                new GameEntry("宠物连连看\n3.1H5", "231124_4.htm",
                    keywords: "益智 休闲 消除", thumbnail: CatalogImageBaseAddress + "2022/11/25/4399_16433324267.jpg"),
                new GameEntry("果蔬连连看H5", "231169_3.htm",
                    keywords: "益智 休闲 消除", thumbnail: CatalogImageBaseAddress + "2022/11/28/4399_17094489826.jpg"),
                new GameEntry("蜡笔小新钓鱼", FishingGamePage,
                    keywords: "休闲 儿童 钓鱼 Flash", thumbnail: CatalogImageBaseAddress + "2011/6/29/4399_17211351069.jpg"),
                new GameEntry("割绳子H5版", "142014_2.htm",
                    keywords: "益智 休闲 解谜", thumbnail: CatalogImageBaseAddress + "2014/8/14/4399_13551073446.jpg"),
                new GameEntry("小鳄鱼爱洗澡H5", "234480_4.htm",
                    keywords: "益智 休闲 解谜", thumbnail: CatalogImageBaseAddress + "2023/5/27/4399_10474252932.jpg"),
                new GameEntry("黄金矿工\n双人版H5", "232532_3.htm",
                    keywords: "双人 休闲", thumbnail: CatalogImageBaseAddress + "2023/2/15/4399_19272548526.jpg"),
                new GameEntry("冰娃与火娃7", "260704_4.htm",
                    keywords: "双人 冒险 闯关 冰火人", thumbnail: CatalogImageBaseAddress + "2026/5/8/4399_11155209277.jpg"),
                new GameEntry("火柴人打羽毛球3H5", "230745_3.htm",
                    keywords: "双人 体育", thumbnail: CatalogImageBaseAddress + "2022/11/8/4399_15212732746.jpg")
            }).ToArray();
            games = LoadGameList();
            foreach (var game in games.OrderByDescending(entry => entry.IsPinned))
                tiles.Controls.Add(CreateLibraryTile(game));
            selectedHomeButton = tiles.Controls.OfType<Button>().FirstOrDefault();
            library.Controls.Add(tiles, 0, 1);

            player = new Panel
            {
                Dock = DockStyle.Fill, Visible = false,
                Margin = Padding.Empty, BackColor = Color.FromArgb(27, 18, 6)
            };
            pageStatus = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.White, Visible = false
            };
            player.Controls.Add(pageStatus);
            var content = new Panel { Dock = DockStyle.Fill };
            content.Controls.Add(player);
            content.Controls.Add(library);

            douyin = new DouyinView(Path.Combine(appData, "DouyinWebView2"), Path.Combine(folder, "ShowDouyin.js"))
            {
                Dock = DockStyle.Fill, Visible = false
            };
            douyin.PageChanged += delegate
            {
                if (showingDouyin)
                    UpdateWindowCaption();
            };
            content.Controls.Add(douyin);

            int initialOpacity = (int)Math.Round(Opacity * 100);
            opacityMenu = new ContextMenuStrip();
            foreach (int percent in OpacityPercentages)
            {
                var item = new ToolStripMenuItem(percent + "%") { Tag = percent, Checked = percent == initialOpacity };
                item.Click += delegate { SetWindowOpacity((int)item.Tag); };
                opacityMenu.Items.Add(item);
            }
            Disposed += delegate { opacityMenu.Dispose(); };
            captionBar = new WindowCaptionBar(this, GoBack, SwitchWindow,
                SetWindowOpacity, position => opacityMenu.Show(position), initialOpacity);
            Controls.Add(content);
            Controls.Add(captionBar);
            UpdateWindowCaption();
        }

        private Button CreateGameTile(GameEntry game)
        {
            var font = new Font("Microsoft YaHei UI", 8.25F, FontStyle.Regular);
            var tile = new Button
            {
                Text = game.DisplayCaption, AccessibleName = game.DisplayCaption.Replace("\n", ""),
                AutoEllipsis = true, UseMnemonic = false,
                Tag = game,
                Width = 76, Height = 74, Margin = new Padding(2),
                Image = CreateDefaultGameIcon(), TextImageRelation = TextImageRelation.ImageAboveText,
                ImageAlign = ContentAlignment.MiddleCenter, TextAlign = ContentAlignment.MiddleCenter,
                Font = font, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false,
                Cursor = Cursors.Hand, BackColor = Color.White, ForeColor = Color.FromArgb(33, 55, 42)
            };
            tile.FlatAppearance.BorderColor = Color.FromArgb(215, 226, 215);
            tile.FlatAppearance.MouseOverBackColor = Color.FromArgb(232, 243, 231);
            tile.FlatAppearance.MouseDownBackColor = Color.FromArgb(219, 236, 221);
            tile.Disposed += delegate
            {
                if (tile.Image != null)
                    tile.Image.Dispose();
                font.Dispose();
            };
            return tile;
        }

        private Button CreateLibraryTile(GameEntry game)
        {
            var tile = CreateGameTile(game);
            tile.ContextMenuStrip = gameMenu;
            tile.Click += delegate { OpenPage(tile, game.Address); };
            bool coverRequested = false;
            EventHandler requestCover = async delegate
            {
                if (coverRequested || !tile.Visible || tile.IsDisposed)
                    return;

                coverRequested = true;
                if (gameListReadable && NormalizeGameTitle(game.Title).Length == 0)
                    await RepairLibraryTitle(tile, game.Id);
                await LoadThumbnail(tile, coverSlots, () => ReadLibraryThumbnail(game));
            };
            tile.HandleCreated += requestCover;
            tile.VisibleChanged += requestCover;
            return tile;
        }

        private sealed class GameEntry
        {
            public readonly string Caption;
            public readonly string Page;
            public readonly string Keywords;
            public readonly string Thumbnail;
            public readonly bool IsPinned;
            public readonly string FlashAsset;

            public GameEntry(string caption, string page, string keywords = "",
                string thumbnail = null, bool isPinned = false, string flashAsset = null)
            {
                Caption = caption;
                Page = page;
                    Keywords = keywords;
                Thumbnail = thumbnail;
                IsPinned = isPinned;
                FlashAsset = page == FishingGamePage ? FishingFrameAddress : flashAsset;
            }

            public string Title { get { return Caption.Replace("\n", String.Empty); } }
            public string DisplayCaption { get { return NormalizeGameTitle(Title).Length == 0 ? "游戏 " + Id : Caption; } }
            public string Id { get { return Page.Split(new[] { '_', '.' })[0]; } }
            public string Address { get { return GamePageBaseAddress + Page; } }
        }

        private List<GameEntry> LoadGameList()
        {
            try
            {
                var entries = new List<GameEntry>();
                var ids = new HashSet<string>();
                foreach (string row in File.ReadAllLines(gameListPath, new UTF8Encoding(false, true)))
                {
                    string[] fields = row.Split('\t');
                    if ((fields.Length != 2 && fields.Length != 4 && fields.Length != 5) ||
                        !Regex.IsMatch(fields[0], @"\A" + GamePagePattern + @"\z") ||
                        String.IsNullOrWhiteSpace(fields[1]) || fields[1].Length > 120)
                        throw new InvalidDataException();

                    var known = importCatalog.FirstOrDefault(entry => entry.Page == fields[0] && entry.Title == fields[1]);
                    string cover = fields.Length >= 4 ? NormalizeCoverAddress(fields[2]) : null;
                    bool isPinned = fields.Length >= 4 && fields[3] == "1";
                    string flashAsset = fields.Length == 5 ? NormalizeFlashAsset(fields[4]) : null;
                    var game = new GameEntry(known == null ? fields[1] : known.Caption, fields[0],
                        known == null ? "" : known.Keywords,
                        cover ?? (known == null ? null : known.Thumbnail), isPinned, flashAsset);
                    if (!ids.Add(game.Id))
                        throw new InvalidDataException();
                    entries.Add(game);
                }
                return entries;
            }
            catch (FileNotFoundException)
            {
                return defaultGames.ToList();
            }
            catch (DirectoryNotFoundException)
            {
                return defaultGames.ToList();
            }
            catch (Exception)
            {
                gameListReadable = false;
                importButton.Enabled = false;
                homeStatus.Text = "游戏列表读取失败";
                return defaultGames.ToList();
            }
        }

        private bool SaveGameList(List<GameEntry> updatedGames, IWin32Window owner, bool showError = true)
        {
            string temporaryPath = gameListPath + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(gameListPath));
                File.WriteAllLines(temporaryPath, updatedGames.Select(game =>
                {
                    string row = String.Join("\t", game.Page, game.Title, game.Thumbnail ?? "", game.IsPinned ? "1" : "0");
                    return game.FlashAsset == null || game.Page == FishingGamePage ? row : row + "\t" + game.FlashAsset;
                }), new UTF8Encoding(false, true));
                if (File.Exists(gameListPath))
                    File.Replace(temporaryPath, gameListPath, null);
                else
                    File.Move(temporaryPath, gameListPath);

                games = updatedGames;
                return true;
            }
            catch (Exception error)
            {
                if (showError)
                    MessageBox.Show(owner, "游戏列表保存失败。\n" + error.Message, WindowCaption,
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
        }

        private void TogglePinnedGame(Button tile)
        {
            if (tile == null || !gameListReadable)
                return;

            var game = (GameEntry)tile.Tag;
            var updated = new GameEntry(game.Caption, game.Page, game.Keywords,
                game.Thumbnail, !game.IsPinned, game.FlashAsset);
            var updatedGames = games.Select(entry => entry == game ? updated : entry).ToList();
            if (!SaveGameList(updatedGames, this))
                return;

            tile.Tag = updated;
            int index = games.OrderByDescending(entry => entry.IsPinned).ToList().IndexOf(updated);
            tiles.Controls.SetChildIndex(tile, index);
        }

        private void RemoveGame(Button tile)
        {
            if (tile == null || !gameListReadable)
                return;

            var game = (GameEntry)tile.Tag;
            var updatedGames = games.Where(entry => entry != game).ToList();
            if (!SaveGameList(updatedGames, this))
                return;

            if (requestedPageAddress == game.Address || loadedPageAddress == game.Address)
                ClearGameBackground();
            if (selectedHomeButton == tile)
                selectedHomeButton = null;
            tile.Dispose();
            homeStatus.Text = "已移除";
        }

        private void ShowImportDialog()
        {
            using (var dialog = new Form
            {
                Text = "导入4399游戏", ClientSize = new Size(432, 360), MinimumSize = new Size(345, 275),
                AutoScaleMode = AutoScaleMode.Dpi, StartPosition = FormStartPosition.CenterParent,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, BackColor = BackColor,
                Opacity = this.Opacity
            })
            using (var cardTips = new ToolTip())
            using (var checks = new CancellationTokenSource())
            {
                var layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill, Padding = new Padding(8), ColumnCount = 1, RowCount = 4
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 23));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));

                var searchBar = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 3, 0, 3) };
                var categoryBox = new ComboBox
                {
                    Dock = DockStyle.Left, Width = 96, DropDownStyle = ComboBoxStyle.DropDownList,
                    AccessibleName = "游戏类型"
                };
                categoryBox.Items.Add("全部类型");
                categoryBox.Items.AddRange(CatalogCategories);
                categoryBox.SelectedIndex = 0;
                var searchLabel = new Label
                {
                    Text = "搜索", Dock = DockStyle.Left, Width = 44, Padding = new Padding(7, 0, 0, 0),
                    TextAlign = ContentAlignment.MiddleLeft
                };
                var searchBox = new TextBox { Dock = DockStyle.Fill, AccessibleName = "搜索游戏", MaxLength = 60 };
                var onlineSearch = new Button { Dock = DockStyle.Right, Text = "搜索4399", Width = 83 };
                searchBar.Controls.Add(searchBox);
                searchBar.Controls.Add(onlineSearch);
                searchBar.Controls.Add(searchLabel);
                searchBar.Controls.Add(categoryBox);

                var status = new Label
                {
                    Dock = DockStyle.Fill, Margin = Padding.Empty,
                    AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft
                };
                var grid = new FlowLayoutPanel
                {
                    Dock = DockStyle.Fill, Margin = Padding.Empty, AutoScroll = true, WrapContents = true
                };
                var footer = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 0) };
                var pasteLink = new Button { Dock = DockStyle.Left, Text = "粘贴网址", Width = 82 };
                var loadMore = new Button { Dock = DockStyle.Left, Text = "加载更多", Width = 82 };
                var close = new Button { Dock = DockStyle.Right, Text = "完成", Width = 70, DialogResult = DialogResult.OK };
                footer.Controls.Add(loadMore);
                footer.Controls.Add(pasteLink);
                footer.Controls.Add(close);
                dialog.CancelButton = close;
                layout.Controls.Add(searchBar, 0, 0);
                layout.Controls.Add(status, 0, 1);
                layout.Controls.Add(grid, 0, 2);
                layout.Controls.Add(footer, 0, 3);
                dialog.Controls.Add(layout);

                var cards = new Dictionary<string, CatalogCard>();
                var thumbnailSlots = new SemaphoreSlim(4);
                var checkSlots = new SemaphoreSlim(3);
                var checkToken = checks.Token;
                var fetchedMatches = new HashSet<string>();
                var allGames = new HashSet<string>();
                var categoryGames = new HashSet<string>();
                string searchFor = null;
                CatalogBatch lastBatch = null;
                string loadingText = null;
                CancellationTokenSource lookup = null;
                var startingSelection = selectedHomeButton;
                Action<string> refresh = message =>
                {
                    string query = searchBox.Text.Trim();
                    var category = categoryBox.SelectedItem as CatalogCategory;
                    var scopedGames = category == null ? allGames : categoryGames;
                    bool matchesOnlineQuery = lastBatch != null && String.Equals(query, searchFor, StringComparison.OrdinalIgnoreCase);
                    bool hasMore = !matchesOnlineQuery || lastBatch.HasMore;
                    loadMore.Enabled = lookup == null && hasMore;
                    string[] terms = query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                    var added = new HashSet<string>(games.Select(entry => entry.Id));
                    int visible = 0;
                    int available = 0;
                    int alreadyAdded = 0;

                    grid.SuspendLayout();
                    foreach (var card in cards.Values)
                    {
                        var game = card.Game;
                        string searchText = game.Title + " " + game.Keywords + " " + game.Id;
                        bool matches = scopedGames.Contains(game.Id) &&
                            (terms.All(term => searchText.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0) ||
                             (matchesOnlineQuery && fetchedMatches.Contains(game.Id)));
                        bool installed = added.Contains(game.Id);
                        card.Tile.Parent.Visible = matches && !installed;
                        if (!matches)
                            continue;
                        if (installed)
                            alreadyAdded++;
                        else
                        {
                            visible++;
                            if (card.State == CatalogState.Available)
                                available++;
                        }
                    }
                    grid.ResumeLayout();

                    string emptyText = !matchesOnlineQuery ? "没有匹配的游戏，可搜索或粘贴网址" :
                        hasMore ? "本批暂无匹配，可加载更多" : "4399 没有更多结果，可粘贴网址";
                    status.Text = message ?? loadingText ??
                        (visible > 0 ? visible + " 款结果，" + available + " 款可添加" :
                            alreadyAdded > 0 ? "匹配的游戏已在列表中" : emptyText);
                };

                Action<CatalogCard, CatalogState> showCardState = (card, state) =>
                {
                    card.State = state;
                    string stateText;
                    switch (state)
                    {
                        case CatalogState.Available: stateText = card.Game.FlashAsset == null ? "可添加" : "Flash 可尝试"; break;
                        case CatalogState.Unsupported: stateText = "暂未适配"; break;
                        case CatalogState.Retry: stateText = "检查失败，可重试"; break;
                        default: stateText = "检查中…"; break;
                    }

                    card.Tile.Text = card.Game.DisplayCaption;
                    card.Tile.AccessibleName = card.Tile.Text.Replace("\n", "");
                    card.Tile.AccessibleDescription = stateText;
                    card.Status.Text = stateText;
                    bool clickable = state == CatalogState.Available || state == CatalogState.Retry;
                    card.Tile.Cursor = card.Status.Cursor = clickable ? Cursors.Hand : Cursors.Default;
                    cardTips.SetToolTip(card.Tile, card.Tile.AccessibleName + " · " + stateText);
                };

                Action<CatalogCard> requestThumbnail = async card =>
                {
                    var game = card.Game;
                    if (card.ThumbnailRequested || card.Tile.IsDisposed || !card.Tile.Visible ||
                        (card.State == CatalogState.Checking && game.Thumbnail == null))
                        return;

                    card.ThumbnailRequested = true;
                    await LoadThumbnail(card.Tile, thumbnailSlots, () =>
                    {
                        bool isIcon;
                        return ReadGameThumbnail(game, out isIcon);
                    });
                };

                Action<CatalogCard> checkCard = async card =>
                {
                    showCardState(card, CatalogState.Checking);
                    bool acquired = false;
                    try
                    {
                        await checkSlots.WaitAsync(checkToken);
                        acquired = true;
                        var candidate = card.Game;
                        bool supported = false;
                        var checkedGame = await Task.Run(() =>
                            Read4399Game(candidate.Page, candidate.Caption, candidate.Thumbnail, out supported), checkToken);
                        if (checkToken.IsCancellationRequested || dialog.IsDisposed || !dialog.Visible)
                            return;

                        card.Game = checkedGame;
                        showCardState(card, supported ? CatalogState.Available : CatalogState.Unsupported);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                    catch (Exception)
                    {
                        if (checkToken.IsCancellationRequested || dialog.IsDisposed || !dialog.Visible)
                            return;
                        showCardState(card, CatalogState.Retry);
                    }
                    finally
                    {
                        if (acquired)
                            checkSlots.Release();
                    }
                    requestThumbnail(card);
                    refresh(null);
                };

                Func<GameEntry, CatalogState, CatalogCard> addCard = (game, state) =>
                {
                    if (cards.ContainsKey(game.Id))
                        return null;

                    var tile = CreateGameTile(game);
                    tile.Dock = DockStyle.Fill;
                    tile.AutoEllipsis = true;
                    var cardStatus = new Label
                    {
                        Dock = DockStyle.Bottom, Height = 19, TextAlign = ContentAlignment.MiddleCenter,
                        ForeColor = Color.FromArgb(55, 75, 62), Font = tile.Font
                    };
                    var panel = new Panel { Width = 96, Height = 91, Margin = new Padding(2) };
                    panel.Controls.Add(tile);
                    panel.Controls.Add(cardStatus);
                    var card = new CatalogCard(game, tile, cardStatus);
                    showCardState(card, state);
                    tile.Click += delegate
                    {
                        if (card.State == CatalogState.Retry)
                            checkCard(card);
                        else if (card.State == CatalogState.Available && AddGameToLibrary(card.Game, dialog))
                            refresh("已添加《" + card.Game.Title + "》");
                    };
                    cardStatus.Click += delegate { tile.PerformClick(); };
                    tile.HandleCreated += delegate { requestThumbnail(card); };
                    tile.VisibleChanged += delegate { requestThumbnail(card); };
                    cards.Add(game.Id, card);
                    grid.Controls.Add(panel);
                    return card;
                };

                Func<string, bool, Task> loadOnline = async (query, append) =>
                {
                    var category = categoryBox.SelectedItem as CatalogCategory;
                    bool continuing = append && lastBatch != null && String.Equals(query, searchFor, StringComparison.OrdinalIgnoreCase);
                    if (continuing && !lastBatch.HasMore)
                        return;

                    int firstPage = query.Length == 0 && category == null ? FirstCatalogPage : 1;
                    int page = continuing ? lastBatch.NextPage : firstPage;
                    var pending = continuing ? lastBatch.Pending : new GameEntry[0];
                    if (lookup != null)
                        lookup.Cancel();
                    var request = new CancellationTokenSource();
                    lookup = request;
                    loadingText = query.Length == 0 ? "正在读取 4399 游戏目录…" : "正在读取 4399 搜索结果…";
                    refresh(null);
                    string feedback = null;
                    var newCards = new List<CatalogCard>();
                    try
                    {
                        var batch = await Task.Run(() => ReadOnlineCatalog(query, category, page, pending, request.Token));
                        if (request.IsCancellationRequested || dialog.IsDisposed || !dialog.Visible)
                            return;

                        if (!continuing)
                            fetchedMatches.Clear();
                        var batchIds = batch.Games.Select(game => game.Id);
                        fetchedMatches.UnionWith(batchIds);
                        var scopedGames = category == null ? allGames : categoryGames;
                        scopedGames.UnionWith(batchIds);
                        searchFor = query;
                        lastBatch = batch;

                        grid.SuspendLayout();
                        try
                        {
                            var installed = new HashSet<string>(games.Select(game => game.Id));
                            foreach (var game in batch.Games)
                            {
                                var card = addCard(game, CatalogState.Checking);
                                if (card != null && !installed.Contains(game.Id))
                                    newCards.Add(card);
                            }
                        }
                        finally
                        {
                            grid.ResumeLayout();
                        }
                    }
                    catch (OperationCanceledException)
                    {
                    }
                    catch (Exception)
                    {
                        feedback = "4399 暂时无法连接，可再试一次";
                    }
                    finally
                    {
                        if (lookup == request)
                        {
                            lookup = null;
                            loadingText = null;
                            if (!dialog.IsDisposed && dialog.Visible)
                                refresh(feedback);
                        }
                        request.Dispose();
                    }

                    foreach (var card in newCards)
                        checkCard(card);
                };

                grid.SuspendLayout();
                foreach (var game in importCatalog)
                {
                    allGames.Add(game.Id);
                    addCard(game, CatalogState.Available);
                }
                grid.ResumeLayout();

                categoryBox.SelectedIndexChanged += async delegate
                {
                    categoryGames.Clear();
                    fetchedMatches.Clear();
                    lastBatch = null;
                    grid.AutoScrollPosition = Point.Empty;
                    onlineSearch.Text = categoryBox.SelectedIndex == 0 ? "搜索4399" : "搜索分类";
                    await loadOnline(searchBox.Text.Trim(), false);
                };
                searchBox.TextChanged += delegate { grid.AutoScrollPosition = Point.Empty; refresh(null); };
                onlineSearch.Click += async delegate { await loadOnline(searchBox.Text.Trim(), false); };
                loadMore.Click += async delegate { await loadOnline(searchBox.Text.Trim(), true); };
                searchBox.KeyDown += delegate(object sender, KeyEventArgs args)
                {
                    if (args.KeyCode == Keys.Enter)
                    {
                        args.SuppressKeyPress = true;
                        onlineSearch.PerformClick();
                    }
                };
                pasteLink.Click += delegate
                {
                    if (ShowLinkImportDialog(dialog))
                        refresh("已添加《" + selectedHomeButton.AccessibleName + "》");
                };
                dialog.Shown += async delegate { await loadOnline(String.Empty, false); };
                refresh(null);
                dialog.ActiveControl = searchBox;
                dialog.ShowDialog(this);
                checks.Cancel();
                if (lookup != null)
                    lookup.Cancel();
                if (selectedHomeButton != null && selectedHomeButton != startingSelection)
                    selectedHomeButton.Focus();
            }
        }

        private bool AddGameToLibrary(GameEntry game, IWin32Window owner)
        {
            if (games.Any(entry => entry.Id == game.Id))
                return false;

            var tile = CreateLibraryTile(game);
            var updatedGames = new List<GameEntry>(games) { game };
            if (!SaveGameList(updatedGames, owner))
            {
                tile.Dispose();
                return false;
            }

            tiles.Controls.Add(tile);
            selectedHomeButton = tile;
            homeStatus.Text = "已导入";
            return true;
        }

        private bool ShowLinkImportDialog(Form owner)
        {
            using (var dialog = new Form
            {
                Text = "导入4399游戏", ClientSize = new Size(378, 128), AutoScaleMode = AutoScaleMode.Dpi,
                StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
                MinimizeBox = false, MaximizeBox = false, ShowInTaskbar = false, Opacity = owner.Opacity
            })
            {
                var instruction = new Label
                {
                    Text = "粘贴 4399 小游戏的详情页或播放页网址", AutoSize = true,
                    Location = new Point(12, 16)
                };
                var addressBox = new TextBox { MaxLength = 2048, Bounds = new Rectangle(12, 43, 354, 24) };
                var confirm = new Button { Text = "导入", Bounds = new Rectangle(206, 84, 76, 29) };
                var cancel = new Button
                {
                    Text = "取消", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(290, 84, 76, 29)
                };
                dialog.AcceptButton = confirm;
                dialog.CancelButton = cancel;
                dialog.Controls.AddRange(new Control[] { instruction, addressBox, confirm, cancel });
                confirm.Click += async delegate
                {
                    string link = addressBox.Text.Trim();
                    Uri address;
                    Match page = Match.Empty;
                    if (Uri.TryCreate(link, UriKind.Absolute, out address) &&
                        (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp) &&
                        (address.Host == "www.4399.com" || address.Host == "4399.com") &&
                        address.IsDefaultPort && String.IsNullOrEmpty(address.UserInfo))
                        page = Regex.Match(address.AbsolutePath, @"\A/flash/(?<page>" + GamePagePattern + @")\z");

                    if (!page.Success)
                    {
                        instruction.Text = "请粘贴 4399 小游戏的完整网址。";
                        addressBox.Focus();
                        return;
                    }

                    string id = page.Groups["id"].Value;
                    if (games.Any(game => game.Id == id))
                    {
                        instruction.Text = "这款游戏已在列表中。";
                        return;
                    }

                    addressBox.Enabled = false;
                    confirm.Enabled = false;
                    instruction.Text = "正在读取 4399 游戏页面…";
                    try
                    {
                        string pageName = page.Groups["page"].Value;
                        var game = await Task.Run(() => Read4399Game(pageName));
                        if (dialog.IsDisposed || !dialog.Visible || IsDisposed || Disposing)
                            return;

                        game = importCatalog.FirstOrDefault(entry => entry.Page == game.Page) ?? game;
                        if (AddGameToLibrary(game, dialog))
                            dialog.DialogResult = DialogResult.OK;
                    }
                    catch (InvalidDataException error)
                    {
                        if (!dialog.IsDisposed && dialog.Visible)
                            instruction.Text = error.Message;
                    }
                    catch (Exception)
                    {
                        if (!dialog.IsDisposed && dialog.Visible)
                            instruction.Text = "无法读取 4399 游戏页面，请检查网址或网络后重试。";
                    }
                    finally
                    {
                        if (!dialog.IsDisposed && dialog.Visible)
                        {
                            addressBox.Enabled = true;
                            confirm.Enabled = true;
                        }
                    }
                };

                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        private enum CatalogState { Checking, Available, Unsupported, Retry }

        private sealed class CatalogCard
        {
            public GameEntry Game;
            public readonly Button Tile;
            public readonly Label Status;
            public CatalogState State;
            public bool ThumbnailRequested;

            public CatalogCard(GameEntry game, Button tile, Label status)
            {
                Game = game;
                Tile = tile;
                Status = status;
            }
        }

        private sealed class CatalogCategory
        {
            private readonly string id;
            private readonly string name;
            public readonly bool IsTopic;
            public readonly string TagPath;

            public CatalogCategory(string name, int id, bool isTopic = false)
            {
                this.name = name;
                this.id = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
                IsTopic = isTopic;
                TagPath = IsTopic ? "/special/" + this.id + ".htm" : PagePath(1);
            }

            public string PagePath(int page)
            {
                string number = page.ToString(System.Globalization.CultureInfo.InvariantCulture);
                return IsTopic
                    ? "/special/GameOfSpecial" + id + "_new" + (page == 1 ? "" : "_" + number) + ".htm"
                    : "/flash_fl/" + id + "_" + number + ".htm";
            }

            public override string ToString()
            {
                return name;
            }
        }

        private sealed class CatalogBatch
        {
            public readonly GameEntry[] Games;
            public readonly int NextPage;
            public readonly GameEntry[] Pending;

            public CatalogBatch(GameEntry[] games, int nextPage, GameEntry[] pending)
            {
                Games = games;
                NextPage = nextPage;
                Pending = pending;
            }

            public bool HasMore { get { return NextPage > 0 || Pending.Length > 0; } }
        }

        private static CatalogBatch ReadOnlineCatalog(string query, CatalogCategory category, int page,
            GameEntry[] pending, CancellationToken cancellation)
        {
            bool searching = query.Length > 0;
            var candidates = new List<GameEntry>(pending.Take(CatalogBatchSize));
            pending = pending.Skip(CatalogBatchSize).ToArray();
            for (int pagesRead = 0; pagesRead < 2 && page > 0 && candidates.Count < CatalogBatchSize; pagesRead++)
            {
                cancellation.ThrowIfCancellationRequested();
                string pageNumber = page.ToString(System.Globalization.CultureInfo.InvariantCulture);
                string address;
                if (searching)
                    address = SearchPageAddress + Uri.EscapeDataString(query) + "&p=" + pageNumber;
                else if (category != null)
                    address = GameSiteOrigin.TrimEnd('/') + category.PagePath(page);
                else
                    address = CatalogPageAddress + pageNumber + ".htm";
                string html = Download4399Document(address);
                cancellation.ThrowIfCancellationRequested();

                var rows = ReadCatalogCandidates(html, searching, category);
                int remaining = CatalogBatchSize - candidates.Count;
                candidates.AddRange(rows.Take(remaining));
                pending = rows.Skip(remaining).ToArray();
                string nextLink = @"<a\b[^>]*>";
                if (!searching && category != null)
                    nextLink = @"<a\b[^>]*\bhref\s*=\s*['""](?:(?:https?:)?//www\.4399\.com)?" +
                        Regex.Escape(category.PagePath(page + 1)) + @"['""][^>]*>";
                page = Regex.IsMatch(html, nextLink + @"\s*下一页\s*</a>", RegexOptions.IgnoreCase) ? page + 1 : 0;
            }

            var ids = new HashSet<string>();
            return new CatalogBatch(candidates.Where(candidate => ids.Add(candidate.Id)).ToArray(), page, pending);
        }

        private static List<GameEntry> ReadCatalogCandidates(string html, bool searching, CatalogCategory category)
        {
            bool topic = !searching && category != null && category.IsTopic;
            if (!searching)
            {
                string listTag;
                if (topic)
                    listTag = @"<ul\b[^>]*>";
                else if (category != null)
                    listTag = @"<ul\b(?=[^>]*\bid\s*=\s*['""]classic['""])(?=[^>]*\bclass\s*=\s*['""]list cf['""])[^>]*>";
                else
                    listTag = @"<ul\b[^>]*\bclass\s*=\s*['""]tm_list['""][^>]*>";
                Match list = Regex.Match(html, listTag + @"(?<items>.*?)</ul\s*>",
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (!list.Success)
                    throw new InvalidDataException("无法读取 4399 的游戏目录。");
                html = list.Groups["items"].Value;
            }
            else if (category != null)
            {
                // 4399 labels each search result with its category and any topics.
                string tagLink = @"\bhref\s*=\s*['""](?:(?:https?:)?//www\.4399\.com)?" +
                    Regex.Escape(category.TagPath) + @"['""]";
                var results = Regex.Split(html, @"<div\b[^>]*\bclass\s*=\s*['""]type_d['""][^>]*>",
                    RegexOptions.IgnoreCase);
                html = String.Join("\n", results.Skip(1).Where(result =>
                {
                    Match tags = Regex.Match(result, @"<div\b[^>]*\bclass\s*=\s*['""]cat['""][^>]*>(?<tags>.*?)</div\s*>",
                        RegexOptions.IgnoreCase | RegexOptions.Singleline);
                    return Regex.IsMatch(tags.Groups["tags"].Value, tagLink, RegexOptions.IgnoreCase);
                }));
            }

            var candidates = new List<GameEntry>();
            var ids = new HashSet<string>();
            string rowPattern = topic ? @"<a\b(?<link>[^>]+)>\s*(?<caption>[^<]+)</a\s*>" :
                @"<a\b(?<link>[^>]+)>\s*<img\b(?<image>[^>]+)>\s*(?:<b>(?<caption>[^<]+)</b>)?";
            var rows = Regex.Matches(html, rowPattern, RegexOptions.IgnoreCase);
            foreach (Match row in rows)
            {
                string linkAttributes = row.Groups["link"].Value;
                if (searching && ReadHtmlAttribute(linkAttributes, "class") != "fl_img")
                    continue;

                string link = ReadHtmlAttribute(linkAttributes, "href");
                Match route = Regex.Match(link, @"\A(?:(?:https?:)?//www\.4399\.com)?/flash/(?<page>" +
                    GamePagePattern + @")(?:[?#].*)?\z");
                if (!route.Success || !ids.Add(route.Groups["id"].Value))
                    continue;

                string imageAttributes = row.Groups["image"].Value;
                string caption = NormalizeGameTitle(WebUtility.HtmlDecode(row.Groups["caption"].Value));
                if (caption.Length == 0)
                    caption = NormalizeGameTitle(ReadHtmlAttribute(imageAttributes, "alt"));
                if (caption.Length == 0)
                    caption = NormalizeGameTitle(ReadHtmlAttribute(imageAttributes, "title"));
                if (caption.Length == 0)
                    caption = NormalizeGameTitle(ReadHtmlAttribute(linkAttributes, "title"));

                candidates.Add(new GameEntry(caption, route.Groups["page"].Value,
                    thumbnail: ReadCatalogThumbnailAddress(imageAttributes)));
            }
            return candidates;
        }

        private static string ReadCatalogThumbnailAddress(string imageAttributes)
        {
            foreach (string attribute in new[] { "lz_src", "data-src", "data-original", "data-lazy-src", "src" })
            {
                string image = NormalizeCoverAddress(ReadHtmlAttribute(imageAttributes, attribute));
                if (image != null)
                    return image;
            }
            return null;
        }

        private static string NormalizeCoverAddress(string address)
        {
            if (String.IsNullOrWhiteSpace(address))
                return null;

            address = address.Trim();
            if (address.StartsWith("//", StringComparison.Ordinal))
                address = "https:" + address;
            else if (address.StartsWith("http:", StringComparison.OrdinalIgnoreCase))
                address = "https:" + address.Substring(5);

            Uri image;
            if (!Uri.TryCreate(address, UriKind.Absolute, out image) || image.Scheme != Uri.UriSchemeHttps ||
                !image.IsDefaultPort || image.UserInfo.Length > 0 || image.Fragment.Length > 0)
                return null;

            const string imagePath = @"\A(?:imga[0-9]+\.5054399\.com/upload_pic|fs\.img4399\.com/ma)/[a-zA-Z0-9_./-]+\.(?:jpg|jpeg|png|gif)\z";
            return Regex.IsMatch(image.Host + image.AbsolutePath, imagePath, RegexOptions.IgnoreCase) ? image.AbsoluteUri : null;
        }

        private static IEnumerable<string> ReadGameCoverAddresses(string html)
        {
            foreach (Match tag in Regex.Matches(html, @"<meta\b(?<attributes>[^>]+)>", RegexOptions.IgnoreCase))
            {
                string attributes = tag.Groups["attributes"].Value;
                string property = ReadHtmlAttribute(attributes, "property");
                if (!Regex.IsMatch(property, @"\Aog:image(?::secure_url)?\z", RegexOptions.IgnoreCase) &&
                    !String.Equals(ReadHtmlAttribute(attributes, "name"), "twitter:image", StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(ReadHtmlAttribute(attributes, "itemprop"), "thumbnailUrl", StringComparison.OrdinalIgnoreCase))
                    continue;

                string address = NormalizeCoverAddress(ReadHtmlAttribute(attributes, "content"));
                if (address != null)
                    yield return address;
            }

            string title = ReadGameTitle(html);
            if (title.Length == 0)
                yield break;

            foreach (Match tag in Regex.Matches(html, @"<img\b(?<attributes>[^>]+)>", RegexOptions.IgnoreCase))
            {
                string attributes = tag.Groups["attributes"].Value;
                if (!String.Equals(ReadHtmlAttribute(attributes, "alt").Trim(), title, StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(ReadHtmlAttribute(attributes, "title").Trim(), title, StringComparison.OrdinalIgnoreCase))
                    continue;

                string address = ReadCatalogThumbnailAddress(attributes);
                if (address != null)
                    yield return address;
            }
        }

        private static IEnumerable<string> ReadGameScreenshotAddresses(string html)
        {
            const string label = @"游戏截图|游戏画面|游戏预览|\A截图\z|\bscreenshot\b";
            foreach (Match tag in Regex.Matches(html, @"<img\b(?<attributes>[^>]+)>", RegexOptions.IgnoreCase))
            {
                string attributes = tag.Groups["attributes"].Value;
                if (!Regex.IsMatch(ReadHtmlAttribute(attributes, "alt").Trim(), label, RegexOptions.IgnoreCase) &&
                    !Regex.IsMatch(ReadHtmlAttribute(attributes, "title").Trim(), label, RegexOptions.IgnoreCase))
                    continue;

                string address = ReadCatalogThumbnailAddress(attributes);
                if (address != null)
                    yield return address;
            }
        }

        private static string ReadGameTitle(string html)
        {
            const string suffix = @"(?:_\s*|[,，]\s*)(?:[^_,，]*小游戏|4399(?:小游戏)?\b).*$";
            Match heading = Regex.Match(html, @"<h1\b[^>]*>(?<title>.*?)</h1\s*>",
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
            string headingText = Regex.Replace(heading.Groups["title"].Value, @"<[^>]+>", "");
            string title = NormalizeGameTitle(WebUtility.HtmlDecode(headingText));
            if (title.Length > 0)
                return title;

            Match titleTag = Regex.Match(html, @"<title\b[^>]*>(?<title>[^<]+)</title>", RegexOptions.IgnoreCase);
            string pageTitle = WebUtility.HtmlDecode(titleTag.Groups["title"].Value);
            return NormalizeGameTitle(Regex.Replace(pageTitle, suffix, ""));
        }

        private static string NormalizeGameTitle(string title)
        {
            if (String.IsNullOrWhiteSpace(title) || title.IndexOf('\uFFFD') >= 0 ||
                title.IndexOf("锟斤拷", StringComparison.Ordinal) >= 0)
                return String.Empty;

            string normalized = Regex.Replace(title, @"\s+", " ").Trim();
            return normalized.Length <= 120 && Regex.IsMatch(normalized, @"[\p{L}\p{N}]") ? normalized : String.Empty;
        }

        private static string ReadHtmlAttribute(string attributes, string name)
        {
            var match = Regex.Match(attributes, @"(?:^|\s)" + name + @"\s*=\s*(?<quote>[""'])(?<value>.*?)\k<quote>",
                RegexOptions.IgnoreCase);
            return WebUtility.HtmlDecode(match.Groups["value"].Value);
        }

        private static async Task LoadThumbnail(Button tile, SemaphoreSlim slots, Func<Bitmap> read)
        {
            await slots.WaitAsync();
            try
            {
                if (tile.IsDisposed)
                    return;

                Bitmap thumbnail = await Task.Run(read);
                if (thumbnail == null)
                    return;
                if (tile.IsDisposed)
                {
                    thumbnail.Dispose();
                    return;
                }

                Image previous = tile.Image;
                tile.Image = thumbnail;
                if (previous != null)
                    previous.Dispose();
            }
            finally
            {
                slots.Release();
            }
        }

        private static Bitmap CreateDefaultGameIcon()
        {
            var icon = new Bitmap(GameIconSize, GameIconSize);
            using (var graphics = Graphics.FromImage(icon))
            using (var background = new SolidBrush(Color.FromArgb(225, 235, 229)))
            using (var controller = new SolidBrush(Color.FromArgb(61, 103, 84)))
            {
                graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                graphics.FillEllipse(background, 1, 1, 30, 30);
                graphics.FillEllipse(controller, 5, 11, 12, 12);
                graphics.FillRectangle(controller, 11, 11, 10, 9);
                graphics.FillEllipse(controller, 15, 11, 12, 12);
                graphics.FillRectangle(Brushes.White, 10, 14, 2, 6);
                graphics.FillRectangle(Brushes.White, 8, 16, 6, 2);
                graphics.FillEllipse(Brushes.White, 18, 16, 3, 3);
                graphics.FillEllipse(Brushes.White, 21, 13, 3, 3);
            }
            return icon;
        }

        private async Task RepairLibraryTitle(Button tile, string id)
        {
            await coverSlots.WaitAsync();
            try
            {
                if (tile.IsDisposed)
                    return;

                string title;
                try
                {
                    title = await Task.Run(() => ReadGameTitle(DownloadGamePage(id + ".htm")));
                }
                catch (Exception)
                {
                    return;
                }
                if (title.Length == 0 || tile.IsDisposed || IsDisposed || Disposing)
                    return;

                var current = (GameEntry)tile.Tag;
                if (!games.Contains(current))
                    return;

                var updated = new GameEntry(title, current.Page, current.Keywords,
                    current.Thumbnail, current.IsPinned, current.FlashAsset);
                var updatedGames = games.Select(entry => entry == current ? updated : entry).ToList();
                if (SaveGameList(updatedGames, this, showError: false))
                    tile.Tag = updated;
                tile.Text = tile.AccessibleName = title;
            }
            finally
            {
                coverSlots.Release();
            }
        }

        private Bitmap ReadLibraryThumbnail(GameEntry game)
        {
            string cacheFile = Path.Combine(coverCachePath, game.Id + ".png");
            try
            {
                using (var data = File.OpenRead(cacheFile))
                {
                    if (data.Length <= 32 * 1024)
                    {
                        using (var image = Image.FromStream(data, false, true))
                        {
                            if (image.Width <= GameIconSize && image.Height <= GameIconSize)
                                return new Bitmap(image);
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Try the official image sources if the cache cannot be read.
            }

            bool isIcon;
            Bitmap cover = ReadGameThumbnail(game, out isIcon);
            // Retry the icon on the next launch if only a screenshot was available.
            if (!isIcon)
                return cover;

            try
            {
                Directory.CreateDirectory(coverCachePath);
                cover.Save(cacheFile, System.Drawing.Imaging.ImageFormat.Png);
            }
            catch (Exception)
            {
                // Show the cover even when it cannot be cached.
            }
            return cover;
        }

        private static Bitmap ReadGameThumbnail(GameEntry game, out bool isIcon)
        {
            using (var listed = Read4399Image(game.Thumbnail))
            {
                Bitmap icon = CreateGameIconThumbnail(listed);
                isIcon = icon != null;
                if (isIcon)
                    return icon;

                string details;
                try
                {
                    details = DownloadGamePage(game.Id + ".htm");
                }
                catch (Exception)
                {
                    return ResizeGameTileImage(listed, 44);
                }

                var tried = new HashSet<string>(StringComparer.Ordinal) { game.Thumbnail };
                Bitmap coverPreview = null;
                try
                {
                    foreach (string address in ReadGameCoverAddresses(details).Where(tried.Add).Take(3))
                    {
                        using (var cover = Read4399Image(address))
                        {
                            icon = CreateGameIconThumbnail(cover);
                            if (icon != null)
                            {
                                isIcon = true;
                                return icon;
                            }
                            if (coverPreview == null)
                                coverPreview = ResizeGameTileImage(cover, 44);
                        }
                    }

                    foreach (string address in ReadGameScreenshotAddresses(details).Where(tried.Add).Take(3))
                    {
                        using (var screenshot = Read4399Image(address))
                        {
                            Bitmap preview = ResizeGameTileImage(screenshot, 44);
                            if (preview != null)
                                return preview;
                        }
                    }

                    Bitmap fallback = coverPreview ?? ResizeGameTileImage(listed, 44);
                    coverPreview = null;
                    return fallback;
                }
                finally
                {
                    if (coverPreview != null)
                        coverPreview.Dispose();
                }
            }
        }

        private static Bitmap Read4399Image(string address)
        {
            if (address == null)
                return null;

            try
            {
                byte[] bytes = Download4399Resource(address, 1024 * 1024, isImage: true);
                using (var data = new MemoryStream(bytes))
                using (var image = Image.FromStream(data, false, true))
                {
                    return image.Width <= 2048 && image.Height <= 2048 ? new Bitmap(image) : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Bitmap CreateGameIconThumbnail(Image image)
        {
            if (image == null)
                return null;

            int longSide = Math.Max(image.Width, image.Height);
            int shortSide = Math.Min(image.Width, image.Height);
            // Keep standard 4:3 catalog artwork and reserve wider previews as a fallback.
            if (longSide > 512 || longSide * 3 > shortSide * 4)
                return null;

            return ResizeGameTileImage(image, GameIconSize);
        }

        private static Bitmap ResizeGameTileImage(Image image, int maxWidth)
        {
            if (image == null)
                return null;
            double scale = Math.Min(1.0, Math.Min((double)maxWidth / image.Width, (double)GameIconSize / image.Height));
            return new Bitmap(image, Math.Max(1, (int)(image.Width * scale)),
                Math.Max(1, (int)(image.Height * scale)));
        }

        private static GameEntry Read4399Game(string page)
        {
            bool supported;
            var game = Read4399Game(page, null, null, out supported);
            if (!supported)
                throw new InvalidDataException("未找到小窗可识别的 4399 播放入口。");
            return game;
        }

        private static GameEntry Read4399Game(string page, string catalogTitle, string catalogCover, out bool supported)
        {
            string html = DownloadGamePage(page);
            string title = ReadGameTitle(html);
            string cover = catalogCover ?? ReadGameCoverAddresses(html).FirstOrDefault();
            string flashAsset;
            supported = TryReadGamePlayer(html, out flashAsset);
            if (!supported && page.IndexOf('_') < 0)
            {
                string id = Path.GetFileNameWithoutExtension(page);
                var startLinks = Regex.Matches(html,
                    @"\bhref\s*=\s*[""'](?:(?:https?:)?//www\.4399\.com)?/flash/(?<page>" +
                    id + GamePlaySuffixPattern + @"\.htm)(?:[?#][^""']*)?[""']", RegexOptions.IgnoreCase);
                var playPages = startLinks.Cast<Match>()
                    .Select(link => link.Groups["page"].Value.ToLowerInvariant())
                    .Distinct();
                foreach (string playPage in playPages)
                {
                    string playerHtml = DownloadGamePage(playPage);
                    if (!TryReadGamePlayer(playerHtml, out flashAsset))
                        continue;

                    page = playPage;
                    html = playerHtml;
                    if (title.Length == 0)
                        title = ReadGameTitle(playerHtml);
                    cover = cover ?? ReadGameCoverAddresses(playerHtml).FirstOrDefault();
                    supported = true;
                    break;
                }
            }

            Match titleTag = Regex.Match(html, @"<title\b[^>]*>(?<title>[^<]+)</title>", RegexOptions.IgnoreCase);
            string pageTitle = WebUtility.HtmlDecode(titleTag.Groups["title"].Value);
            if (!supported && (pageTitle.IndexOf("4399", StringComparison.OrdinalIgnoreCase) < 0 ||
                !Regex.IsMatch(html, @"<a\b[^>]*\bhref\s*=\s*['""][^'""<>]*/flash/", RegexOptions.IgnoreCase)))
                throw new InvalidDataException("未能确认 4399 游戏页面。");

            if (title.Length == 0)
                title = NormalizeGameTitle(catalogTitle);
            if (title.Length == 0)
                throw new InvalidDataException("未能读取游戏名称。");

            return new GameEntry(title, page, thumbnail: cover, flashAsset: flashAsset);
        }

        private static bool TryReadGamePlayer(string html, out string flashAsset)
        {
            flashAsset = null;
            Match frame = Regex.Match(html, @"<iframe\b[^>]*\bid\s*=\s*['""]flash22['""][^>]*>",
                RegexOptions.IgnoreCase);
            Match server = Regex.Match(html,
                @"<script\b[^>]*\s+src\s*=\s*['""]/js/(?<file>server(?:[0-9]+|s(?:da|zhong|xiao))?\.js|s[0-9]+\.js)(?:[?#][^'""<>]*)?['""]",
                RegexOptions.IgnoreCase);
            string host;
            FlashAssetServers.TryGetValue(server.Groups["file"].Value, out host);

            bool hasFrame = IsSizedGamePlayer(html, frame);
            bool isH5 = Regex.IsMatch(html, @"\bisHTML5\s*=\s*1\b");
            bool isFlash = Regex.IsMatch(html, @"\bisHTML5\s*=\s*0\b");
            if (hasFrame && host != null && Regex.IsMatch(host, @"\A" + H5ServerPattern + @"\z") &&
                Regex.IsMatch(frame.Value, @"/upload_swf/[^'""<>]+/" + H5EntryPattern + @"['""]", RegexOptions.IgnoreCase) &&
                (isH5 || (host != "s1.4399.com" && Regex.IsMatch(frame.Value, @"/index\.html?['""]", RegexOptions.IgnoreCase))))
                return true;

            if (isH5)
                return false;

            if (Regex.IsMatch(html, @"<script\b[^>]*\s+src\s*=\s*['""]/jss/flashopen_cpp\.js['""]", RegexOptions.IgnoreCase))
            {
                flashAsset = ReadStandaloneFlashFrame(html);
                return flashAsset != null;
            }

            if (host == null || !Regex.IsMatch(html, @"/jss/flashopen1\.js\b"))
                return false;

            Match path = Regex.Match(html, @"\b_strGamePath\s*=\s*['""](?<asset>/upload_swf/[^'""\s<>]+)['""]");
            if (!path.Success)
                return false;

            string assetPath = path.Groups["asset"].Value;
            string address = NormalizeFlashAsset("https://" + host + "/4399swf" + assetPath);
            if (address == null)
                return false;

            if (address.EndsWith(".swf", StringComparison.OrdinalIgnoreCase))
            {
                Match movie = Regex.Match(html, @"<object\b[^>]*\bid\s*=\s*['""]flashgame['""][^>]*>",
                    RegexOptions.IgnoreCase);
                if (!IsSizedGamePlayer(html, movie) ||
                    !Regex.IsMatch(html, @"<embed\b[^>]*\bid\s*=\s*['""]flashgame1['""]", RegexOptions.IgnoreCase))
                    return false;
            }
            else
            {
                // The legacy player also treats score pages without an isHTML5 flag as Flash.
                bool isScorePage = Regex.IsMatch(assetPath, @"/jifen(?:[0-9]*|3d)\.htm\z", RegexOptions.IgnoreCase);
                if ((!isFlash && !isScorePage) || !hasFrame ||
                    !Regex.IsMatch(frame.Value, Regex.Escape(assetPath) + @"['""]"))
                    return false;
            }

            flashAsset = address;
            return true;
        }

        private static string ReadStandaloneFlashFrame(string html)
        {
            Match layout = Regex.Match(html,
                @"<div\b[^>]*\bid\s*=\s*['""]swfdiv['""][^>]*>\s*" +
                @"(?:<script\b[^>]*>\s*document\.write\s*\(\s*['""]\s*)?" +
                @"(?<frame><iframe\b[^>]*\bid\s*=\s*['""]flash22['""][^>]*>)",
                RegexOptions.IgnoreCase);
            string frame = layout.Groups["frame"].Value;
            if (!HasPlayerDimensions(frame))
                return null;

            string source = ReadHtmlAttribute(frame, "src");
            if (!source.EndsWith("/game1.htm", StringComparison.OrdinalIgnoreCase))
                return null;

            return NormalizeFlashAsset(source.StartsWith("//", StringComparison.Ordinal) ? "https:" + source : source);
        }

        private static bool HasPlayerDimensions(string playerTag)
        {
            return Regex.IsMatch(playerTag, @"\bwidth\s*=\s*['""][1-9][0-9]*['""]", RegexOptions.IgnoreCase) &&
                Regex.IsMatch(playerTag, @"\bheight\s*=\s*['""][1-9][0-9]*['""]", RegexOptions.IgnoreCase);
        }

        private static bool IsSizedGamePlayer(string html, Match player)
        {
            if (!HasPlayerDimensions(player.Value))
                return false;

            var containers = Regex.Matches(html, @"<[a-zA-Z][a-zA-Z0-9-]*\b[^>]*\bid\s*=\s*['""](?<name>bigdiv|middlediv|gamebox|swfdiv|game)['""][^>]*>")
                .Cast<Match>()
                .Where(container => container.Index < player.Index)
                .Select(container => container.Groups["name"].Value);
            return containers.SequenceEqual(new[] { "bigdiv", "middlediv", "gamebox", "swfdiv", "game" });
        }

        private static string NormalizeFlashAsset(string address)
        {
            Uri uri;
            if (!Uri.TryCreate(address, UriKind.Absolute, out uri) || uri.AbsoluteUri != address ||
                !FlashAssetServers.ContainsValue(uri.Host) ||
                !Regex.IsMatch(address, @"\Ahttps://(?:[a-z0-9]+\.)+4399\.com/4399swf/upload_swf/(?:[a-z0-9._~-]+/)+[a-z0-9._~-]+\.(?:swf|html?)\z",
                    RegexOptions.IgnoreCase))
                return null;

            return address;
        }

        private static string FlashFrameAddress(string asset)
        {
            return asset.EndsWith(".swf", StringComparison.OrdinalIgnoreCase) ? asset + FlashFrameSuffix : asset;
        }

        private static string FormatH5GameScript(string script)
        {
            return script.Replace("MINI_GAME_H5_SERVER_PATTERN", H5ServerPattern)
                .Replace("MINI_GAME_H5_ENTRY_PATTERN", H5EntryPattern);
        }

        private static string GameScriptCall(string script, string flashAsset)
        {
            return script + (flashAsset == null ? "(null, null);" :
                "(\"" + flashAsset + "\", \"" + FlashFrameAddress(flashAsset) + "\");");
        }

        private static string DownloadGamePage(string page)
        {
            return Download4399Document(GamePageBaseAddress + page);
        }

        private static string Download4399Document(string address)
        {
            return Decode4399Document(Download4399Resource(address, MaxGamePageBytes));
        }

        private static string Decode4399Document(byte[] bytes)
        {
            try
            {
                // Some pages declare a different charset from the encoding of their content.
                string text = new UTF8Encoding(false, true).GetString(bytes);
                return text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text;
            }
            catch (DecoderFallbackException)
            {
                var gb18030 = Encoding.GetEncoding(54936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                using (var reader = new StreamReader(new MemoryStream(bytes), gb18030, true))
                    return reader.ReadToEnd();
            }
        }

        private static byte[] Download4399Resource(string address, int maxBytes, bool isImage = false)
        {
            for (int redirects = 0; ; redirects++)
            {
                var request = (HttpWebRequest)WebRequest.Create(address);
                request.AllowAutoRedirect = false;
                request.Timeout = 8000;
                request.ReadWriteTimeout = 8000;
                request.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    int status = (int)response.StatusCode;
                    if (isImage && redirects < 2 &&
                        (status == 301 || status == 302 || status == 303 || status == 307 || status == 308))
                    {
                        Uri target;
                        if (!Uri.TryCreate(request.RequestUri, response.Headers[HttpResponseHeader.Location], out target))
                            throw new WebException("The 4399 image redirect is invalid.");

                        string next = NormalizeCoverAddress(target.AbsoluteUri);
                        if (next == null)
                            throw new WebException("The 4399 image redirected outside its image servers.");
                        address = next;
                        continue;
                    }

                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new WebException("Expected a response from 4399.");

                    using (var stream = response.GetResponseStream())
                    using (var content = new MemoryStream())
                    {
                        var buffer = new byte[8192];
                        int read;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            if (content.Length + read > maxBytes)
                                throw new InvalidDataException("这个网页超出了可导入的大小。");
                            content.Write(buffer, 0, read);
                        }

                        return content.ToArray();
                    }
                }
            }
        }

        private async void OpenPage(Button button, string pageAddress)
        {

            homeStatus.Text = String.Empty;
            selectedHomeButton = button;
            requestedPageAddress = pageAddress;
            if (loadedPageAddress != pageAddress)
                ShowPageLoading(pageAddress);
            library.Hide();
            player.Show();
            UpdateWindowCaption();
            if (openingPage)
                return;

            openingPage = true;
            try
            {
                if (browser == null)
                {
                    browser = new WebView2
                    {
                        Dock = DockStyle.Fill, Visible = false,
                        DefaultBackgroundColor = player.BackColor,
                        CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = browserDataPath }
                    };
                    player.Controls.Add(browser);
                    await browser.EnsureCoreWebView2Async(null);
                    if (IsDisposed || Disposing)
                        return;

                    var core = browser.CoreWebView2;
                    core.Settings.IsWebMessageEnabled = false;
                    core.Settings.AreDefaultContextMenusEnabled = false;
                    if (File.Exists(gameAdScriptPath))
                    {
                        var adScript = FormatH5GameScript(File.ReadAllText(gameAdScriptPath));
                        await core.AddScriptToExecuteOnDocumentCreatedAsync(adScript);
                        if (IsDisposed || Disposing || browser == null || !ReferenceEquals(core, browser.CoreWebView2))
                            return;
                    }

                    if (File.Exists(flashGameScriptPath))
                        RegisterFlashPlayer(core, File.ReadAllText(flashGameScriptPath));

                    core.NavigationStarting += delegate(object navigationSender, CoreWebView2NavigationStartingEventArgs args)
                    {
                        if (args.Uri == BlankPageAddress && loadedPageAddress == null)
                            return;
                        if (!IsExpectedPageAddress(loadedPageAddress, args.Uri))
                        {
                            args.Cancel = true;
                            return;
                        }

                        navigationId = args.NavigationId;
                        ShowPageLoading(loadedPageAddress);
                    };
                    core.NavigationCompleted += delegate(object navigationSender, CoreWebView2NavigationCompletedEventArgs args)
                    {
                        FinishPageNavigation(core, args);
                    };
                    core.NewWindowRequested += delegate(object popupSender, CoreWebView2NewWindowRequestedEventArgs args)
                    {
                        args.Handled = true;
                    };
                }

                if (!player.Visible || requestedPageAddress == null)
                    return;

                if (loadedPageAddress != requestedPageAddress)
                {
                    navigationId = null;
                    loadedPageAddress = requestedPageAddress;
                    var game = selectedHomeButton.Tag as GameEntry;
                    loadedFlashAsset = game != null && game.Address == loadedPageAddress ? game.FlashAsset : null;
                    browser.CoreWebView2.Navigate(loadedPageAddress);
                }
                else if (browser.Visible && WindowState != FormWindowState.Minimized)
                {
                    browser.Focus();
                }
            }
            catch (Exception error)
            {
                if (IsDisposed || Disposing)
                    return;
                RemoveBrowser();
                loadedPageAddress = null;
                loadedFlashAsset = null;
                navigationId = null;
                if (requestedPageAddress == null || !player.Visible)
                    return;

                ShowLibrary();
                var message = requestedPageAddress == Login4399Address ? "登录页面打开失败。" : "游戏打开失败。";
                MessageBox.Show(this, message + Environment.NewLine + error.Message,
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                openingPage = false;
            }
        }

        private void RegisterFlashPlayer(CoreWebView2 core, string script)
        {
            core.AddWebResourceRequestedFilter(LegacyFlashCheckAddress, CoreWebView2WebResourceContext.Script,
                CoreWebView2WebResourceRequestSourceKinds.Document);
            core.AddWebResourceRequestedFilter(StandaloneFlashCheckAddress, CoreWebView2WebResourceContext.Script,
                CoreWebView2WebResourceRequestSourceKinds.Document);
            core.AddWebResourceRequestedFilter("https://*.4399.com/4399swf/upload_swf/*" + FlashFrameSuffix,
                CoreWebView2WebResourceContext.Document, CoreWebView2WebResourceRequestSourceKinds.Document);
            core.WebResourceRequested += delegate(object sender, CoreWebView2WebResourceRequestedEventArgs args)
            {
                string asset = loadedFlashAsset;
                if (asset == null || args.Request.Method != "GET" || !args.Request.Headers.Contains("Referer"))
                    return;

                string referer = args.Request.Headers.GetHeader("Referer");
                bool isLegacyCheck = args.Request.Uri == LegacyFlashCheckAddress ||
                    (args.Request.Uri == StandaloneFlashCheckAddress &&
                     asset.EndsWith("/game1.htm", StringComparison.OrdinalIgnoreCase));
                if (isLegacyCheck && referer == loadedPageAddress)
                {
                    // The obsolete plugin probe replaces the player even when Ruffle is available.
                    args.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(), 200, "OK",
                        "Content-Type: application/javascript\r\nCache-Control: no-store");
                    return;
                }

                string frameAddress = FlashFrameAddress(asset);
                if (frameAddress == asset || args.Request.Uri != frameAddress ||
                    (referer != GameSiteOrigin && referer != loadedPageAddress))
                    return;

                // Ruffle fetches a direct SWF from its original asset origin.
                var content = new MemoryStream(Encoding.UTF8.GetBytes(
                    "<!doctype html><meta charset=utf-8><body style=\"background:#181513;color:white\">" +
                    "正在加载 Flash 播放器…</body>"));
                args.Response = core.Environment.CreateWebResourceResponse(content, 200, "OK",
                    "Content-Type: text/html; charset=utf-8\r\nCache-Control: no-store");
            };

            core.FrameCreated += delegate(object sender, CoreWebView2FrameCreatedEventArgs args)
            {
                string asset = loadedFlashAsset;
                if (asset == null)
                    return;

                var frame = args.Frame;
                string pageAddress = loadedPageAddress;
                string frameAddress = FlashFrameAddress(asset);
                bool isGameFrame = false;
                frame.NavigationStarting += delegate(object frameSender, CoreWebView2NavigationStartingEventArgs navigation)
                {
                    if (isGameFrame && navigation.Uri != frameAddress)
                    {
                        navigation.Cancel = true;
                        return;
                    }

                    isGameFrame = navigation.Uri == frameAddress;
                };
                frame.DOMContentLoaded += async delegate
                {
                    if (!isGameFrame || loadedPageAddress != pageAddress || loadedFlashAsset != asset ||
                        browser == null || !ReferenceEquals(core, browser.CoreWebView2))
                        return;

                    try
                    {
                        await frame.ExecuteScriptAsync(GameScriptCall(script, asset));
                    }
                    catch (Exception)
                    {
                        // The frame can be destroyed when another game is opened.
                    }
                };
            };
        }

        private static bool IsExpectedPageAddress(string expectedAddress, string actualAddress)
        {
            return (expectedAddress != null && expectedAddress == actualAddress) ||
                (expectedAddress == Login4399Address &&
                    (actualAddress == "https://my.4399.com/" || actualAddress == "https://my.4399.com/home/" ||
                    actualAddress == "https://my.4399.com/home" || actualAddress == "https://www.4399.com/"));
        }

        private async Task Check4399Login()
        {
            if (IsDisposed || Disposing || loginOpenedManually)
                return;

            try
            {
                using (var probe = new WebView2
                {
                    Visible = false,
                    CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = browserDataPath }
                })
                {
                    Controls.Add(probe);
                    await probe.EnsureCoreWebView2Async(null);
                    if (IsDisposed || Disposing || loginOpenedManually)
                        return;

                    var core = probe.CoreWebView2;
                    core.Settings.IsWebMessageEnabled = false;
                    var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    ulong? probeNavigation = null;
                    core.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs args)
                    {
                        if (IsExpectedPageAddress(Login4399Address, args.Uri))
                            probeNavigation = args.NavigationId;
                        else
                            args.Cancel = true;
                    };
                    core.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs args)
                    {
                        args.Handled = true;
                    };
                    core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs args)
                    {
                        if (probeNavigation == args.NavigationId)
                            loaded.TrySetResult(args.IsSuccess && IsExpectedPageAddress(Login4399Address, core.Source));
                    };

                    core.Navigate(Login4399Address);
                    if (await Task.WhenAny(loaded.Task, Task.Delay(8000)) != loaded.Task || !await loaded.Task)
                        return;

                    const string readStatus = @"(function () {
                        var login = window.UniLogin;
                        if (!login || typeof login.getUid !== 'function') return null;
                        var uid = Number(login.getUid());
                        return isNaN(uid) ? null : uid > 0;
                    }());";

                    string result = null;
                    for (int attempt = 0; attempt < 4; attempt++)
                    {
                        if (IsDisposed || Disposing || loginOpenedManually ||
                            !IsExpectedPageAddress(Login4399Address, core.Source))
                            return;

                        result = await core.ExecuteScriptAsync(readStatus);
                        if (result == "true" || attempt == 3)
                            break;
                        await Task.Delay(300);
                    }
                    if (IsDisposed || Disposing || loginOpenedManually)
                        return;

                    if (result == "true")
                        loginButton.Text = "已登录";
                    else if (result == "false" && String.IsNullOrEmpty(homeStatus.Text))
                        homeStatus.Text = LoginRequiredText;
                }
            }
            catch (Exception)
            {
                // A failed check leaves the manual sign-in available.
            }
        }

        private async void FinishPageNavigation(CoreWebView2 source, CoreWebView2NavigationCompletedEventArgs args)
        {
            if (IsDisposed || Disposing || browser == null || navigationId != args.NavigationId ||
                !ReferenceEquals(source, browser.CoreWebView2))
                return;

            var activeBrowser = browser;
            var core = activeBrowser.CoreWebView2;
            var address = loadedPageAddress;
            var ready = args.IsSuccess && IsExpectedPageAddress(address, core.Source);
            var signingIn = address == Login4399Address;
            var signedIn = false;
            var returnHome = false;
            if (ready)
            {
                try
                {
                    string script = File.ReadAllText(signingIn ? loginViewScriptPath : gameViewScriptPath);
                    if (!signingIn)
                        script = GameScriptCall(FormatH5GameScript(script), loadedFlashAsset);
                    string result = await core.ExecuteScriptAsync(script);
                    signedIn = signingIn && result == "\"signed-in\"";
                    returnHome = signingIn && (signedIn || result == "\"return-home\"");
                    ready = signingIn ? result == "\"ready\"" || returnHome : result == "true";
                }
                catch (Exception)
                {
                    ready = false;
                }
            }

            if (IsDisposed || Disposing || browser != activeBrowser || navigationId != args.NavigationId)
                return;

            if (!ready)
            {
                loadedPageAddress = null;
                loadedFlashAsset = null;
                navigationId = null;
                ShowPageStatus(signingIn ? "4399 登录页面加载失败。请返回首页后重试。" :
                    "游戏区加载失败。请返回列表后重试。");
                return;
            }

            if (signingIn)
                loginButton.Text = signedIn ? "已登录" : "登录4399";

            if (returnHome)
            {
                loadedPageAddress = null;
                navigationId = null;
                var gameTiles = tiles.Controls.OfType<Button>();
                selectedHomeButton = gameTiles.FirstOrDefault(tile => ((GameEntry)tile.Tag).Id == "219311")
                    ?? gameTiles.FirstOrDefault();
                ShowLibrary();
                return;
            }

            pageStatus.Hide();
            activeBrowser.Show();
            if (player.Visible && WindowState != FormWindowState.Minimized)
                activeBrowser.Focus();
        }

        private void ClearGameBackground()
        {
            requestedPageAddress = null;
            loadedPageAddress = null;
            loadedFlashAsset = null;
            navigationId = null;
            pageStatus.Hide();

            try
            {
                var core = browser == null ? null : browser.CoreWebView2;
                if (core != null)
                {
                    core.Stop();
                    core.Navigate(BlankPageAddress);
                }
            }
            catch (Exception)
            {
                RemoveBrowser();
            }

            homeStatus.Text = "后台已清除";
        }

        private void RemoveBrowser()
        {
            if (browser == null)
                return;

            var oldBrowser = browser;
            browser = null;
            player.Controls.Remove(oldBrowser);
            oldBrowser.Dispose();
        }

        private void ShowPageLoading(string address)
        {
            ShowPageStatus(address == Login4399Address ? "正在打开 4399 登录页面…" :
                "正在加载《" + selectedHomeButton.AccessibleName + "》…");
        }

        private void ShowPageStatus(string message)
        {
            if (browser != null)
                browser.Hide();
            pageStatus.Text = message;
            pageStatus.Show();
        }

        private void ShowLibrary()
        {
            player.Hide();
            if (showingDouyin)
            {
                resumeGamePlayer = false;
                return;
            }

            library.Show();
            UpdateWindowCaption();
            (selectedHomeButton ?? importButton).Focus();
        }

        private void SwitchWindow()
        {
            if (showingDouyin)
            {
                douyin.DeactivateView();
                douyin.Hide();
                showingDouyin = false;

                if (resumeGamePlayer && selectedHomeButton != null && requestedPageAddress != null)
                    OpenPage(selectedHomeButton, requestedPageAddress);
                else
                    ShowLibrary();
                return;
            }

            resumeGamePlayer = player.Visible;
            showingDouyin = true;
            player.Hide();
            library.Hide();
            douyin.Show();
            douyin.BringToFront();
            UpdateWindowCaption();
            douyin.Open();
        }

        private bool HasCaptionBack()
        {
            return showingDouyin ? douyin.CanReturnToList : player != null && player.Visible;
        }

        private void GoBack()
        {
            if (showingDouyin)
                douyin.BackToList();
            else
                ShowLibrary();
        }

        private void UpdateWindowCaption()
        {
            bool hasBack = HasCaptionBack();
            string caption = showingDouyin ? DouyinCaption : WindowCaption;
            captionBar.UpdateMode(showingDouyin, hasBack);
            Text = (hasBack ? BackCaption : String.Empty) + SwitchCaption + caption;
        }

        private void SetWindowOpacity(int percent)
        {
            Opacity = percent / 100.0;
            captionBar.UpdateOpacity(percent);
            foreach (ToolStripMenuItem item in opacityMenu.Items)
                item.Checked = (int)item.Tag == percent;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.Style &= ~WindowCaptionStyle;
                parameters.Style |= WindowSizingFrameStyle | WindowMinimizeStyle | WindowMaximizeStyle;
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            shortcuts = new WindowShortcuts(Handle);
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (shortcuts != null)
            {
                shortcuts.Dispose();
                shortcuts = null;
            }
            base.OnHandleDestroyed(e);
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (shortcuts != null && !shortcuts.IsRegistered)
                MessageBox.Show(this, "快捷键注册失败。你仍可用标题栏和任务栏折叠、展开窗口。",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            await Check4399Login();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (captionBar != null)
                captionBar.UpdateMaximizeButton();
            if (WindowState != FormWindowState.Minimized)
                expandedState = WindowState;
        }

        protected override void OnDeactivate(EventArgs e)
        {
            if (shortcuts != null)
                shortcuts.CancelCollapse();
            base.OnDeactivate(e);
        }

        protected override void WndProc(ref Message message)
        {
            int hit = (int)message.WParam.ToInt64();
            if (message.Msg == NonClientDoubleClickMessage &&
                (hit == CaptionHit || (hit >= FirstSizingHit && hit <= LastSizingHit)))
            {
                message.Result = IntPtr.Zero;
                return;
            }

            var command = WindowShortcut.None;
            if (message.Msg == WindowShortcuts.InputMessage && shortcuts != null)
            {
                command = shortcuts.Read(message.LParam,
                    WindowState == FormWindowState.Minimized, GetForegroundWindow() == Handle);
            }

            base.WndProc(ref message);

            if (command == WindowShortcut.Collapse && GetForegroundWindow() == Handle)
                WindowState = FormWindowState.Minimized;
            if (command == WindowShortcut.Expand && WindowState == FormWindowState.Minimized)
            {
                var previousState = expandedState;
                ShowWindow(Handle, RestoreWindow);
                WindowState = previousState;
                Activate();
            }
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr window, int command);
    }
}
