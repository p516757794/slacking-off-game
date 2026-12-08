$ErrorActionPreference = 'Stop'

try {
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing

    if ($env:PROCESSOR_ARCHITECTURE -ne 'AMD64') {
        throw 'This copy requires 64-bit Windows PowerShell on an x64 system.'
    }

    $libraryFolder = Join-Path $PSScriptRoot 'lib'
    $coreAssembly = Join-Path $libraryFolder 'Microsoft.Web.WebView2.Core.dll'
    $formsAssembly = Join-Path $libraryFolder 'Microsoft.Web.WebView2.WinForms.dll'
    $loader = Join-Path $libraryFolder 'WebView2Loader.dll'
    if (!(Test-Path -LiteralPath $loader -PathType Leaf)) {
        throw 'WebView2Loader.dll is missing. Keep the lib folder beside this launcher.'
    }

    # Make the bundled native loader available only to this process.
    $env:Path = $libraryFolder + [IO.Path]::PathSeparator + $env:Path
    [void][Reflection.Assembly]::LoadFrom($coreAssembly)
    [void][Reflection.Assembly]::LoadFrom($formsAssembly)

    $gbk = [Text.Encoding]::GetEncoding(936)
    $windowSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GameWindow.cs'), $gbk)
    $shortcutSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WindowShortcuts.cs'), $gbk)
    $douyinSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DouyinView.cs'), $gbk)
    $captionSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WindowCaptionBar.cs'), $gbk)
    $surfaceSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WindowSurface.cs'), $gbk)
    $resizeSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WindowResize.cs'), $gbk)
    $runtimeSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'WebViewRuntime.cs'), $gbk)
    $updateSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AppUpdater.cs'), $gbk)
    $versionSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'ReleaseVersion.cs'), $gbk)
    $references = @('System.dll', 'System.Core.dll', 'System.Windows.Forms.dll', 'System.Drawing.dll', 'System.Net.Http.dll', 'System.Xml.dll', 'System.Runtime.Serialization.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', $coreAssembly, $formsAssembly)
    $sources = @($windowSource, $shortcutSource, $douyinSource, $captionSource, $resizeSource, $surfaceSource, $runtimeSource, $versionSource, $updateSource) -join [Environment]::NewLine
    Add-Type -TypeDefinition $sources -Language CSharp -ReferencedAssemblies $references -IgnoreWarnings
    [MiniGameWindow.GameWindow]::Run($PSScriptRoot)
}
catch {
    $details = ($_ | Out-String).Trim()
    [void][System.Windows.Forms.MessageBox]::Show($details, 'Game window startup', [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error)
    exit 1
}
