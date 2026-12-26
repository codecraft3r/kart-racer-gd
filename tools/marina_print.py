"""Turn RadioProbe.PrintScore output into a stereo listening copy and timed MIDI."""
from pathlib import Path
import csv
import subprocess
import mido
import numpy as np

base = Path("artifacts/radio")
raw = base / "marina.raw"
pcm = np.fromfile(raw, '<f4').reshape(-1, 2)
assert np.isfinite(pcm).all() and np.max(np.abs(pcm)) < .9 and len(pcm) == 160*32000
print("peak dBFS", 20*np.log10(abs(pcm).max()), "min bar RMS dB", 10*np.log10(np.mean(pcm.reshape(64,-1)**2,axis=1).min()))
midi = mido.MidiFile(type=1, ticks_per_beat=1000)
tempo = midi.add_track(name="Marina")
tempo.append(mido.MetaMessage("set_tempo",tempo=625000))
notes = {0:[],1:[],2:[],3:[],9:[]}
with (base / "marina-notes.csv").open() as f:
    for row in csv.reader(f):
        t, ch, pitch, velocity, length = map(int,row)
        # 32 kHz at 96 BPM and 1000 PPQ gives 20 samples per tick.
        notes[ch].extend([(round(t/20),velocity,pitch),(min(256000,round((t+length)/20)),0,pitch)])
for channel, name, program in [(0,'Finger bass',33),(1,'Nylon guitar',24),(2,'Upright',0),(3,'Tenor sax',66),(9,'Hand percussion',0)]:
    track = midi.add_track(name=name)
    if channel != 9:
        track.append(mido.Message('program_change',channel=channel,program=program))
    last = 0
    for tick, vel, pitch in sorted(notes[channel]):
        track.append(mido.Message('note_on' if vel else 'note_off', time=tick-last, channel=channel,note=pitch,velocity=vel))
        last=tick
    track.append(mido.MetaMessage('end_of_track',time=256000-last))
    print(name, len(notes[channel])//2)
midi.save(base/'Marina.mid')
assert mido.MidiFile(base/'Marina.mid').length == 160 or abs(midi.length-160)<1e-5
subprocess.run(['ffmpeg','-v','error','-y','-f','f32le','-ar','32000','-ac','2','-i',str(raw),'-af','afade=out:st=157:d=3','-ar','48000','-b:a','256k','-metadata','title=Marina • Live at 108.0','-metadata','artist=PAIN TAXI',str(base/'Marina.mp3')],check=True)
