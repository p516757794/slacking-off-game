param(
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')]
    [string]$Version = 'v0.1.3'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework C# compiler is required.'
}

$lib = Join-Path $PSScriptRoot 'lib'
$dist = Join-Path $PSScriptRoot 'dist'
$package = Join-Path $dist "MiniGameWindow-$Version-win-x64"
[void][IO.Directory]::CreateDirectory($package)

$sourceFiles = @('Program.cs', 'GameWindow.cs', 'WindowCaptionBar.cs', 'WindowResize.cs', 'WindowSurface.cs',
    'WindowShortcuts.cs', 'DouyinView.cs', 'WebViewRuntime.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$core = Join-Path $lib 'Microsoft.Web.WebView2.Core.dll'
$forms = Join-Path $lib 'Microsoft.Web.WebView2.WinForms.dll'
$application = Join-Path $package 'MiniGameWindow.exe'
$options = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:936',
    "/out:$application", '/reference:System.Net.Http.dll', "/reference:$core", "/reference:$forms")

& $compiler @options @sourceFiles
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE."
}

$config = "$application.config"
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'App.config') -Destination $config -Force
$include = @(
    'README.md', 'THIRD-PARTY-NOTICES.md', 'Show4399Game.js', 'Show4399Login.js',
    'Show4399FlashGame.js', 'Hide4399GameAds.js', 'ShowDouyin.js'
)
$libraries = @('Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll',
    'WebView2Loader.dll', 'WebView2-LICENSE.txt', 'WebView2-NOTICE.txt')
$inputs = @($include | ForEach-Object { Join-Path $PSScriptRoot $_ }) +
    @($libraries | ForEach-Object { Join-Path $lib $_ })
foreach ($file in $inputs) {
    Copy-Item -LiteralPath $file -Destination $package -Force
}

$archiveFiles = @($application, $config) +
    @(@($include + $libraries) | ForEach-Object { Join-Path $package $_ })
$archive = "$package.zip"
Compress-Archive -LiteralPath $archiveFiles -DestinationPath $archive -Force
$sha256 = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
"$sha256  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
Write-Output $archive
