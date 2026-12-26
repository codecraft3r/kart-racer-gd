param([ValidateSet("marina","fare","opera","traffic")][string]$Take)
$extra = switch($Take) {"marina" {"--highway"} "opera" {"--second"} "traffic" {"--full-mix"} default {"--city"}}
Godot_v4.6.3-stable_mono_win64_console.exe --path . --resolution 1280x720 --position=-32000,-32000 --audio-driver Dummy --fixed-fps 30 --write-movie "artifacts/radio/$Take.avi" --script res://tools/crescendo_capture.gd -- $extra *> "artifacts/radio/$Take.log"
Get-Content "artifacts/radio/$Take.log" -Tail 10
