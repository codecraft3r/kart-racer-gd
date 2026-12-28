param(
    [string]$Godot = $(if ($env:GODOT) { $env:GODOT } else { "godot" }),
    [ValidateRange(1024,65535)][int]$NetworkPort = 17001,
    [int]$TimeoutSeconds = 115
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$run = Join-Path $root ("artifacts/harness/raid-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $run | Out-Null
Write-Host "Raid smoke logs and isolated profiles at $run"

function Start-RaidPeer([string]$Role) {
    $info = [System.Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $Godot
    $info.WorkingDirectory = $root
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    foreach ($arg in @("--headless", "--path", $root, "--log-file", (Join-Path $run "$Role.log"),
        "--script", "res://tests/raid_two_instance.gd", "--", $Role, $run, "$NetworkPort")) {
        $info.ArgumentList.Add($arg)
    }
    return [System.Diagnostics.Process]::Start($info)
}

$peers = @{}
try {
    $deadline = [datetime]::UtcNow.AddSeconds($TimeoutSeconds)
    $peers.host = Start-RaidPeer host
    while (-not (Test-Path -LiteralPath (Join-Path $run "listening"))) {
        if ($peers.host.HasExited -or [datetime]::UtcNow -gt $deadline) { throw "Host failed to enter the raid lobby" }
        Start-Sleep -Milliseconds 100
    }
    $peers.client = Start-RaidPeer client
    do {
        $running = $false
        foreach ($role in $peers.Keys) {
            if (-not $peers[$role].HasExited) { $running = $true }
            elseif ($peers[$role].ExitCode -ne 0) { throw "$role failed. See $run/$role.log" }
        }
        if ([datetime]::UtcNow -gt $deadline) { throw "Raid smoke exceeded $TimeoutSeconds seconds" }
        Start-Sleep -Milliseconds 100
    } while ($running)
    foreach ($role in $peers.Keys) {
        $log = Get-Content -LiteralPath (Join-Path $run "$role.log") -Raw
        foreach ($marker in @("RAID_PIT 1", "RAID_PIT 2", "RAID_PASS $role", "HarnessProfile: isolated user data")) {
            if (-not $log.Contains($marker)) { throw "$role missing $marker" }
        }
        $record = Get-Content -LiteralPath (Join-Path $run "$role/pain_taxi_records.json") -Raw | ConvertFrom-Json
        $drops = @($record.UnlockedCosmetics | Where-Object { $_ -in 'raid_crimson_chrome','boss_aura','syndicate_siren' })
        if ($record.CoopRaidsCleared -ne 1 -or $record.ContrabandTech -ne 150 -or $record.DispatchXp -lt 500 -or
            $record.UnlockedCosmetics -notcontains 'badge_syndicate_slayer' -or $drops.Count -ne 1) {
            throw "$role did not persist the expected raid reward"
        }
        if ($log -match "RAID_FAIL|ERROR:|ObjectDB instances leaked") { throw "$role logged diagnostics" }
    }
    Write-Host "Two-player raid passed all three waves."
}
finally {
    foreach ($peer in $peers.Values) {
        if (-not $peer.HasExited) { $peer.Kill($true); $peer.WaitForExit() }
        $peer.Dispose()
    }
}
