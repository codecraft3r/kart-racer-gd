"""Build a local, offline review of the recorded Harbour drive and its gameplay trace."""
import csv
import json
from pathlib import Path

root = Path("artifacts/radio")
with (root / "Harbour.csv").open() as stream:
    rows = list(csv.DictReader(stream))
fields = "low mid high attack roll speed drift duck eq aboard cash".split()
trace = [[round(float(row[k]), 4) for k in fields] + [row["song"]] for row in rows]
assert all(int(row["frame"]) == i + 1 for i, row in enumerate(rows))
html = """<!doctype html>
<html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Harbour Centre • PAIN TAXI</title>
<style>
*{box-sizing:border-box}body{margin:0 auto;padding:3% 4%;max-width:1520px;color:#f6f5ee;background:#0d1018;font:16px/1.5 system-ui,sans-serif}
header,footer,.line{display:flex;justify-content:space-between;align-items:baseline;gap:12px;flex-wrap:wrap}
small,.tag,output,.line,b{font:600 13px/1.6 ui-monospace,Consolas,monospace;letter-spacing:.04em}
small,a,.tag{color:#6ee7dd}a{text-underline-offset:4px}h1{font-size:clamp(2rem,5vw,4rem);line-height:1;margin:.3em 0 .55em;letter-spacing:-.05em}
main{display:grid;grid-template-columns:minmax(0,2.5fr) minmax(280px,1fr);gap:28px}
video{width:100%;aspect-ratio:16/9;display:block;background:#060810}section,aside{min-width:0}
.line,footer{padding:14px 0;border-top:1px solid #384052}#song,output,button[aria-current=true] b{color:#ffd268}
canvas{width:100%;height:111px;background:#151b28;display:block}button{display:block;width:100%;color:#e7edf4;border:none;background:transparent;text-align:left;padding:14px 12px;border-top:1px solid #384052;font:inherit;cursor:pointer}
button:hover,button[aria-current=true]{background:#1a2233}button[aria-current=true]{box-shadow:inset 3px 0 #ffd268}
button b{display:inline-block;width:54px;color:#81d8cf}button span{display:block;font-size:14px;color:#b1bdcb;margin:.35em 0 0}
p{color:#b1bdcb;font-size:14px;max-width:85ch}footer{margin-top:18px}footer a{margin-right:14px}
@media(max-width:900px){main{grid-template-columns:1fr}body{padding:5%}.line{gap:6px}}
</style>
<header><div><small>PAIN TAXI　 /　 108.0 FM　 /　 VANCOUVER</small><h1>Harbour Centre</h1></div>
<div class="tag">ONE FARE　 /　 30 FPS　 /　 FULL MIX</div></header>
<main><section>
<video controls playsinline muted preload="metadata" src="Harbour.mp4" aria-label="Burrard to Harbour Centre gameplay"></video>
<div class="line"><output id="song"></output><output id="fare"></output><output id="drive"></output></div>
<canvas width="1400" height="186" aria-label="Recorded bass, midrange, treble and percussion lighting envelopes"></canvas>
<div class="line"><span><i style="color:#66e2ce">●</i> LOW　<i style="color:#ffbe5e">●</i> MID　<i style="color:#f887bf">●</i> HIGH　<i style="color:#cbc3ff">●</i> ACCENT</span><span id="gain"></span></div>
<p>Starts muted. Use the player volume control to listen. The curves show the values sent to the city shaders, scaled together for visibility. The vertical line follows the movie. Select a chapter to inspect the driving and music at that point.</p>
<p>Godot 4.6.3 recorded the picture and game mix together. This is an automated solo drive with steering, throttle, braking and handbrake input. The night setting and Vivaldi passage are preselected. Boarding, navigation, payout and momentum come from the game.</p>
</section><aside id="chapters"></aside></main>
<footer><span>MARINA　 /　 96 BPM　 /　 160 SECONDS</span><div><a href="Marina.mp3">Band performance</a><a href="Marina.mid">MIDI</a><a href="Harbour.csv">Frame data</a></div></footer>
<script>
const data=TRACE, v=document.querySelector('video'), el=id=>document.getElementById(id);
const chapters=[
[0,"Two bars at the curb","The guitar and bass leave space for the street. Warm windows break up the cool towers, though the nearly empty street still feels quiet."],
[10.8,"Boarding on Burrard","Listen for the meter ticks, then the door. The seat fills at 12.50 s and the orchestra enters at 12.60 s. The voice stays clear over the strings."],
[16.9,"The coffee turn","The drift and rising momentum come from steering. Watch the inside of the turn. A tree briefly crosses the cab and steals focus."],
[22.8,"Storefronts at speed","Window frames and shelf silhouettes hold the street together. The wet road carries more of the color than the sky, which is mostly hidden by towers."],
[41.6,"Payment at the curb","The fare pays $260 at 43.57 s. The bright meter chime makes a clean boundary, then the bass returns before the guitar."],
[46.2,"After the fare","The city keeps its momentum while the band settles back in. This run peaks at 37%, so it shows the low and middle response. A longer streak would test the brightest setting."]];
const buttons=chapters.map(([t,title,copy])=>{
 const b=document.createElement('button'); b.innerHTML='<b>'+t.toFixed(1)+'s</b>'+title+'<span>'+copy+'</span>';
 b.onclick=()=>{v.currentTime=t};el('chapters').append(b);return b});
const canvas=document.querySelector('canvas'),ctx=canvas.getContext('2d'),base=document.createElement('canvas');
base.width=canvas.width;base.height=canvas.height;const g=base.getContext('2d');
['#66e2ce','#ffbe5e','#f887bf','#cbc3ff'].forEach((color,k)=>{
 g.strokeStyle=color;g.lineWidth=2;g.beginPath();data.forEach((r,i)=>g.lineTo(i*base.width/data.length,44+k*46-r[k]*100));g.stroke()});
let last=-1;
function update(){
 let i=Math.min(data.length-1,Math.floor(v.currentTime*30));if(i===last)return;last=i;
 const r=data[i],active=chapters.reduce((a,c,j)=>v.currentTime>=c[0]?j:a,0);
 buttons.forEach((b,j)=>b.setAttribute('aria-current',j===active?'true':'false'));
 el('song').textContent=v.currentTime.toFixed(2)+'s　'+(r[11]==='winter'?'WINTER I':'MARINA');
 el('fare').textContent=(r[9]?'ON FARE':'VACANT')+'　$'+r[10];
 el('drive').textContent=Math.round(r[5]*3.6)+' KM/H　'+Math.round(r[4]*100)+'% ROLL';
 el('gain').textContent='MUSIC '+r[7].toFixed(1)+' dB　3.2 kHz −'+r[8].toFixed(1)+' dB';
 ctx.clearRect(0,0,canvas.width,canvas.height);ctx.drawImage(base,0,0);ctx.fillStyle='#fff';ctx.fillRect(i*canvas.width/data.length,0,2,canvas.height)
}
function loop(){update();if(!v.paused)requestAnimationFrame(loop)}
v.onplay=loop;v.onseeked=update;v.ontimeupdate=update;update();
</script></html>"""
(root / "Harbour-Review.html").write_text(html.replace("TRACE", json.dumps(trace, separators=(',', ':'))), encoding="utf8")
