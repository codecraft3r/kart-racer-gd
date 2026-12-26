"""Assemble the actual Godot MovieWriter stereo mix with per-frame shader telemetry."""
import csv
from pathlib import Path
import subprocess as sp
from functools import lru_cache
import cv2
import numpy as np
from PIL import Image, ImageFont, ImageDraw

base = Path("artifacts/radio")
out = base / "Crescendo-FM.mp4"
fps = 30
titles = {"marina": "MARINA   /   LIVE BOSSA", "winter": "WINTER I   /   VIVALDI", "carmen": "CARMEN   /   BIZET"}
colors = ['#46efd4','#ffca56','#ff71ac','#92baff']
light = "#edf4ff"
muted = "#a3b1cf"
yellow = "#ffcf42"


@lru_cache(None)
def font(size, headline):
    path = "assets/fonts/barlowcondensed/BarlowCondensed-ExtraBoldItalic.ttf" if headline else "C:/Windows/Fonts/consolab.ttf"
    return ImageFont.truetype(path, size)


def strip(row, take, progress):
    im = Image.new('RGB',(1280,112),'#0b1020')
    d = ImageDraw.Draw(im)

    def label(x, y, text, size=16, c=light, big=False):
        d.text((x,y),text,fill=c,font=font(size,big),anchor='lt')

    song = row["song"]
    empty = song == 'marina'
    accent = colors[0] if empty else yellow
    d.rectangle((0,0,1280,2),fill='#263047')
    d.rectangle((0,0,round(1280*progress),2),fill=accent)
    for x in (252,670,1069):
        d.line((x,21,x,93),fill='#344059',width=2)
    label(24,23, '108.0  /  CRESCENDO', 18, yellow)
    label(23,49,'PAIN TAXI',43,light,True)
    label(280,23, ('EXPRESSWAY' if take=='marina' else 'DOWNTOWN') + ('  /  NO FARE' if empty else '  /  FARE ACTIVE'),18,accent)
    label(279,51,titles[song],35,light,True)
    label(697,22, 'MIDI  /  CITY LIGHTS',16,muted)
    for i, key in enumerate(['low','mid','high','attack']):
        x = 697 + i*91
        strength = np.sqrt(np.clip(float(row[key]),0,1))
        d.rectangle((x,49,x+74,64),fill='#253049')
        if strength > 0:
            d.rectangle((x,49,x+round(74*strength),64),fill=colors[i])
        for k in range(1,10):
            x1 = x + round(k*7.5)
            d.line((x1,49,x1,64),fill='#0b1020',width=1)
        label(x,77,['LOW','MID','HIGH','HIT'][i],15,colors[i])
    roll = float(row['roll'])
    label(1095,22,'MOMENTUM',16,muted)
    label(1095,47,f'{roll:.0%}',35,yellow if roll > 0 else light,True)
    d.rectangle((1095,86,1249,91),fill='#28334d')
    if roll > 0:
        d.rectangle((1095,86,1095+round(154*roll),91),fill=yellow)
    return cv2.cvtColor(np.array(im),cv2.COLOR_RGB2BGR)


def read(take, first, stop):
    with open(base / (take+'.csv')) as f:
        rows = list(csv.DictReader(f))[first:stop]
    start = int(rows[0]['frame'])
    assert len(rows)==stop-first and all(int(row['frame'])==start+i for i,row in enumerate(rows))
    assert all(int(row['skips'])==0 for row in rows)
    # Both tracks in MovieWriter share the same 30 fps clock. Trim sample-exactly.
    pcm = sp.check_output(['ffmpeg','-v','error','-i',str(base/(take+'.avi')),'-vn','-ac','2','-ar','48000','-f','f32le','-'])
    pcm = np.frombuffer(pcm, '<f4').reshape(-1,2)[1600*start:1600*(start+len(rows))].copy()
    assert len(pcm)==1600*len(rows)
    fade = np.linspace(0,1,9600)[:,None]
    pcm[:9600] *= fade
    pcm[-9600:] *= fade[::-1]
    print(take, len(rows), "frames, peak",round(20*np.log10(np.max(abs(pcm))),2),"dBFS")
    return take,rows,pcm


if __name__ == '__main__':
    scenes = [read('fare',0,417),read('marina',0,523),read('opera',0,414)]
    mix = np.concatenate([t[2] for t in scenes])
    gain = min(.83/abs(mix).max(), 10**(5/20))
    (mix*gain).astype('<f4').tofile(base/'mix.f32')
    encoder=sp.Popen(['ffmpeg','-y','-v','error','-f','rawvideo','-pix_fmt','bgr24','-s','1280x832','-r','30','-i','-',
        '-f','f32le','-ar','48000','-ac','2','-i',str(base/'mix.f32'),'-c:v','libx264','-preset','veryfast','-crf','17',
        '-pix_fmt','yuv420p','-c:a','aac','-b:a','256k','-movflags','+faststart','-metadata','title=PAIN TAXI | 108.0 Crescendo FM',str(out)],stdin=sp.PIPE)
    frame = 0
    for take,rows,pcm in scenes:
        cam=cv2.VideoCapture(str(base/(take+'.avi')))
        for _ in range(int(rows[0]['frame'])):
            assert cam.grab()
        for row in rows:
            ok,picture = cam.read()
            assert ok
            frame+=1
            encoder.stdin.write(picture.tobytes())
            encoder.stdin.write(strip(row,take,frame*1600/len(mix)).tobytes())
        cam.release()
    encoder.stdin.close()
    assert encoder.wait()==0
    print(out, frame/fps)
