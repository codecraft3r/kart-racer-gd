# 108.0 Crescendo FM

Tune one step past Radio Off. The station plays [Marina](Cruise.md) while cruising. During active fares it shuffles ten excerpts (14 min 23 s). [Play in order](Crescendo.m3u8).

The source links document public-domain recordings on Wikimedia Commons. The Rossini and Vivaldi performances are US federal recordings listed as public domain in the US. The Bizet and Mozart recordings are CC0. The edits trim, fade and normalize each performance. Source offsets are in seconds.

| Master | Music and performance | Cut | MIDI |
|---|---|---|---|
| [0.ogg](https://commons.wikimedia.org/wiki/File:Musopen_-_In_the_Hall_Of_The_Mountain_King.ogg) | Grieg, In the Hall of the Mountain King • Czech National Symphony Orchestra for Musopen • accelerating chase | 76–153 | [MIDI](midi/mountain.mid) |
| [1.ogg](https://commons.wikimedia.org/wiki/File:Antonin_Dvorak_-_symphony_no._9_in_e_minor_%27from_the_new_world%27%2C_op._95_-_iv._allegro_con_fuoco.ogg) | Dvořák, New World IV • Musopen • opening brass charge | 0–88 | [MIDI](midi/new_world.mid) |
| [2.ogg](https://commons.wikimedia.org/wiki/File:Pyotr_Ilyich_Tchaikovsky_-_1812_overture.ogg) | Tchaikovsky, 1812 Overture • Skidmore College Orchestra via Musopen • closing barrage | 920–999 | [MIDI](midi/overture.mid) |
| [3.ogg](https://commons.wikimedia.org/wiki/File:Gioachino_Rossini%2C_William_Tell_Overture_%28military_band_version%2C_2000%29.ogg) | Rossini, William Tell Overture • US Marine Band, Timothy Foley, arr. Wenzel Sedlak • final gallop | 580–659 | [MIDI](midi/tell.mid) |
| [4.ogg](https://commons.wikimedia.org/wiki/File:Antonin_Dvorak_-_symphony_no._9_in_e_minor_%27from_the_new_world%27%2C_op._95_-_iii._molto_vivace.ogg) | Dvořák, New World III • Musopen • scherzo coda | 434–505 | [MIDI](midi/scherzo.mid) |
| [5.ogg](https://commons.wikimedia.org/wiki/File:Vivaldi_Winter_mvt_1_Allegro_non_molto_-_The_USAF_Concert.ogg) | Vivaldi, Winter I • USAF Concert Band and Singing Sergeants • closing string runs | 107–196 | [MIDI](midi/winter.mid) |
| [6.ogg](https://commons.wikimedia.org/wiki/File:Carmen_-_Prelude_to_Act_1.ogg) | Bizet, Carmen • Musopen • Act I prelude | 0–125 | [MIDI](midi/carmen.mid) |
| [7.ogg](https://commons.wikimedia.org/wiki/File:Mozart%2C_The_Marriage_of_Figaro_%28overture%29.ogg) | Mozart, The Marriage of Figaro • Musopen • overture finale | 162–239.9 | [MIDI](midi/figaro.mid) |
| [8.flac](https://commons.wikimedia.org/wiki/File:Beethoven_-_Egmont_Overture%2C_Op._84_%28Musopen_Symphony%29.flac) | Beethoven, Egmont • Czech National Symphony Orchestra as Musopen Symphony • victory coda | 449–540.8 | [MIDI](midi/egmont.mid) |
| [9.flac](https://commons.wikimedia.org/wiki/File:Beethoven_-_Symphony_No._3_in_E_flat_major%2C_Op._55_%27Eroica%27_-_III._Scherzo._Allegro_vivace_%28Musopen_Symphony%29.flac) | Beethoven, Eroica III • Czech National Symphony Orchestra as Musopen Symphony • scherzo finish | 264–349.3 | [MIDI](midi/eroica.mid) |

The MIDI is an automatic performance sketch for lighting. Each register follows one dominant frequency, which can be a harmonic. Channel 10 marks attacks and swells. The game reads velocity envelopes and accents compiled from the MIDI at 25 Hz alongside audio-derived intensity and energy. Existing driving momentum, accessibility and pause controls apply.

To rebuild, place the original Ogg and FLAC files under artifacts/radio using the numbered names above. Install mido alongside the radio builder dependencies and run `python -B tools/crescendo.py` from the root. Append one or more track names (such as `winter carmen`) to rebuild just those clips with an existing catalogue. Rebuilding overwrites MIDI edits for the selected tracks.
