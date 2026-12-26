# Run from the project root after the C# build and asset import.
param([switch]$EncodeOnly)
$ErrorActionPreference = "Stop"
$folder = "artifacts/radio"
New-Item -ItemType Directory -Force -Path $folder | Out-Null
$base = "$folder/Harbour"
if (!$EncodeOnly) {
    Godot_v4.6.3-stable_mono_win64_console.exe --path . --resolution 1280x720 --position=-32000,-32000 --audio-driver Dummy --fixed-fps 30 --write-movie "$base.avi" --script res://tools/crescendo_delivery.gd *> "$base.log"
    if ($LASTEXITCODE -ne 0) { throw "MovieWriter failed" }
}
if (!(Select-String -Quiet -Path "$base.log" -SimpleMatch "Drive delivery test passed.") -or
    (Select-String -Quiet -Path "$base.log" -Pattern 'ERROR:|FAIL:')) {
    Get-Content "$base.log" -Tail 25
    throw "Capture failed. See $base.log"
}
$rows = Import-Csv "$base.csv"
$end = [double]$rows[-1].frame / 30.0
$seconds = $end.ToString("F4", [cultureinfo]::InvariantCulture)
$fade = ($end - .4).ToString("F4", [cultureinfo]::InvariantCulture)
ffmpeg -v error -y -i "$base.avi" -t $seconds -af "afade=out:st=${fade}:d=0.4" -c:v libx264 -crf 18 -preset veryfast -pix_fmt yuv420p -c:a aac -b:a 256k -movflags +faststart "$base.mp4"
if ($LASTEXITCODE -ne 0) { throw "Encoding failed" }
Get-Item "$base.mp4", "$base.csv"
