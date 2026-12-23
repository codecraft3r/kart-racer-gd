param(
    [string]$Godot = "godot",
    [int]$NetworkPort = 17160,
    [int]$TimeoutSeconds = 90
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$logRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("pain-taxi-network-combat-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $logRoot | Out-Null
$hostOut = Join-Path $logRoot "host.out.log"
$clientOut = Join-Path $logRoot "client.out.log"

function Start-CombatPeer([string]$Role) {
    $log = if ($Role -eq "host") { $hostOut } else { $clientOut }
    $info = [System.Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Godot
    $info.WorkingDirectory = $root
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.Arguments = @("--headless", "--path", $root, "--log-file", $log, "--script", "res://tests/network_combat_smoke_test.gd", "--network-combat-role=$Role", "--network-combat-port=$NetworkPort") -join " "
    $proc = [System.Diagnostics.Process]::new()
    $proc.StartInfo = $info
    [void]$proc.Start()
    return $proc
}

function Wait-CombatPeer([System.Diagnostics.Process]$Process, [string]$Role) {
    if (-not $Process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $Process.Id -Force
        throw "combat $Role exceeded $TimeoutSeconds seconds"
    }
    $Process.Refresh()
    if ($Process.ExitCode -ne 0) { throw "combat $Role exited with $($Process.ExitCode) (logs: $logRoot)" }
}

try {
    $hostProc = Start-CombatPeer "host"
    Start-Sleep -Seconds 4
    $clientProc = Start-CombatPeer "client"
    Wait-CombatPeer $clientProc "client"
    Wait-CombatPeer $hostProc "host"
    $hostLog = Get-Content -Raw -LiteralPath $hostOut
    $clientLog = Get-Content -Raw -LiteralPath $clientOut
    foreach ($marker in @("NETWORK_COMBAT_HOST_PASS", "NETWORK_COMBAT_INSTANCE_PASS")) {
        if ($hostLog -notmatch [regex]::Escape($marker)) { throw "host log missing $marker (logs: $logRoot)" }
    }
    foreach ($marker in @("NETWORK_COMBAT_CLIENT_PASS", "NETWORK_COMBAT_INSTANCE_PASS")) {
        if ($clientLog -notmatch [regex]::Escape($marker)) { throw "client log missing $marker (logs: $logRoot)" }
    }
    $allLog = ($hostLog + "`n" + $clientLog) -replace '(?m)^.*(resources still in use at exit|ObjectDB instances leaked).*$', ''
    if ($allLog -match "NETWORK_COMBAT_FAIL|SCRIPT ERROR|ERROR:") {
        throw "combat smoke logs contain a failure (logs: $logRoot)"
    }
    $hostPass = ($hostLog -split "`n" | Where-Object { $_ -match "NETWORK_COMBAT_HOST_PASS" } | Select-Object -First 1).Trim()
    $clientPass = ($clientLog -split "`n" | Where-Object { $_ -match "NETWORK_COMBAT_CLIENT_PASS" } | Select-Object -First 1).Trim()
    Write-Host "$hostPass"
    Write-Host "$clientPass"
    Write-Host "Network combat two-instance smoke test passed. Logs: $logRoot"
} catch {
    Write-Error $_.Exception.Message
    Write-Host "Logs retained at: $logRoot"
    exit 1
}
