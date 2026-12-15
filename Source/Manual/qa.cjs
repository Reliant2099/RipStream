const {chromium}=require('playwright'),{pathToFileURL}=require('url'),assert=require('node:assert/strict'),fs=require('fs'),path=require('path'),crypto=require('crypto');
const here=__dirname, target=path.resolve(process.argv[2]||path.join(here,'RipStream User Manual.html'));
const digest=file=>crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.RIPSTREAM_CHROME||'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',headless:true,args:['--no-first-run','--disable-background-networking','--disable-sync']});
 try{
 for(const [width,height] of [[1440,940],[390,844],[820,1024],[320,720],[1024,768]]){
 const ctx=await browser.newContext({viewport:{width,height},acceptDownloads:true,offline:true});
 const p=await ctx.newPage();p.setDefaultTimeout(3500);
 const errors=[];
 p.on('console',m=>{if(['error','warning'].includes(m.type()))errors.push(m.text().slice(0,200))});
 p.on('pageerror',e=>errors.push(e.message));p.on('request',r=>{if(/^https?:/.test(r.url()))errors.push(r.url())});
 await p.goto(pathToFileURL(target).href);
 assert.equal(await p.title(),'RipStream user manual');assert.equal(p.url(),pathToFileURL(target).href);assert.equal(await p.locator('article:visible h1').textContent(),'RipStream user manual');
 assert.equal(await p.locator('main article').count(),14);
 assert.equal(await p.locator('nav a[href="#review"]').count(),1);
 if(width===1440||width===390)await p.screenshot({path:path.join(here,'home'+width+'.png')});
 const items=await p.locator('nav a').evaluateAll(els=>els.map(e=>e.hash));
 const go=async hash=>{
   if(width<=925)await p.locator('#menu').click();
   await p.locator('nav a[href="'+hash+'"]').click();await p.locator(hash+'.shown').waitFor();
 };
 await p.locator('#start .primary').click();await p.locator('#first.shown').waitFor();
 if(width===1440){
 const [file]=await Promise.all([p.waitForEvent('download'),p.locator('a[download]').click()]);assert.equal(digest(await file.path()),digest(path.join(here,'sample.mp4')));}
 await p.locator('#first .shot').click();assert(await p.locator('#viewer').isVisible());await p.keyboard.press('Escape');assert.equal(await p.locator('#viewer').isVisible(),false);
 await p.locator('#query').fill('firefox');await p.keyboard.press('ArrowDown');await p.keyboard.press('Enter');
 assert(await p.locator('#results').isHidden());
 await p.locator('#query').fill('zzzzz');assert.match(await p.locator('#results').innerText(),/No match/);await p.keyboard.press('Escape');
 await p.locator('#query').fill('paste disappeared');await p.keyboard.press('Enter');await p.locator('#help.shown details[open]').first().waitFor();
 await p.locator('#theme').click();assert.equal(await p.locator('html').getAttribute('data-theme'),'day');await p.locator('#theme').click();
 for(const item of items) {
   await go(item);
   const health=await p.evaluate(async()=>{
     const page=document.querySelector('.shown');await Promise.all(Array.from(page.querySelectorAll('img')).map(im=>im.decode()));
     return [document.documentElement.scrollWidth-window.innerWidth,document.querySelectorAll('article.shown').length, page.getBoundingClientRect().width, page.textContent.trim().length,Array.from(page.querySelectorAll('a[href^="#"]')).filter(a=>!document.getElementById(a.hash.substring(1))).length];
   });if(health[0]>1||health[1]!==1||health[2]<220||health[3]<100||health[4])throw Error('layout '+width+' '+item+' '+JSON.stringify(health));
   if((width===1440&&['#batch','#android','#jellyfin'].includes(item))||(width===390&&item==='#first'))await p.screenshot({path:path.join(here,item.substring(1)+width+'.png')});
 }
 assert.deepEqual(errors,[]);
 if(width===1440){await go("#start");await p.pdf({path:path.join(here,'proof.pdf'),format:'A4',preferCSSPageSize:true,printBackground:true,tagged:true});}
 console.log('PASS',width,height,'all 14 chapters, search, menu, images, zoom, theme, no external requests or console errors');await ctx.close();
 }
 } finally {await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
