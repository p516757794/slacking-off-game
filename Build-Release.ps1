param(
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+$')]
    [string]$Version
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$versionSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ReleaseVersion.cs') -Raw
$match = [regex]::Match($versionSource, 'const string Number = "(?<version>[0-9]+\.[0-9]+\.[0-9]+)";')
if (!$match.Success) { throw 'ReleaseVersion.cs has no valid version.' }
$sourceVersion = 'v' + $match.Groups['version'].Value
if (!$Version) { $Version = $sourceVersion }
if ($Version -ne $sourceVersion) { throw 'The package version must match ReleaseVersion.cs.' }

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
    'WindowShortcuts.cs', 'DouyinView.cs', 'WebViewRuntime.cs', 'AppUpdater.cs', 'ReleaseVersion.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$core = Join-Path $lib 'Microsoft.Web.WebView2.Core.dll'
$forms = Join-Path $lib 'Microsoft.Web.WebView2.WinForms.dll'
$application = Join-Path $package 'MiniGameWindow.exe'
$options = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:936',
    "/out:$application", '/reference:System.Net.Http.dll', '/reference:System.Xml.dll', '/reference:System.Runtime.Serialization.dll',
    '/reference:System.IO.Compression.dll', '/reference:System.IO.Compression.FileSystem.dll', "/reference:$core", "/reference:$forms")

& $compiler @options @sourceFiles
if ($LASTEXITCODE -ne 0) {
    throw "C# compilation failed with exit code $LASTEXITCODE."
}

$config = "$application.config"
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'App.config') -Destination $config -Force
$include = @(
    'README.md', 'THIRD-PARTY-NOTICES.md', 'Show4399Game.js', 'Show4399Login.js',
    'Show4399FlashGame.js', 'Hide4399GameAds.js', 'ShowDouyin.js', 'Apply-Update.ps1'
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
$manifestFiles = @($archiveFiles | ForEach-Object {
    [ordered]@{
        name = [IO.Path]::GetFileName($_)
        size = (Get-Item -LiteralPath $_).Length
        sha256 = (Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash.ToLowerInvariant()
    }
})
$manifest = Join-Path $package 'update-manifest.json'
$manifestJson = [ordered]@{ version = $Version; files = $manifestFiles } | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText($manifest, $manifestJson, [Text.UTF8Encoding]::new($false))
$archiveFiles += $manifest
$archive = "$package.zip"
Compress-Archive -LiteralPath $archiveFiles -DestinationPath $archive -Force
$sha256 = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
"$sha256  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath "$archive.sha256" -Encoding ascii
Write-Output $archive
