const {chromium}=require('playwright'),{pathToFileURL}=require('url'),assert=require('node:assert/strict'),fs=require('fs'),path=require('path'),crypto=require('crypto');
const here=__dirname, target=path.resolve(process.argv[2]||path.join(here,'RipStream User Manual.html'));
const output=path.resolve(process.argv[3]||here);
fs.mkdirSync(output,{recursive:true});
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
 const chapters=['start','setup','first','links','formats','convert','batch','signin','browser','android','uploads','linux','controls','help'];
 assert.deepEqual(await p.locator('main > article').evaluateAll(els=>els.map(e=>e.id)),chapters);
 assert.equal(await p.locator('body > dialog#viewer').count(),1);
 const downloads='https://reliant2099.github.io/RipStream-Site/#';
 assert.equal(await p.locator('#start a[href$="#windows"]').getAttribute('href'),downloads+'windows');
 assert.equal(await p.locator('#setup a[href$="#windows"]').textContent(),'Download EXE');
 assert.equal(await p.locator('#browser a[href$="#extension"]').getAttribute('href'),downloads+'extension');
 const setup=await p.locator('#setup').textContent();
 assert.match(setup,/RipStream user manual.*RipStream user manual \(PDF\)/);
 assert.match(await p.locator('#android').textContent(),/About RipStream → User manual.*Save PDF/);
 assert.equal(await p.locator('#start a[href="#setup"] .tag').textContent(),'1.6.6');
 assert.equal(await p.locator('#setup a[href$="/windows-2026.12.15-r4"]').textContent(),'1.6.6 (build 8)');
 assert.match(setup,/188 MB[\s\S]*installer is unsigned[\s\S]*RipStream-Setup-1\.6\.6-x64\.exe/);
 assert.match(setup,/Install to allow Setup to download FFmpeg, ffprobe, Deno and yt-dlp.*GitHub.*SHA-256/);
 assert.match(await p.locator('#convert').textContent(),/Watch now opens YouTube in your default browser/);
 assert.match(await p.locator('#android').textContent(),/signed 0\.5\.3 APK.*SHA-256.*0\.4 or 0\.5 beta.*Update/);
 assert.doesNotMatch(await p.locator('main').textContent(),/invited GitHub account|available as source only|locally built installer/i);
 assert.match(await p.locator('#convert').textContent(),/Choose folder….*Save to/);
 assert.match(await p.locator('#batch').textContent(),/all selected videos finish, the link clears and the results stay visible/);
 assert.match(await p.locator('#convert').textContent(),/successful single download.*clears the link.*Paste.*Show file.*fails or you cancel.*retry/);
 assert.match(await p.locator('#batch').textContent(),/Paste a channel or playlist link.*Preview[\s\S]*Audio only[\s\S]*YouTube channel/);
 assert.match(await p.locator('#links').textContent(),/Brave’s address bar[\s\S]*opens a chat[\s\S]*Copy link/);
 assert.match(await p.locator('#linux').textContent(),/RipStream-Linux-0\.1\.0-amd64\.deb[\s\S]*0\.1\.1 development build/);
 if(width===1440||width===390)await p.screenshot({path:path.join(output,'home'+width+'.png')});
 const items=await p.locator('nav a').evaluateAll(els=>els.map(e=>e.hash));
 assert.deepEqual(items,chapters.map(id=>'#'+id));
 const go=async hash=>{
   if(width<=925)await p.locator('#menu').click();
   await p.locator('nav a[href="'+hash+'"]').click();await p.locator(hash+'.shown').waitFor();
 };
 await p.locator('#start .primary').click();await p.locator('#first.shown').waitFor();
 if(width===1440){
 const [file]=await Promise.all([p.waitForEvent('download'),p.locator('a[download]').click()]);assert.equal(digest(await file.path()),digest(path.join(here,'sample.mp4')));}
 await p.locator('#first .shot img').evaluate(img=>img.decode());
 await p.locator('#first .shot').click();
 await p.locator('#viewer[open]').waitFor({state:'visible'});
 await p.keyboard.press('Escape');
 await p.locator('#viewer').waitFor({state:'hidden'});
 await p.locator('#query').fill('firefox');await p.keyboard.press('ArrowDown');
 const targetChapter=await p.locator('#results a').first().getAttribute('href');
 await p.keyboard.press('Enter');
 // A search click hides results before the chapter's hashchange handler runs.
 await p.locator(targetChapter+'.shown').waitFor();
 assert(await p.locator('#results').isHidden());
 await p.locator('#query').fill('zzzzz');assert.match(await p.locator('#results').innerText(),/No match/);await p.keyboard.press('Escape');
 await p.locator('#query').fill('paste disappeared');await p.locator('#hit-help').waitFor();await p.keyboard.press('Enter');await p.locator('#help.shown details[open]').first().waitFor();
 const reels=p.locator('#help details').filter({hasText:'Facebook or Instagram Reel'});
 for(const query of ['facebook.com/share/r/', 'instagram.com/direct/t/']){
   await p.locator('#query').fill(query);
   assert.equal(await p.locator('#results a').first().getAttribute('href'),'#links');
   await p.keyboard.press('Enter');
   await p.locator('#links.shown').waitFor();
 }
 await p.locator('#query').fill('Paste a direct video link');
 assert.equal(await p.locator('#results a').first().getAttribute('href'),'#help');
 await p.keyboard.press('Enter');
 await p.locator('#help.shown').waitFor();
 assert.match(await reels.innerText(),/Brave’s address bar[\s\S]*opens a chat[\s\S]*Copy link/);
 await reels.locator('summary').click();
 await p.locator('#theme').click();assert.equal(await p.locator('html').getAttribute('data-theme'),'day');await p.locator('#theme').click();
 for(const item of items) {
   await go(item);
   const health=await p.evaluate(async()=>{
     const page=document.querySelector('.shown');await Promise.all(Array.from(page.querySelectorAll('img')).map(im=>im.decode()));
     return [document.documentElement.scrollWidth-window.innerWidth,document.querySelectorAll('article.shown').length, page.getBoundingClientRect().width, page.textContent.trim().length,Array.from(page.querySelectorAll('a[href^="#"]')).filter(a=>!document.getElementById(a.hash.substring(1))).length];
   });if(health[0]>1||health[1]!==1||health[2]<220||health[3]<100||health[4])throw Error('layout '+width+' '+item+' '+JSON.stringify(health));
   if((width===1440&&['#batch','#android','#setup'].includes(item))||(width===390&&item==='#first'))await p.screenshot({path:path.join(output,item.substring(1)+width+'.png')});
 }
 assert.deepEqual(errors,[]);
 if(width===1440){
   await go("#start");
   const pdf=await p.pdf({path:path.join(output,'proof.pdf'),format:'A4',preferCSSPageSize:true,printBackground:true,tagged:true});
   // Chrome writes a page dictionary for each printed sheet. Catch chapter spillover.
   const pages=pdf.toString('latin1').match(/\/Type\s*\/Page\b/g)||[];
   assert.equal(pages.length,items.length,'Expected one A4 page per manual chapter');
 }
 console.log('PASS',width,height,'all',chapters.length,'chapters, search, menu, images, zoom, theme, no external requests or console errors');await ctx.close();
 }
 } finally {await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1})
