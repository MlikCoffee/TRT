# 快照脚本（Git 未安装期间的临时版本控制）
#
# 用法：
#   .\备份快照.ps1                 # 打一个快照
#   .\备份快照.ps1 -Note "改了什么" # 打快照并写备注
#
# 快照位置：E:\APP\TRTrajectory\TRT1\_snapshots\
# 每个快照是一个 zip，只含源码，不含 bin/obj/Test/Document 等大目录。

param(
    [string]$Note = ""
)

$ErrorActionPreference = 'Stop'

$root = 'E:\APP\TRTrajectory\TRT1'
$snapDir = Join-Path $root '_snapshots'
if (-not (Test-Path -LiteralPath $snapDir)) { New-Item -ItemType Directory -Path $snapDir -Force | Out-Null }

$stamp = Get-Date -Format 'yyyyMMdd_HHmmss'
$safeNote = if ($Note) { '_' + ($Note -replace '[\\/:*?"<>|\s]+', '-') } else { '' }
$zipPath = Join-Path $snapDir "TRT_$stamp$safeNote.zip"

# 需要备份的内容（相对路径）
$include = @(
    'TRT\Ui',
    'TRT\Nx',
    'TRT\Data',
    'TRT\Diagnostics',
    'TRT\Piece',
    'TRT\Program.cs',
    'TRT\IsExternalInit.cs',
    'TRT\TRT.csproj',
    'TRT\App.config',
    'TRT\app.manifest',
    'TRT\项目状态.md',
    'TRT\项目框架User.md',
    'TRT\Icon\TRT_Icon.ico',
    'TRT\Icon\TRT_Icon_tight.ico',
    'TrtNxServer\TrtNxServer.cs',
    'TrtNxServer\ClientTest\TrtNxClientTest.cs',
    'TRT1.sln',
    'README_NXOpen接入.md',
    '.gitignore',
    '备份快照.ps1'
)

$tempDir = Join-Path $env:TEMP ("trtsnap_" + $stamp)
New-Item -ItemType Directory -Path $tempDir -Force | Out-Null

$copied = 0
foreach ($rel in $include) {
    $src = Join-Path $root $rel
    if (-not (Test-Path -LiteralPath $src)) { continue }

    $dst = Join-Path $tempDir $rel
    $dstParent = Split-Path $dst -Parent
    if (-not (Test-Path -LiteralPath $dstParent)) { New-Item -ItemType Directory -Path $dstParent -Force | Out-Null }

    if ((Get-Item -LiteralPath $src).PSIsContainer) {
        Copy-Item -LiteralPath $src -Destination $dst -Recurse -Force
        $copied += (Get-ChildItem -LiteralPath $src -Recurse -File).Count
    } else {
        Copy-Item -LiteralPath $src -Destination $dst -Force
        $copied++
    }
}

# 记录本次快照的元信息
$info = @"
时间: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
备注: $Note
文件数: $copied
机器: $env:COMPUTERNAME
"@
[System.IO.File]::WriteAllText((Join-Path $tempDir '_snapshot_info.txt'), $info, (New-Object System.Text.UTF8Encoding($true)))

if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Compress-Archive -Path (Join-Path $tempDir '*') -DestinationPath $zipPath -CompressionLevel Optimal
Remove-Item -LiteralPath $tempDir -Recurse -Force -ErrorAction SilentlyContinue

$size = [math]::Round((Get-Item -LiteralPath $zipPath).Length / 1KB, 1)
"快照已创建: $zipPath"
"  文件数: $copied   大小: $size KB"
if ($Note) { "  备注: $Note" }

# 只保留最近 30 个快照
$all = Get-ChildItem -LiteralPath $snapDir -File -Filter 'TRT_*.zip' | Sort-Object LastWriteTime -Descending
if ($all.Count -gt 30) {
    $all | Select-Object -Skip 30 | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName -Force
        "  已清理旧快照: $($_.Name)"
    }
}
