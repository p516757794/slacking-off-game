param(
    [Parameter(Mandatory = $true)]
    [string]$PlanPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms

$stage = [IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($PlanPath))
$updatesRoot = [IO.Path]::GetFullPath((Join-Path $env:LOCALAPPDATA 'MiniGameWindow\Updates'))
if ([IO.Path]::GetDirectoryName($stage) -ne $updatesRoot -or
    [IO.Path]::GetFileName($stage) -notmatch '^[a-f0-9]{32}$' -or
    [IO.Path]::GetFullPath($PlanPath) -ne (Join-Path $stage 'plan.json')) {
    [void][Windows.Forms.MessageBox]::Show('更新临时目录无效，请重新下载更新。', '游戏小窗更新')
    exit 1
}

$log = Join-Path $stage 'update.log'
$payload = Join-Path $stage 'payload'
$backup = Join-Path $stage 'backup'
$touched = [Collections.Generic.List[object]]::new()
$guard = $null
$guardHeld = $false
$parentExited = $false
$restart = $false
$failure = $null
$install = $null
try {
    $plan = Get-Content -LiteralPath $PlanPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $install = [IO.Path]::GetFullPath([string]$plan.installPath)
    if (!(Test-Path -LiteralPath $install -PathType Container) -or
        ([IO.File]::GetAttributes($install) -band [IO.FileAttributes]::ReparsePoint)) {
        throw '安装目录不可用或属于链接目录，请将便携包解压到普通文件夹后重试。'
    }
    if ([string]$plan.version -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+$') {
        throw '更新版本号无效。'
    }

    $parentProcess = $null
    try { $parentProcess = [Diagnostics.Process]::GetProcessById([int]$plan.parentId) }
    catch [ArgumentException] { }
    if ($null -ne $parentProcess) {
        try {
            if ($parentProcess.StartTime.ToUniversalTime().Ticks.ToString() -eq [string]$plan.parentStartTicks) {
                if (!$parentProcess.WaitForExit(60000)) {
                    throw '旧小窗尚未退出，请关闭后重新更新。'
                }
            }
        }
        finally { $parentProcess.Dispose() }
    }
    $parentExited = $true
    $guard = [Threading.Mutex]::new($false, 'Local\MiniGameWindow.v1')
    try { $guardHeld = $guard.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $guardHeld = $true }
    if (!$guardHeld) { throw '另一个小窗正在运行，请关闭后重新更新。' }

    $manifestPath = Join-Path $payload 'update-manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.version -ne $plan.version -or @($manifest.files).Count -eq 0) {
        throw '更新清单与目标版本不一致。'
    }
    $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $records = [Collections.Generic.List[object]]::new()
    foreach ($file in $manifest.files) {
        $name = [string]$file.name
        if ([string]::IsNullOrWhiteSpace($name) -or $name -ne [IO.Path]::GetFileName($name) -or
            $name.IndexOfAny([IO.Path]::GetInvalidFileNameChars()) -ge 0 -or
            $name.EndsWith('.') -or $name.EndsWith(' ') -or $name -eq 'update-manifest.json' -or
            !$names.Add($name)) {
            throw '更新包包含无效或重复的文件名。'
        }
        $source = [IO.Path]::GetFullPath((Join-Path $payload $name))
        $destination = [IO.Path]::GetFullPath((Join-Path $install $name))
        if ([IO.Path]::GetDirectoryName($source) -ne $payload -or
            [IO.Path]::GetDirectoryName($destination) -ne $install) {
            throw '更新文件超出了程序目录。'
        }
        if (!(Test-Path -LiteralPath $source -PathType Leaf) -or
            ([IO.File]::GetAttributes($source) -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Item -LiteralPath $source).Length -ne [long]$file.size -or
            (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash -ine [string]$file.sha256) {
            throw "更新文件校验失败：$name"
        }
        $exists = Test-Path -LiteralPath $destination
        if ($exists) {
            if (!(Test-Path -LiteralPath $destination -PathType Leaf) -or
                ([IO.File]::GetAttributes($destination) -band [IO.FileAttributes]::ReparsePoint)) {
                throw "目标位置不是普通程序文件：$name"
            }
            $handle = [IO.File]::Open($destination, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
            $handle.Dispose()
        }
        $records.Add([pscustomobject]@{ name = $name; existed = $exists })
    }
    foreach ($required in @('MiniGameWindow.exe', 'MiniGameWindow.exe.config', 'Apply-Update.ps1',
        'Microsoft.Web.WebView2.Core.dll', 'Microsoft.Web.WebView2.WinForms.dll', 'WebView2Loader.dll',
        'Show4399Game.js', 'Show4399Login.js', 'Show4399FlashGame.js', 'Hide4399GameAds.js', 'ShowDouyin.js')) {
        if (!$names.Contains($required)) { throw "更新包缺少文件：$required" }
    }
    if ([Diagnostics.FileVersionInfo]::GetVersionInfo((Join-Path $payload 'MiniGameWindow.exe')).FileVersion -ne
        ([string]$plan.version).Substring(1) + '.0') {
        throw '程序版本与发布版本不一致。'
    }

    [void][IO.Directory]::CreateDirectory($backup)
    # Save every existing managed file before the first replacement.
    foreach ($record in $records) {
        if ($record.existed) {
            [IO.File]::Copy((Join-Path $install $record.name), (Join-Path $backup $record.name), $false)
        }
    }
    $records.ToArray() | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $stage 'rollback.json') -Encoding UTF8
    foreach ($record in $records) {
        $touched.Add($record)
        [IO.File]::Copy((Join-Path $payload $record.name), (Join-Path $install $record.name), $true)
    }
    # Keep the installed manifest in sync with the verified application files.
    $manifestTarget = Join-Path $install 'update-manifest.json'
    if (Test-Path -LiteralPath $manifestTarget) {
        if (!(Test-Path -LiteralPath $manifestTarget -PathType Leaf) -or
            ([IO.File]::GetAttributes($manifestTarget) -band [IO.FileAttributes]::ReparsePoint)) {
            throw '原有更新清单不是普通文件。'
        }
        [IO.File]::Copy($manifestTarget, (Join-Path $backup 'update-manifest.json'), $false)
    }
    $manifestRecord = [pscustomobject]@{ name = 'update-manifest.json'; existed = (Test-Path -LiteralPath $manifestTarget) }
    $touched.Add($manifestRecord)
    [IO.File]::Copy($manifestPath, $manifestTarget, $true)
    'Update completed.' | Set-Content -LiteralPath $log -Encoding UTF8
    $restart = $true
}
catch {
    $failure = $_.Exception.Message
    $rollbackFailed = $false
    for ($index = $touched.Count - 1; $index -ge 0; $index--) {
        $record = $touched[$index]
        $destination = [IO.Path]::GetFullPath((Join-Path $install $record.name))
        try {
            if ([IO.Path]::GetDirectoryName($destination) -ne $install) { throw '恢复文件的目标路径无效。' }
            if ($record.existed) {
                [IO.File]::Copy((Join-Path $backup $record.name), $destination, $true)
            }
            elseif (Test-Path -LiteralPath $destination -PathType Leaf) {
                Remove-Item -LiteralPath $destination -Force
            }
        }
        catch {
            $rollbackFailed = $true
            $failure += [Environment]::NewLine + '恢复失败：' + $record.name + ' - ' + $_.Exception.Message
        }
    }
    $restart = $parentExited -and $guardHeld -and !$rollbackFailed
    try { $failure | Set-Content -LiteralPath $log -Encoding UTF8 } catch { }
    [void][Windows.Forms.MessageBox]::Show($failure + [Environment]::NewLine +
        '日志和备份位置：' + $stage, '游戏小窗更新', 'OK', 'Error')
}
finally {
    if ($guardHeld) { $guard.ReleaseMutex() }
    if ($null -ne $guard) { $guard.Dispose() }
}
if ($restart) {
    try {
        $program = Join-Path $install 'MiniGameWindow.exe'
        Start-Process -FilePath $program -WorkingDirectory $install
    }
    catch {
        [void][Windows.Forms.MessageBox]::Show('自动重启失败，请手动打开 MiniGameWindow.exe。' + $_.Exception.Message,
            '游戏小窗更新')
    }
}
if ($null -ne $failure) { exit 1 }
