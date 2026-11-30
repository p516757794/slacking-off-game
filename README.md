# 游戏小窗

一个 Windows 桌面小窗，可以在同一个窗口里玩部分 4399 网页游戏、浏览抖音，并调节窗口大小与不透明度。

## 下载与运行

[直接下载 Windows x64 便携版 v0.1.0](https://github.com/p516757794/slacking-off-game/raw/refs/heads/main/downloads/MiniGameWindow-v0.1.0-win-x64.zip)。下载完成后，完整解压并双击 `MiniGameWindow.exe`。下载文件可用 [SHA-256 校验文件](https://github.com/p516757794/slacking-off-game/blob/main/downloads/MiniGameWindow-v0.1.0-win-x64.zip.sha256) 核对。

- 面向 Windows 11 x64 和 Windows 10 22H2 x64，系统已内置所需的 .NET Framework 4.8 或更高版本。
- 首次启动会检测 Microsoft Edge WebView2 Runtime。缺失时点击「下载并安装」，小窗会从微软下载并验证安装程序的签名，随后打开安装程序。安装完成后会重新检测并继续启动。
- 自动下载失败时，可以点击弹窗中的「微软官方下载页」手动安装。联网游戏、游戏搜索和抖音需要网络。

## 使用

- 左上角的「游戏 ⇄」和「抖音 ⇄」用来切换页面。播放时点击返回箭头回到列表。
- 单按 `Ctrl` 折叠窗口，按 `Ctrl+Alt` 展开。透明度默认 50%，可用顶部滑条或右键标题栏调整。
- 游戏首页可以清除后台、登录 4399、搜索并导入游戏。Flash 游戏由 Ruffle 支持部分内容，能否游玩取决于游戏和网站当前的状态。
- 从小窗内登录 4399 或抖音。游戏进度随账号同步与否取决于游戏本身。

## 数据与兼容性

游戏列表存放在 `%LOCALAPPDATA%\MiniGameWindow\GameList.tsv`。同目录下的 WebView2 配置包含网站登录状态、缓存等个人数据。备份收藏时只需复制游戏列表，发布或分享程序时请使用便携包。

报告问题时请提供游戏名称或链接、Windows 版本和发生问题的操作步骤。截图请避开账号资料、登录码及其他私人信息。页面布局和游戏入口可能随网站调整。

## 从源码构建

在 Windows x64 的项目目录中打开 Windows PowerShell，运行 `.\Build-Release.ps1`。生成的 ZIP 和 SHA-256 文件位于 `dist`。开发时也可使用 `启动游戏小窗.cmd` 从源码启动。

第三方依赖见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)。
