# 运行游戏并抓帧：生成临时视频与拼图，验证后自动清理中间产物。
# 用法：pwsh -File tools/captureRun.ps1 -Seconds 4 -SheetName menu

param(
    [int]$Seconds = 4,
    [string]$SheetName = "capture"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$godot = "D:\Godot\4.7.2\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$tmp = Join-Path $env:TEMP "cirnoCapture"
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

$movie = Join-Path $tmp "run.avi"
$outDir = Join-Path $root "preview"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$sheet = Join-Path $outDir "capture_$SheetName.png"
$frames = $Seconds * 30

if (Test-Path $movie) { Remove-Item $movie -Force }

& $godot --path $root --write-movie $movie --fixed-fps 30 --quit-after $frames | Out-Null

if (-not (Test-Path $movie)) {
    throw "no movie produced"
}

ffmpeg -hide_banner -loglevel error -y -i $movie -vf "fps=2,scale=640:-1,tile=3x2" -frames:v 1 $sheet

# 清理中间产物，只保留联系表
Remove-Item $movie -Force -ErrorAction SilentlyContinue
Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue

Write-Output "sheet=$sheet"
