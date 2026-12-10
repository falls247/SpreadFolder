# 改名前の旧版のデータ（設定・登録フォルダ・登録ファイル・登録ペイン・ブックマーク・ピン留め・利用記録・並び順）を
# SpreadFolder のデータフォルダ（%LOCALAPPDATA%\SpreadFolder）へコピーします。旧版のフォルダは読むだけで、変えません。
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\migrate-data.ps1
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\migrate-data.ps1 -WhatIf
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\migrate-data.ps1 -From <旧版のデータフォルダ> -Force
#
#   -From            旧版のデータフォルダ。省略すると %LOCALAPPDATA% の直下から、データファイルの組み合わせで探す
#                    （見つからない・2 つ以上あるときは止まるので、-From で指定する）
#   -To              コピー先（既定 %LOCALAPPDATA%\SpreadFolder。--data-dir で使うフォルダへ移すときに指定）
#   -Force           コピー先にデータがあっても上書きする（上書きする前に、コピー先の backup-<日時> フォルダへ退避する）
#   -IncludeWebData  Web ページのタブのデータ（WebView2\：Cookie・サイトのログイン）もコピーする
#   -WhatIf          何をコピーするかだけ表示して、何も書かない
#
# 先に SpreadFolder と旧版を両方とも終了してください（SpreadFolder が起動中だと、終了するときに読み込んだ内容で上書きされるため、
# このスクリプトは止まります）。データファイルの一覧は docs/specification.md の「1. データの置き場所」。
# このファイルは UTF-8（BOM 付き）で保存してください（Windows PowerShell 5.1 が日本語を正しく読むため）。

[CmdletBinding(SupportsShouldProcess = $true)]
param(
    [string]$From,
    [string]$To = (Join-Path $env:LOCALAPPDATA 'SpreadFolder'),
    [switch]$Force,
    [switch]$IncludeWebData
)

$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch { }

# 引き継ぐデータファイル（docs/specification.md §1）。thumbs\（サムネイルのキャッシュ）と logs\ は引き継がない。
$DataFiles = @(
    'settings.json',
    'registered_folders.json',
    'registered_files.json',
    'registered_panes.json',
    'bookmarks.json',
    'pins.json',
    'history.json',
    'excluded.json',
    'card_order.json'
)

function Stop-WithError([string]$message) {
    Write-Host $message -ForegroundColor Red
    exit 1
}

