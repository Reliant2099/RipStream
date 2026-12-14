"use strict";
const {chromium}=require("playwright");
const path=require("node:path"), fs=require("node:fs"),crypto=require("node:crypto"), assert=require("node:assert/strict");
(async()=>{
 const ext=path.resolve(__dirname,"../Brave");
 const executablePath=process.env.RIPSTREAM_TEST_BRAVE;
 if (!executablePath || !fs.existsSync(executablePath)) throw new Error("Set RIPSTREAM_TEST_BRAVE to the Brave executable.");
 const tmp=path.resolve(__dirname,"../obj");
 fs.mkdirSync(tmp,{recursive:true});
 const isolated=fs.mkdtempSync(path.join(tmp,"brave-"));
 process.env.TEMP=process.env.TMP=isolated;
 const id=crypto.createHash("sha256").update(ext,"utf16le").digest("hex").slice(0,32).split("").map(c=>"abcdefghijklmnop"[parseInt(c,16)]).join("");
 let browser;
 try {
 browser=await chromium.launchPersistentContext(isolated,{executablePath,headless:true,chromiumSandbox:true,offline:true,ignoreDefaultArgs:['--disable-extensions'],args:['--disable-background-networking','--disable-sync','--disable-component-update','--no-default-browser-check','--no-first-run','--disable-extensions-except='+ext,'--load-extension='+ext]});
    const tab=await browser.newPage();
    tab.setDefaultTimeout(4000);
    await tab.goto("chrome-extension://"+id+"/popup.html");
    const installed=await tab.evaluate(()=>chrome.runtime.getManifest());
    assert.equal(installed.name,"Open in RipStream");assert.deepEqual(installed.permissions,["activeTab"]);
    await tab.getByText("Open a video, channel or playlist",{exact:true}).waitFor();
    assert.equal(await tab.locator("#open").isVisible(),false);
    console.log("Brave read the unpacked MV3 extension. The real runtime opened the popup in an unsupported tab and hid its handoff button.");
 } finally {
   try { if (browser) await browser.close(); }
   finally { fs.rmSync(isolated,{recursive:true,force:true,maxRetries:5,retryDelay:300}); }
 }
})().catch(e=>{console.error(e.message);process.exitCode=1;});
