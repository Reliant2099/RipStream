"use strict";
const assert = require("node:assert/strict");
const {chromium} = require("playwright");
const path = require("node:path");
const {pathToFileURL} = require("node:url");
const fs = require("node:fs");
const root=path.resolve(__dirname,"..");
const address="https://www.youtube.com/watch?v=clip0000001&list=PL1234567890abcdef&si=private";
const title="Summer reflections • A live recording from the garden — YouTube";
(async () => {
 const executablePath = process.env.RIPSTREAM_TEST_BROWSER || undefined;
 const bin=path.join(root,"obj","popup");
 fs.mkdirSync(bin,{recursive:true});
 process.env.TMP=process.env.TEMP=bin;
 const browser = await chromium.launch({headless:true,chromiumSandbox:true,executablePath,args:["--disable-background-networking","--disable-sync","--disable-component-update"]});
 try {
  for (const [dir,mode] of [["Brave","chrome"],["Firefox","browser"]]) {
   const page=await browser.newPage({viewport:{width:376,height:550},offline:true});
   const errors=[];
   page.on("pageerror",e=>errors.push(e.message));
   page.on("request",request=>{if(!request.url().startsWith("file:"))errors.push(request.url());});
   await page.addInitScript(({address,title,mode})=>{
     const api=globalThis[mode] || (globalThis[mode]={});
     api.tabs={query:async params=>{globalThis.query=params;return [{url:address,title}]}};
     Object.defineProperty(navigator,"clipboard",{value:{writeText:async value=>{globalThis.saved=value;}}});
     document.addEventListener("click",e=>{const a=e.target.closest("a");if(a){e.preventDefault();globalThis.handoff=a.href;}},true);
    },{address,title,mode});
   await page.goto(pathToFileURL(path.join(root,dir,"popup.html")).href);
   assert.equal(await page.title(),"Open in RipStream");
   assert.equal(await page.locator("header strong").innerText(),"RipStream");
   assert.equal((await page.locator("#open").textContent()).trim(),"Open in RipStream");
   assert.deepEqual(await page.evaluate(()=>globalThis.query),{active:true,currentWindow:true});
   assert.equal(await page.locator("#title").textContent(),title);
   assert.equal(await page.evaluate(()=>globalThis.handoff || globalThis.saved),undefined);
   assert.equal(await page.locator("#address").inputValue(),"https://www.youtube.com/watch?v=clip0000001");
   await page.locator("#batch").click({timeout:2000});
   await page.waitForTimeout(30);
   const list="https://www.youtube.com/playlist?list=PL1234567890abcdef";
   assert.equal(await page.locator("#address").inputValue(),list);
   assert.equal(await page.locator("#kind").innerText(),"Playlist");
   assert.match(await page.locator("#hint").innerText(),/Preview public recordings/);
   assert.doesNotMatch(await page.locator("#hint").innerText(),/sign[ -]?in/i);
   assert.equal(await page.evaluate(()=>document.body.scrollWidth),376);
   await page.locator("body").screenshot({path:path.join(bin,dir+"-popup.png")});
   await page.locator("#copy").click();
   assert.equal(await page.evaluate(()=>globalThis.saved),list);
   await page.locator("#open").click();
   assert.equal(await page.evaluate(()=>globalThis.handoff),"cutroom://open/?mode=batch&url="+encodeURIComponent(list));
   await page.locator("#video").click();
   assert.match(await page.locator("#hint").innerText(),/Sign in there if needed/);
   await page.locator("#open").click();
   assert.equal(await page.evaluate(()=>globalThis.handoff),"cutroom://open/?mode=video&url="+encodeURIComponent("https://www.youtube.com/watch?v=clip0000001"));
   await page.evaluate(()=>{navigator.clipboard.writeText=async()=>{throw Error("blocked")};});
   await page.locator("#copy").click();
   assert.match(await page.locator("#status").textContent(),/Ctrl\+C/);
   await page.addInitScript(()=>{const api=globalThis.browser || globalThis.chrome;api.tabs.query=async()=>[{url:"chrome://extensions",title:"Unsupported"}];});
   await page.reload();
   assert.equal(await page.locator("#actions").isVisible(),false);
   assert.equal(await page.locator("#open").getAttribute("href"),null);
   assert.deepEqual(errors,[]);
   await page.close();
   console.log("PASS "+dir+" popup component with simulated active tab, protocol handler and clipboard");
  }
 } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1;});