function Get-FullPath([string]$path) {
    return [IO.Path]::GetFullPath($path).TrimEnd('\')
}

# 旧版のデータフォルダらしいか：settings.json と registered_folders.json があり、settings.json にこのアプリのキーがある。
function Test-DataFolder([string]$dir) {
    $settings = Join-Path $dir 'settings.json'
    if (-not (Test-Path -LiteralPath $settings -PathType Leaf)) { return $false }
    if (-not (Test-Path -LiteralPath (Join-Path $dir 'registered_folders.json') -PathType Leaf)) { return $false }
    try {
        $text = [IO.File]::ReadAllText($settings, [Text.Encoding]::UTF8)
    }
    catch {
        return $false
    }
    return ($text -match '"open_tabs"') -and ($text -match '"sidebar_collapsed_sections"|"card_shape"')
}

function Test-SpreadFolderRunning {
    $mutex = $null
    try {
        return [Threading.Mutex]::TryOpenExisting('Local\SpreadFolder.SingleInstance', [ref]$mutex)
    }
    catch [UnauthorizedAccessException] {
        return $true # 管理者として起動された SpreadFolder
    }
    catch {
        return $false
    }
    finally {
        if ($mutex) { $mutex.Dispose() }
    }
}

# ---- コピー元とコピー先を決める -----------------------------------------------------------------
$target = Get-FullPath $To

if ($From) {
    $source = Get-FullPath $From
    if (-not (Test-Path -LiteralPath $source -PathType Container)) {
        Stop-WithError "フォルダが見つかりません: $source"
    }
    if (-not (Test-DataFolder $source)) {
        Stop-WithError "旧版のデータフォルダではないようです（settings.json と registered_folders.json がない、または中身が違う）: $source"
    }
}
else {
    $candidates = @(Get-ChildItem -LiteralPath $env:LOCALAPPDATA -Directory -ErrorAction SilentlyContinue |
        Where-Object { (Get-FullPath $_.FullName) -ne $target -and (Test-DataFolder $_.FullName) } |
        ForEach-Object { Get-FullPath $_.FullName })
    if ($candidates.Count -eq 0) {
        Stop-WithError "旧版のデータフォルダが $env:LOCALAPPDATA の直下に見つかりません。-From で指定してください。"
    }
    if ($candidates.Count -gt 1) {
        Write-Host '旧版のデータフォルダらしいものが 2 つ以上あります。-From でどれかを指定してください:' -ForegroundColor Yellow
        foreach ($c in $candidates) { Write-Host "  $c" }
        exit 1
    }
    $source = $candidates[0]
}

if ($source -eq $target) {
    Stop-WithError "コピー元とコピー先が同じです: $source"
}

if (Test-SpreadFolderRunning) {
    Stop-WithError 'SpreadFolder が起動中です。トレイのアイコンの「終了」で終了してから、もう一度実行してください。'
}

$files = @($DataFiles | Where-Object { Test-Path -LiteralPath (Join-Path $source $_) -PathType Leaf })
$webData = Join-Path $source 'WebView2'
$copyWeb = $IncludeWebData -and (Test-Path -LiteralPath $webData -PathType Container)

Write-Host "コピー元: $source"
Write-Host "コピー先: $target"
Write-Host ('コピーするもの: ' + ($files -join ', ') + $(if ($copyWeb) { ', WebView2\' } else { '' }))

# ---- コピー先にデータがあるか（初回起動で作られた settings.json なども含む） ---------------------
$existing = @($DataFiles | Where-Object { Test-Path -LiteralPath (Join-Path $target $_) -PathType Leaf })
if ($copyWeb -and (Test-Path -LiteralPath (Join-Path $target 'WebView2'))) { $existing += 'WebView2' }
if ($existing.Count -gt 0 -and -not $Force) {
    Write-Host ''
    Write-Host ('コピー先にすでにデータがあります: ' + ($existing -join ', ')) -ForegroundColor Yellow
    Write-Host '上書きするときは -Force を付けて実行してください（上書きする前に、コピー先の backup-<日時> フォルダへ退避します）。'
    exit 1
}

# ---- 退避してからコピーする ---------------------------------------------------------------------
if (-not (Test-Path -LiteralPath $target)) {
    if ($PSCmdlet.ShouldProcess($target, 'フォルダを作る')) {
        New-Item -ItemType Directory -Path $target | Out-Null
    }
}

if ($existing.Count -gt 0) {
    $backup = Join-Path $target ('backup-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
    if ($PSCmdlet.ShouldProcess($backup, ('退避する: ' + ($existing -join ', ')))) {
        New-Item -ItemType Directory -Path $backup | Out-Null
        foreach ($name in $existing) {
            Move-Item -LiteralPath (Join-Path $target $name) -Destination (Join-Path $backup $name)
        }
        Write-Host "コピー先にあったデータを退避しました: $backup"
    }
}

foreach ($name in $files) {
    $dest = Join-Path $target $name
    if ($PSCmdlet.ShouldProcess($dest, "コピーする（$name）")) {
        Copy-Item -LiteralPath (Join-Path $source $name) -Destination $dest
    }
}

if ($copyWeb) {
    if ($PSCmdlet.ShouldProcess((Join-Path $target 'WebView2'), 'コピーする（WebView2\）')) {
        Copy-Item -LiteralPath $webData -Destination $target -Recurse
    }
}

if ($WhatIfPreference) {
    Write-Host ''
    Write-Host '-WhatIf のため、何も書いていません。'
    exit 0
}

Write-Host ''
Write-Host "引き継ぎました（$($files.Count) ファイル）。SpreadFolder を起動すると、旧版の登録・設定が出ます。" -ForegroundColor Green
Write-Host "旧版のフォルダはそのまま残してあります（不要になったら消してかまいません）: $source"

# ログオン時の起動は Windows の登録（HKCU の Run キー）を正とするため、設定をコピーしても引き継がれない（docs/specification.md）。
try {
    $settingsText = [IO.File]::ReadAllText((Join-Path $source 'settings.json'), [Text.Encoding]::UTF8)
    if ($settingsText -match '"start_at_login"\s*:\s*true') {
        Write-Host ''
        Write-Host '旧版で「ログオン時に起動」を使っていました。SpreadFolder の設定で入れ直し、旧版の側は切ってください（旧版の登録は残っているため、ログオン時に旧版が起動します）。' -ForegroundColor Yellow
    }
}
catch { }
