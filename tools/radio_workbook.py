"""Build an offline copy and review deck. Only the private local copy includes take links."""
from pathlib import Path
import json

root = Path(__file__).resolve().parents[1]
folder = root / "audio_masters/radio"
folder.mkdir(parents=True, exist_ok=True)
pack = json.loads((root / "docs/radio/prompts.json").read_text(encoding="utf8"))
takes = json.loads((folder / "takes.json").read_text(encoding="utf8")) if (folder / "takes.json").exists() else []
html = """<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>PAIN TAXI • Vancouver FM / Production book</title>
<style>
*{box-sizing:border-box}body{background:#10141e;color:#f7f4e9;margin:0;font:16px/1.5 system-ui,sans-serif}
header{background:#ffd041;color:#161826;padding:25px max(5%,calc((100vw - 1280px)/2)) 29px;position:relative}
header:after{content:"";position:absolute;bottom:0;left:0;right:0;height:14px;background:repeating-conic-gradient(#141924 0 25%,transparent 0 50%) 0/14px 14px}
b,small,button,select,.tag,a,input{font:700 14px/1.45 Consolas,monospace}header b{letter-spacing:2px}
h1,h2,h3,p{margin:0}h1{font:bold italic clamp(38px,6vw,72px)/1.08 Arial,sans-serif;letter-spacing:-.06em}
h2{font-size:clamp(25px,3.1vw,42px);line-height:1.15;letter-spacing:-.045em;margin:5px 0}
main{width:90%;max-width:1280px;margin:26px auto}section{display:grid;grid-template-columns:minmax(265px,30%) 1fr;gap:25px}
article,aside{min-width:0}article{background:#1b2130;border:1px solid #3d4555;border-top:4px solid var(--ink);padding:24px}
#list{overflow:auto;max-height:77vh}#list button{display:block;width:100%;text-align:left;padding:11px 14px;margin-bottom:5px}
#list button.active{border-color:var(--ink);background:#272f3f;color:var(--ink)}
#list small{display:block;color:#aeb8cf;font-weight:400;margin-left:2.2em}
button,input,select,a{color:#eee;background:#191f2b;border:1px solid #45516b;border-radius:5px;padding:9px 12px;cursor:pointer;text-decoration:none}
input{cursor:text;min-width:140px}button:hover,a:hover,select:hover{color:white;border-color:white}a,.tag{color:var(--ink)}
.row{display:flex;flex-wrap:wrap;align-items:center;gap:10px;margin-bottom:16px}.row>input{flex:1}
p,.muted{color:#b9c2d6;font-size:14px}header p{color:inherit;font-weight:600;margin-top:6px}
h3{font-size:19px;padding-top:8px}label{cursor:pointer}label input{min-width:auto;accent-color:#f9c842;width:18px;height:18px;vertical-align:middle}
table{width:100%;border-collapse:collapse;margin:12px 0 20px}td,th{border-bottom:1px solid #363f53;text-align:left;font-size:14px;padding:8px 6px}
td:first-child,th,td:nth-last-child(-n+2){font:13px Consolas,monospace;color:#aeb8cf}th{color:var(--ink)}td:first-child{white-space:nowrap}
pre{white-space:pre-wrap;overflow-wrap:anywhere;background:#101520;padding:16px;font:15px/1.55 Consolas,monospace;max-height:55vh;overflow:auto}
summary{padding:13px 0;cursor:pointer;color:var(--ink);font-weight:bold}details{border-top:1px solid #475164}
#meter{margin-left:auto}#note{width:100%;background:#131925;color:white;border:1px solid #45516b;padding:12px;font:15px system-ui}
@media(max-width:820px){section{grid-template-columns:1fr}#list{max-height:178px}article{padding:14px}td,th{padding:7px 3px;font-size:12px}main{width:94%}#meter{margin:0}}
</style>
<header><b>PAIN TAXI &nbsp; / &nbsp; RADIO DEPARTMENT</b><h1>Vancouver after dark</h1>
<p>5 stations &nbsp; • &nbsp; 80 songs &nbsp; • &nbsp; 160 host cuts &nbsp; • &nbsp; 24 spots &nbsp; • &nbsp; 12 jingles</p></header>
<main><div class="row"><select id="station" aria-label="Station"></select><input id="q" aria-label="Search" placeholder="Search titles, scripts, sponsors…">
<button id="export">Export review notes</button><b id="meter"></b></div>
<section><aside><div id="list"></div></aside><article id="card"></article></section></main>
<script>
const pack=PACK_DATA, takes=TAKE_DATA;
""" + r"""
const $=id=>document.getElementById(id), stations=['88.3 Loose Change','92.7 Tow Away','96.5 Strata FM','101.3 Velvet','107.7 Last Ferry','Sponsor pool'];
const colors=['#ffc64c','#ff83ab','#4deed3','#ffb697','#81c2ff','#dbacff'];
const fmt=v=>v==null?'—':Math.floor(v/60)+':'+String(Math.floor(v%60)).padStart(2,'0')+'.'+Math.floor(v*10)%10;
const esc=s=>String(s).replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;').replaceAll('"','&quot;');
const two=n=>String(n).padStart(2,'0'), channel=p=>p.station<0?5:p.station;
let current=1,state={};
try{state=JSON.parse(localStorage.getItem('ptx-review-v1')||'{}')}catch{}
function save(){try{localStorage.setItem('ptx-review-v1',JSON.stringify(state))}catch{} list()}
function list(){
 let i=Number($('station').value),q=$('q').value.toLowerCase();
 let matches=pack.filter(p=>(i<0||i==channel(p))&&JSON.stringify(p).toLowerCase().includes(q));
 $('meter').textContent=pack.filter(p=>state[p.n]?.reviewed).length+' / 28 reviewed';
 $('list').innerHTML=matches.map(p=>'<button data-id="'+p.n+'" class="'+(current==p.n?'active':'')+'">'+two(p.n)+' '+esc(p.title)+(state[p.n]?.reviewed?' ✓':'')+'<small>'+esc(p.artist)+'</small></button>').join('')||'No matching reels';
 for(let b of $('list').querySelectorAll('button'))b.onclick=()=>show(+b.dataset.id);
 return matches
}
function filter(){let found=list();if(found.length)show(found[0].n);else $('card').textContent='Try another search.'}
function show(n){
 current=n;list();const p=pack[n-1], t=takes.find(t=>t.batch==n&&!t.pickUp),fix=takes.find(t=>t.batch==n&&t.pickUp);
 const c=channel(p),notes=state[n]??={};let speech=n>=21&&n<=27;
 document.documentElement.style.setProperty('--ink',colors[c]);
 const links=t=>t.clips.map((x,j)=>'<a href="'+esc(x.song_url)+'" target="_blank" rel="noopener noreferrer">▶ '+(t.pickUp?'Pickup ':'Take ')+(j?'B':'A')+' · '+fmt(x.duration)+'</a>').join(' ');
 const words=p.items.map(x=>x.text).join('\n\n');
 $('card').innerHTML='<div class="tag">'+two(n)+' &nbsp; / &nbsp; '+stations[c].toUpperCase()+' &nbsp; / &nbsp; '+(speech?'SPEECH • NO BED':'CUSTOM • SUNO v6-mini')+'</div>'+
 '<h2>'+esc(p.title)+'</h2><div class="row">'+esc(p.artist)+'<span class="muted"> &nbsp; '+p.items.length+' planned cuts</span></div>'+
 (t?'<div class="row">'+links(t)+'</div><p>Private review • Generated '+t.created.slice(0,10)+' on Free. Opens Suno. No recordings embedded.</p>':'')+
 (fix?'<h3>Replacement for cut '+two(fix.pickUp)+'</h3><p>Chef B Seven was absent from both original alignments. Use a pickup below for this row.</p><div class="row">'+links(fix)+'</div>':'')+
 '<h3>Cut sheet</h3><p>Times mark the first matched words. Listen for intros, transitions and endings before cutting.</p>'+
 '<table><thead><tr><th>Cut</th><th>Title / opening line</th><th>A</th><th>B</th></tr></thead><tbody>'+
 p.items.map((x,j)=>{let extra=fix?.pickUp===j+1,a=extra?fix:t;return '<tr><td>'+two(n)+'-'+two(j+1)+'</td><td>'+esc(speech&&n<26?x.text:x.name)+(extra?' • pickup':'')+'</td>'+[0,1].map(k=>'<td>'+fmt(a?.clips[k]?.starts[extra?0:j])+'</td>').join('')+'</tr>'}).join('')+'</tbody></table>'+
 '<div class="row"><label><input id="review" type="checkbox"> Reviewed</label><select id="pick" aria-label="Preferred version"><option>Undecided</option><option>Take A</option><option>Take B</option><option>Mix cuts</option><option>Redo</option></select></div>'+
 '<textarea id="note" rows="2" aria-label="Notes" placeholder="Keeper cuts, timing changes, voice notes…"></textarea>'+
 '<div class="row" style="margin-top:15px"><button id="copy1">Copy '+(speech?'tone':'style')+'</button><button id="copy2">Copy '+(speech?'script':'lyrics')+'</button></div>'+
 '<details><summary>Recording direction and complete '+(speech?'script':'lyrics')+'</summary><pre id="style">'+esc(p.style)+'</pre><pre id="words">'+esc(words)+'</pre></details>'+
 '<p>Review notes save in this browser where available. Export them to keep a separate copy.</p>';
 $('review').checked=!!notes.reviewed;$('pick').value=notes.pick||'Undecided';$('note').value=notes.note||'';
 $('review').onchange=e=>{notes.reviewed=e.target.checked;save()};$('pick').onchange=e=>{notes.pick=e.target.value;save()};
 $('note').oninput=e=>{notes.note=e.target.value;save()};
 for(let [id,target] of [['copy1','style'],['copy2','words']])$(id).onclick=async e=>{
  let b=e.target,old=b.textContent;try{await navigator.clipboard.writeText($(target).textContent);b.textContent='Copied';setTimeout(()=>b.textContent=old,950)}
  catch{document.querySelector('details').open=true;window.getSelection().selectAllChildren($(target));b.textContent='Selected • Ctrl+C'}
 };
}
$('station').innerHTML=['All 28 batches',...stations].map((s,i)=>'<option value="'+(i-1)+'">'+s+'</option>').join('');
$('station').onchange=filter;$('q').oninput=filter;$('export').onclick=()=>{let a=document.createElement('a');a.href=URL.createObjectURL(new Blob([JSON.stringify(state,null,2)],{type:'application/json'}));a.download='PTX-review.json';a.click();setTimeout(()=>URL.revokeObjectURL(a.href),1000)};show(1);
</script></html>"""
def embed(data):
    return json.dumps(data, ensure_ascii=False).replace("<", "\\u003c")
(folder / "Vancouver FM.html").write_text(html.replace("PACK_DATA", embed(pack)).replace("TAKE_DATA", embed(takes)), encoding="utf8")
