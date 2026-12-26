import { chromium } from 'playwright'
import { preview } from 'vite'
import {strict as assert} from 'node:assert'
const server=process.env.SITE?null:await preview({preview:{host:'127.0.0.1',port:0}})
const shots=process.env.SHOTS==='1'?'../work':process.env.SHOTS
const site=process.env.SITE||'http://127.0.0.1:'+server.httpServer.address().port
const browser=await chromium.launch({channel:process.env.BROWSER||undefined,headless:true,args:['--mute-audio',...(process.env.BROWSER?[]:['--enable-unsafe-swiftshader','--use-angle=swiftshader'])]})
try{
 const page=await browser.newPage({viewport:{width:1024,height:600}})
 const errors=[]
 page.on('pageerror',e=>{console.error(e);errors.push(e.message)})
 page.on('console',msg=>{if(msg.type()==='error'){console.error(msg.text().slice(0,1200));errors.push(msg.text())}})
 page.on('response',r=>{if(r.status()>=400)errors.push(r.status()+' '+r.url())})
 console.log("CHROME",browser.version())
 page.on('requestfailed',r=>{if(r.failure()?.errorText!=='net::ERR_ABORTED')errors.push(String(r.failure()?.errorText)+' '+r.url())})
 await page.goto(site,{waitUntil:'domcontentloaded'})
 const click=t=>page.getByRole('button',{name:t}).first().click({timeout:25000})
 async function capture(id){
   if(shots)await page.screenshot({path:shots+'/'+id+'.png',timeout:12000})
   console.log(id,await page.locator('body').innerText(),"hud="+await page.locator("#hud").isVisible())
 }
 await page.getByText('Downtown Shift',{exact:false}).waitFor({timeout:30000})
 await page.waitForTimeout(600)
 await capture('home')
 await click('Downtown Shift')
 await page.keyboard.down('w')
 await page.waitForFunction(()=>document.querySelector('#speed').innerText.match(/[1-9]\d* KM/),null,{timeout:90000})
 await page.keyboard.up('w')
 await capture('city')
 await click('Pause')
 await click('Restart')
 await page.waitForFunction(()=>document.querySelector('#speed').innerText.match(/\b0 KM/),null,{timeout:10000})
 await capture('restart')
 await click('Pause');await click('Menu')
 await click('Garage');await click('Previous')
 // A fresh profile can inspect the previous cab before returning to the unlocked one.
 await click('Next')
 await page.waitForTimeout(2200);await capture('garage')
 await click('Select cab')
 await click('Endless Road')
 await page.waitForFunction(()=>document.querySelector('#score').innerText.match(/[1-9]\d* m/i),null,{timeout:90000})
 assert.equal(await page.locator('#hud').isVisible(),true)
 await capture('road')
 await click('Pause');await click('Menu')
 await click('Daily Road')
 await page.getByText(/DAILY  ?\//i).waitFor({timeout:15000})
 await capture('daily')
 await page.close()
 const phone=await browser.newPage({viewport:{width:390,height:844},hasTouch:true,isMobile:true})
 phone.on('pageerror',e=>errors.push(e.message))
 phone.on('console',m=>{if(m.type()==='error')errors.push(m.text())})
 phone.on('response',r=>{if(r.status()>=400)errors.push(r.status()+' '+r.url())})
 await phone.goto(site,{waitUntil:'domcontentloaded'})
 await phone.getByText(/Downtown Shift/).tap({timeout:40000})
 for(const [width,height] of [[390,844],[844,390]]){
   await phone.setViewportSize({width,height})
   const blocked=await phone.locator('[data-key]').evaluateAll(buttons=>buttons.filter(button=>{
     const {x,y,width,height}=button.getBoundingClientRect()
     return document.elementFromPoint(x+width/2,y+height/2)!==button
   }).map(b=>b.dataset.key))
   assert.equal(await phone.locator('[data-key]').count(),6)
   assert.deepEqual(blocked,[])
   if(shots)await phone.screenshot({path:shots+'/touch-'+width+'.png'})
   console.log('TOUCH',width,height,'6 controls clear')
 }
 // Verify a held touch reaches the actual throttle, including after rotation.
 const gas=await phone.locator('[data-key=gas]').boundingBox()
 const touch=await phone.context().newCDPSession(phone)
 await touch.send('Input.dispatchTouchEvent',{type:'touchStart',touchPoints:[{x:gas.x+gas.width/2,y:gas.y+gas.height/2}]})
 try{
   await phone.waitForFunction(()=>parseInt(document.querySelector('#speed b').innerText,10)>5,null,{timeout:40000})
   console.log('TOUCH THROTTLE',await phone.locator('#speed b').innerText())
 }finally{
   await touch.send('Input.dispatchTouchEvent',{type:'touchEnd',touchPoints:[]})
   await touch.detach()
 }
 console.log('ERRORS',errors);assert.deepEqual(errors,[])
}finally{await browser.close();await server?.close()}
