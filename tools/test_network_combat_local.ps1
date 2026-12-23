param(
    [string]$Godot = "godot",
    [int]$NetworkPort = 17160,
    [int]$TimeoutSeconds = 90,
    [string]$Scene = "",
    [switch]$CityOnly,
    [switch]$LateJoin,
    [switch]$ArmedVancouver,
    [switch]$StreetWalk,
    [switch]$StreetLateJoin
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ($StreetLateJoin) { $StreetWalk = $true; $LateJoin = $true }
$streetLateJoinMode = $StreetWalk -and $LateJoin
if ($ArmedVancouver -and $CityOnly) { throw "-ArmedVancouver and -CityOnly are different modes; pick one." }
if ($StreetWalk -and ($ArmedVancouver -or $CityOnly)) { throw "-StreetWalk runs the default legacy scene on its own; do not combine it with -ArmedVancouver or -CityOnly." }
if ($ArmedVancouver -and [string]::IsNullOrWhiteSpace($Scene)) { $Scene = "res://downtown_vancouver.tscn" }
if ($ArmedVancouver -and $TimeoutSeconds -lt 240) { $TimeoutSeconds = 240 }
if ($CityOnly -and [string]::IsNullOrWhiteSpace($Scene)) { $Scene = "res://downtown_vancouver.tscn" }
if ($CityOnly -and $TimeoutSeconds -lt 150) { $TimeoutSeconds = 150 }
if ($LateJoin -and $TimeoutSeconds -lt 200) { $TimeoutSeconds = 200 }
if ($StreetWalk -and $TimeoutSeconds -lt 150) { $TimeoutSeconds = 150 }
if ($streetLateJoinMode -and $TimeoutSeconds -lt 220) { $TimeoutSeconds = 220 }
$logRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("pain-taxi-network-combat-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $logRoot | Out-Null
$hostOut = Join-Path $logRoot "host.out.log"
$clientOut = Join-Path $logRoot "client.out.log"
$lateOut = Join-Path $logRoot "late.out.log"
$lateJoinMarker = (Join-Path $logRoot "late-join.ready") -replace '\\', '/'

function Start-CombatPeer([string]$Role) {
    $log = if ($Role -eq "host") { $hostOut } elseif ($Role -eq "late") { $lateOut } else { $clientOut }
    $command = Get-Command $Godot -ErrorAction SilentlyContinue
    $godotPath = if ($command) { $command.Source } else { $Godot }
    $info = [System.Diagnostics.ProcessStartInfo]::new()
    $info.WorkingDirectory = $root
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $scriptArgs = @("--headless", "--path", $root, "--log-file", $log, "--script", "res://tests/network_combat_smoke_test.gd", "--network-combat-role=$Role", "--network-combat-port=$NetworkPort")
    if (-not [string]::IsNullOrWhiteSpace($Scene)) { $scriptArgs += "--network-combat-scene=$Scene" }
    if ($CityOnly) { $scriptArgs += "--network-combat-city-only=yes" }
    if ($LateJoin) { $scriptArgs += "--network-combat-late-join=yes" }
    if ($StreetWalk) { $scriptArgs += "--network-combat-street-walk=yes" }
    if ($streetLateJoinMode) { $scriptArgs += "--network-combat-street-late-join=yes" }
    if ($LateJoin -and $Role -eq "client") { $scriptArgs += "--network-combat-late-join-marker=$lateJoinMarker" }
    if ($godotPath -match '\.(cmd|bat)$') {
        $info.FileName = "cmd.exe"
        $info.Arguments = "/c `"$godotPath`" $($scriptArgs -join ' ')"
    } else {
        $info.FileName = $godotPath
        $info.Arguments = $scriptArgs -join ' '
    }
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

function Wait-CombatMarkerFile([System.Diagnostics.Process]$Process, [string]$MarkerPath, [int]$TimeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ($Process.HasExited) {
            throw "combat peer exited ($($Process.ExitCode)) before writing $MarkerPath (logs: $logRoot)"
        }
        if (Test-Path -LiteralPath $MarkerPath) { return }
        Start-Sleep -Milliseconds 250
    }
    throw "timed out waiting for $MarkerPath (logs: $logRoot)"
}

try {
    $hostProc = Start-CombatPeer "host"
    Start-Sleep -Seconds 4
    $clientProc = Start-CombatPeer "client"
    $lateProc = $null
    if ($LateJoin) {
        Wait-CombatMarkerFile $clientProc $lateJoinMarker $TimeoutSeconds
        $lateProc = Start-CombatPeer "late"
        Wait-CombatPeer $lateProc "late"
    }
    Wait-CombatPeer $clientProc "client"
    Wait-CombatPeer $hostProc "host"

    $hostLog = Get-Content -Raw -LiteralPath $hostOut
    $clientLog = Get-Content -Raw -LiteralPath $clientOut
    $lateLog = if ($LateJoin) { Get-Content -Raw -LiteralPath $lateOut } else { "" }
    $hostMarker = if ($CityOnly) { "NETWORK_COMBAT_CITY_HOST_PASS" } elseif ($streetLateJoinMode) { "NETWORK_COMBAT_STREET_LATE_HOST_PASS" } elseif ($StreetWalk) { "NETWORK_COMBAT_STREET_HOST_PASS" } else { "NETWORK_COMBAT_HOST_PASS" }
    $clientMarker = if ($CityOnly) { "NETWORK_COMBAT_CITY_CLIENT_PASS" } elseif ($streetLateJoinMode) { "NETWORK_COMBAT_STREET_LATE_CLIENT_PASS" } elseif ($StreetWalk) { "NETWORK_COMBAT_STREET_CLIENT_PASS" } else { "NETWORK_COMBAT_CLIENT_PASS" }
    $hostMarkers = @($hostMarker, "NETWORK_COMBAT_INSTANCE_PASS")
    $clientMarkers = @($clientMarker, "NETWORK_COMBAT_INSTANCE_PASS")
    if ($LateJoin) {
        $hostMarkers += "NETWORK_COMBAT_LATE_JOIN_HOST_PASS"
        $clientMarkers += "NETWORK_COMBAT_LATE_JOIN_READY"
    }
    foreach ($marker in $hostMarkers) {
        if ($hostLog -notmatch [regex]::Escape($marker)) { throw "host log missing $marker (logs: $logRoot)" }
    }
    foreach ($marker in $clientMarkers) {
        if ($clientLog -notmatch [regex]::Escape($marker)) { throw "client log missing $marker (logs: $logRoot)" }
    }
    if ($LateJoin) {
        $lateMarker = if ($streetLateJoinMode) { "NETWORK_COMBAT_STREET_LATE_JOIN_LATE_PASS" } else { "NETWORK_COMBAT_LATE_CLIENT_PASS" }
        foreach ($marker in @($lateMarker, "NETWORK_COMBAT_INSTANCE_PASS")) {
            if ($lateLog -notmatch [regex]::Escape($marker)) { throw "late log missing $marker (logs: $logRoot)" }
        }
    }
    $allLog = ($hostLog + "`n" + $clientLog + "`n" + $lateLog) -replace '(?m)^.*(resources still in use at exit|ObjectDB instances leaked).*$', ''
    if ($allLog -match "NETWORK_COMBAT_FAIL|SCRIPT ERROR|ERROR:") {
        throw "combat smoke logs contain a failure (logs: $logRoot)"
    }
    $hostPass = ($hostLog -split "`n" | Where-Object { $_ -match $hostMarker } | Select-Object -First 1).Trim()
    $clientPass = ($clientLog -split "`n" | Where-Object { $_ -match $clientMarker } | Select-Object -First 1).Trim()
    Write-Host "$hostPass"
    Write-Host "$clientPass"
    if ($LateJoin) {
        $lateMarker = if ($streetLateJoinMode) { "NETWORK_COMBAT_STREET_LATE_JOIN_LATE_PASS" } else { "NETWORK_COMBAT_LATE_CLIENT_PASS" }
        $latePass = ($lateLog -split "`n" | Where-Object { $_ -match $lateMarker } | Select-Object -First 1).Trim()
        Write-Host "$latePass"
    }
    Write-Host "Network combat smoke test passed. Logs: $logRoot"
    if ($streetLateJoinMode) { Write-Host "NETWORK_COMBAT_STREET_LATE_JOIN_PASS" }
    elseif ($StreetWalk) { Write-Host "NETWORK_COMBAT_STREET_WALK_PASS" }
} catch {
    if ($streetLateJoinMode) { Write-Host "NETWORK_COMBAT_STREET_LATE_JOIN_FAIL: $($_.Exception.Message)" }
    elseif ($StreetWalk) { Write-Host "NETWORK_COMBAT_STREET_WALK_FAIL: $($_.Exception.Message)" }
    Write-Error $_.Exception.Message
    Write-Host "Logs retained at: $logRoot"
    exit 1
}
