# 网络联机测试：单次启动 1 个房主 + N 个客户端实例
# 用法：
#   pwsh scripts/tools/netTest.ps1 -Clients 2 -Duration 20
#   pwsh scripts/tools/netTest.ps1 -Clients 3 -Duration 20 -Record
param(
    [int]$Clients = 2,
    [string]$Ip = "127.0.0.1",
    [int]$Port = 7777,
    [int]$Duration = 20,
    [switch]$Record
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$godot = "D:\Godot\4.7.2\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"

if (-not (Test-Path $godot)) {
    throw "未找到 Godot: $godot"
}

$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$logDir = Join-Path $root "logs\netTest-$stamp"
New-Item -ItemType Directory -Path $logDir -Force | Out-Null

$instances = @()

function Start-Instance {
    param(
        [string]$Name,
        [string]$Scene,
        [string[]]$ExtraArgs
    )

    $arguments = @("--path", $root, $Scene)
    $moviePath = Join-Path $logDir "$Name.avi"

    if ($Record) {
        $arguments += @("--write-movie", $moviePath, "--fixed-fps", "30")
    }

    $arguments += @("--")
    $arguments += $ExtraArgs

    $stdout = Join-Path $logDir "$Name.log"
    $stderr = Join-Path $logDir "$Name.err.log"

    $process = Start-Process -FilePath $godot -ArgumentList $arguments -NoNewWindow -PassThru `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr

    Write-Host "  启动 $Name (pid=$($process.Id))"
    return [pscustomobject]@{ Name = $Name; Process = $process; Log = $stdout }
}

Write-Host "网络测试开始：房主 1 + 客户端 $Clients，端口 $Port，日志目录 $logDir"

$instances += Start-Instance -Name "host" -Scene "res://scenes/mapDroneView/mapSelect.tscn" -ExtraArgs @("--net-test-host=$Port")
Start-Sleep -Seconds 3

for ($i = 1; $i -le $Clients; $i++) {
    $instances += Start-Instance -Name "client$i" -Scene "res://scenes/ui/screens/mainMenu.tscn" `
        -ExtraArgs @("--net-test-client=$Ip`:$Port")
    Start-Sleep -Milliseconds 400
}

Write-Host "等待 $Duration 秒，让各实例完成建房/连接/同步…"
Start-Sleep -Seconds $Duration

foreach ($instance in $instances) {
    if (!$instance.Process.HasExited) {
        Stop-Process -Id $instance.Process.Id -Force -ErrorAction SilentlyContinue
    }
}

Start-Sleep -Milliseconds 500

Write-Host ""
Write-Host "===== 测试结果 ====="
foreach ($instance in $instances) {
    $joined = Select-String -Path $instance.Log -Pattern "玩家加入" -ErrorAction SilentlyContinue
    $connected = Select-String -Path $instance.Log -Pattern "已连接到" -ErrorAction SilentlyContinue
    $errors = Select-String -Path $instance.Log -Pattern "ERROR|Exception" -ErrorAction SilentlyContinue

    Write-Host ("[{0}] 连接事件 {1} 次，加入事件 {2} 次，错误 {3} 条" -f $instance.Name, $connected.Count, $joined.Count, $errors.Count)

    if ($errors.Count -gt 0) {
        $errors | Select-Object -First 3 | ForEach-Object { Write-Host ("  " + $_.Line) }
    }
}

Write-Host "日志: $logDir"
