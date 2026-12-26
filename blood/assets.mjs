import {cpSync, readFileSync, readdirSync, statSync} from 'node:fs'
import {fileURLToPath} from 'node:url'
process.chdir(fileURLToPath(new URL('.',import.meta.url)))
function collect(path) {
  if (statSync('../assets/'+path).isDirectory()) {
    for (const file of readdirSync('../assets/'+path)) collect(path+'/'+file)
    return
  }
  if (!/\.(ttf|ogg|wav|txt|html|md|csv)$|taxi_basecolor_(ivory|midnight)\.png$/i.test(path)) return
  if (path.startsWith('audio/music/') && !/PTX_((01_MeterGlow|03_FlagfallFever|04_RushHourRiot|11_PaidInFull)_B|RADIO_(15_ExactChange|16_DontCloseYet)_A)\.ogg$/i.test(path)) return
  const source='../assets/'+path
  if (readFileSync(source).subarray(0,30).toString().startsWith('version https://git-lfs')) throw Error('Fetch LFS content for '+path)
  cpSync(source,'public/assets/'+path)
}
for(const folder of ['audio','fonts','crown-victoria','kenny_car-kit','kenney_industrial']) collect(folder)
