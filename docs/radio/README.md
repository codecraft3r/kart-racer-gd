# PAIN TAXI • Vancouver FM

Use **[** and **]** or D-pad left and right while driving. The radio remembers the station. The five hosted stations keep time when you tune away. [108.0 Crescendo](Cruise.md) is the default for new profiles. It plays live bossa between fares and holds the orchestra until a passenger boards. Pause freezes the clocks. Settings includes keyboard rebinding, Original Score, Radio Off, separate car and DJ levels, Music Only and three city response levels. Reduced Motion disables the musical lighting.

| Dial | Sound | Host | Music batches | Speech |
| --- | --- | --- | --- | --- |
| 88.3 Loose Change | Hip-hop | DJ Shortfall | 01–04 | 21 |
| 92.7 Tow Away | Garage rock and punk | Val Sparks | 05–08 | 22 |
| 96.5 Strata FM | House | Connie Towers | 09–12 | 23 |
| 101.3 Velvet | R&B and funk | Auntie June | 13–16 | 24 |
| 107.7 Last Ferry | Drum & bass | Skip Transit | 17–20 | 25 |

Each music batch targets four separately usable songs. Each host has 32 short lines. Batches 26 and 27 contain 12 sponsor reads apiece. Batch 28 targets 12 jingles. A station plays a sponsor break every third song, with a jingle every ninth when available. Passenger dialogue and warnings interrupt the announcer. Reactive callouts have a 75-second cooldown.

The game starts with the existing soundtrack and captioned host and sponsor scripts. When the first approved song arrives on a station, its imported songs take over that station's rotation. Recorded speech takes over from text by clip type. No account, network connection or generation service is used during play.

## Review the takes

Open `audio_masters/radio/Vancouver FM.html` in a browser. Filter by station or search the lyrics, artist, title or sponsor. Open A and B on Suno and use **Export review notes** to keep your selections. This local workbook contains links and timing metadata only. The suggested times indicate the first matched words. Check intros, endings, missing lines, bleed and transitions by ear. In batch 27 use the separate pickup for **11, Chef B Seven**.

[The source pack](prompts.json) contains all 28 directions and scripts. Rebuild the workbook with `python -B tools/radio_workbook.py`. Without the private `audio_masters/radio/takes.json` the workbook still supplies the prompts. Keep that folder private. The current Suno takes were generated on Free and are for private noncommercial review. See [Suno's guidance](https://help.suno.com/en/articles/9601601).

## Import an authorized local file

Run from the project root with Python 3.10+, NumPy, SciPy, FFmpeg and ffprobe on PATH. These tools perform no downloads. For example, if you have the full original from batch 09, take A, use its ID and the actual source path.

```powershell
$take = "68afe20b-dbb1-4706-a981-7cd28c20f8a5"
$file = "audio_masters/radio/09A.wav"
$sheet = "audio_masters/radio/09A.csv"
python -B tools/radio.py propose 9 $file $sheet --song-id $take
```

1. Review the proposed CSV. Adjust start and end in seconds to preserve intros and tails. Keep each row's ID. Mark only usable rows with `yes` under `approved`. Optional `root_hz` (25–75) and `bpm` (50–220) override the motor's automatic estimates.
2. Run the following command for this take. Use the matching batch, ID, creation time and plan for any other source. The proposal step accepts a known take ID for alignment or no ID for silence detection alone. The pickup has its own ID and produces just row 27-11.
3. Restart the game in the editor to hear private previews. Use `godot --path . -- --radio-stock` to bypass private previews. Existing IDs are protected unless you pass `--replace`.

```powershell
python -B tools/radio.py ingest 9 $file $sheet --song-id $take --created 2026-12-26T03:58:45Z --plan Free
```

The importer keeps the source, hashes, edit decisions and 48 kHz WAV masters under the ignored archive. It trims, applies edge fades, targets −16 LUFS and −1.5 dBTP, encodes Vorbis and analyzes that encode. Local previews go to `audio_masters/radio/preview`. A separate release import requires verified commercial rights, the actual eligible plan at generation, and `--release --acquired YYYY-MM-DD`. This writes into `assets/audio/radio` and updates the asset manifest. Keep proof of rights separately. Run Godot's editor import before exporting newly added assets.

## Lighting and checks

The playback clock samples six analysis channels at 25 Hz plus beat and section markers. Bass, midrange attacks, treble and slower energy envelopes drive different parts of the city. One set of shader parameters feeds the sky, signs, windows, lamps, roads, water and highway rails. Clean fares, golden fares, drift and boost build downtown momentum. Crashes reduce it. On the highway the multiplier controls strength. Radio Off, zero car volume and Reduced Motion return the city to its normal appearance.

```powershell
python -B tools/radio.py stock       # rebuild after changing the original soundtrack
python -B tools/radio.py captions    # rebuild after editing the speech scripts
python -B tests/radio_import_test.py
dotnet build --no-restore
godot --headless --path . --script tests/radio_smoke_test.gd -- --radio-stock
godot --path . --audio-driver Dummy --script tests/radio_smoke_test.gd -- --radio-stock --radio-capture
```

Rendered HUD and atmosphere checks land in `artifacts/radio`. Import tests use existing local game audio in a temporary folder.
