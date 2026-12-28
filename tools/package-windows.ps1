[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Godot,
    [string]$Output = (Join-Path $PSScriptRoot "../artifacts/harness/windows-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))")
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$Godot = (Get-Item -LiteralPath $Godot).FullName
$Output = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $Output) { throw "Use a new output directory to avoid stale files" }
$stage = Join-Path $Output "source"
$package = Join-Path $Output "PainTaxi"
New-Item -Type Directory $stage,$package | Out-Null
function Invoke-ReleaseStep([string]$Name, [string[]]$Arguments) {
    $log = Join-Path $Output "$Name.log"
    & $Godot --headless --path $stage @Arguments *> $log
    if ($LASTEXITCODE -or (Select-String -Path $log -Pattern '^(SCRIPT )?ERROR:')) {
        throw "$Name failed. See $log"
    }
}
function Test-PackagedVoice([string]$Directory) {
    foreach ($path in 'FareVoice.exe','coreclr.dll','model/MODEL_CARD','model/tokens.txt','model/en_GB-vctk-medium.onnx') {
        if ((Get-Item -LiteralPath (Join-Path $Directory $path)).Length -eq 0) { throw "Empty voice file: $path" }
    }
    # Headless Godot skips voices. Exercise the same pipe protocol as the game without playback.
    $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $Directory 'FareVoice.exe'))
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $voice = [Diagnostics.Process]::Start($start)
    $buffer = [IO.MemoryStream]::new()
    try {
        $read = $voice.StandardOutput.BaseStream.CopyToAsync($buffer)
        $voice.StandardInput.WriteLine('0|1.0|Welcome to Vancouver.')
        $voice.StandardInput.Close()
        if (!$voice.WaitForExit(30000)) { throw 'FareVoice synthesis timed out' }
        if (!$read.Wait(5000) -or $voice.ExitCode -or $buffer.Length -lt 6) { throw 'FareVoice synthesis failed' }
        $bytes = $buffer.ToArray()
        $size = [BitConverter]::ToInt32($bytes, 0)
        $first = 4
        while ($first -lt $bytes.Length -and $bytes[$first] -eq 0) { $first++ }
        if ($size -ne ($bytes.Length - 4) -or $size % 2 -or $first -eq $bytes.Length) {
            throw 'Invalid or silent FareVoice PCM response'
        }
    } finally {
        if (!$voice.HasExited) { $voice.Kill() }
        $voice.Dispose()
        $buffer.Dispose()
    }
}
Push-Location $root
try {
    # Keep local captures, authoring projects and untracked files out of the pack.
    $files = @(git -c core.quotepath=false ls-files)
    if ($LASTEXITCODE) { throw "Unable to inventory Git files" }
    # Allow these release inputs in a working tree before the first commit.
    $files += @('export_presets.cfg','Kart.Presentation.cs','TrackBuilder.Vancouver.cs',
        'modes/TaxiMode.Progression.cs','ui/RetroNeonCabShell.GameplayHud.cs',
        'GameManager.Raid.cs','modes/TaxiMode.Raid.cs','modes/TaxiMode.PickupSync.cs',
        'modes/DailyCityRules.cs','modes/TaxiMode.Boss.cs','CabDoorHinges.cs',
        'world/HighwayEdges.cs','world/SurfaceDetail.cs','world/WaterReflection.cs',
        'assets/shader/coast.gdshaderinc','assets/shader/daylight.gdshaderinc',
        'assets/shader/palm_bark.gdshader','assets/shader/paving.gdshader',
        'assets/shader/surface_detail.gdshaderinc','assets/shader/watch_station.gdshader',
        'ui/RetroNeonCabShell.Shop.cs','assets/maps/opencities_vancouver/cab_walls.bin')
    foreach ($file in ($files | Sort-Object -Unique)) {
        if ($file -match '^tools/' -and $file -notmatch '^tools/FareVoice/(\.gdignore|FareVoice\.csproj|Program\.cs|vctk\.zip)$') { continue }
        if ($file -match '^(\.agents|\.github|artifacts|timelapse|audio_masters|experimental|deliverables|assets/3dassets-catalog|assets/kenney_starter-kit-racing/Library)/') { continue }
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { continue }
        $dest = Join-Path $stage $file
        [IO.Directory]::CreateDirectory((Split-Path $dest)) | Out-Null
        [IO.File]::Copy((Resolve-Path -LiteralPath $file).Path,$dest)
    }
    Push-Location $stage
    try {
        & dotnet build --warnaserror
        if ($LASTEXITCODE) { throw "Build failed" }
        Invoke-ReleaseStep "import" @("--import")
        if (!(Test-Path ".godot/imported/hover.ogg-*.oggvorbisstr")) { throw "Incomplete audio import" }
        Invoke-ReleaseStep "export" @("--export-release","Windows Desktop","$package/PainTaxi.exe")
        $voiceDir = Join-Path $package 'FareVoice'
        & dotnet publish tools/FareVoice/FareVoice.csproj -c Release -r win-x64 --self-contained true -p:DebugType=None -o $voiceDir
        if ($LASTEXITCODE) { throw 'FareVoice publish failed' }
        # The helper extracts its model after Build, outside the SDK publish manifest.
        Expand-Archive -LiteralPath tools/FareVoice/vctk.zip -DestinationPath "$voiceDir/model"
        Test-PackagedVoice $voiceDir
    } finally { Pop-Location }
    foreach ($path in "PainTaxi.exe","PainTaxi.pck","data_kart_racer_windows_x86_64/kart_racer.dll") {
        if (!(Test-Path -LiteralPath "$package/$path")) { throw "Missing $path" }
    }
    foreach ($file in Get-ChildItem assets/maps/opencities_vancouver/*.bin,assets/maps/opencities_vancouver/*.json,assets/maps/downtown_vancouver.json,assets/people/stories.bin) {
        if (!(Select-String -SimpleMatch -Path "$Output/export.log" -Pattern "Storing File: res://$([IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/'))")) {
            throw "Missing packaged game data $file"
        }
    }
    $notices = New-Item -Type Directory "$package/Notices"
    Copy-Item docs/notices/*.txt,assets/fonts/licenses/*.txt,assets/fonts/barlowcondensed/OFL.txt,assets/maps/opencities_vancouver/*.md,assets/maps/opencities_vancouver/*.txt,assets/maps/opencities_vancouver/ATTRIBUTION.json,assets/crown-victoria/SOURCE_LICENSE.html,assets/audio/licenses/*.txt,assets/audio/audio_asset_manifest.csv -Destination $notices
    $log = Join-Path $Output 'boot.log'
    $proc = Start-Process -FilePath "$package/PainTaxi.exe" -WorkingDirectory $package -ArgumentList "--headless --log-file `"$log`" --quit-after 240" -WindowStyle Hidden -PassThru
    if (!$proc.WaitForExit(60000)) { $proc.Kill(); throw "Packaged boot timed out" }
    if ($proc.ExitCode -or !(Select-String -SimpleMatch -Path $log -Pattern '727 gameplay roads, OpenCities visuals') -or (Select-String -Path $log -Pattern '^(SCRIPT )?ERROR:')) {
        throw "Packaged boot failed. See $log"
    }
    if ((Get-Item "$package/data_kart_racer_windows_x86_64/kart_racer.dll").Length -eq 0) { throw "Empty game assembly" }
    Compress-Archive -Path $package -DestinationPath "$Output/PainTaxi-Windows-x64.zip"
    Get-FileHash "$Output/PainTaxi-Windows-x64.zip"
} finally { Pop-Location }
