"use strict";
const {chromium} = require("playwright");
const assert = require("node:assert/strict");
const {execFileSync} = require("node:child_process");
const crypto = require("node:crypto");
const fs = require("node:fs");
const os = require("node:os");
const path = require("node:path");

// Check the candidate against a digest from its reviewed CONTENTS.sha256.
const sha256 = process.argv[3]?.toLowerCase();
const extension = path.resolve(__dirname, "../Brave");
const video = "https://www.youtube.com/watch?v=clip0000001";
const playlist = "https://www.youtube.com/playlist?list=PL0123456789abcdef";
const tab = {url:video + "&list=PL0123456789abcdef&index=3&si=discard-me", title:"Synthetic recording"};

async function capture(root) {
  const id = crypto.createHash("sha256").update(extension,"utf16le").digest("hex")
    .slice(0,32).replace(/./g, hex => "abcdefghijklmnop"[parseInt(hex,16)]);
  const origin = "chrome-extension://" + id + "/";
  const browser = await chromium.launchPersistentContext(path.join(root,"profile"), {
    executablePath:process.env.RIPSTREAM_TEST_BRAVE, headless:true, chromiumSandbox:true,
    offline:true, ignoreDefaultArgs:["--disable-extensions"],
    args:["--disable-background-networking","--disable-sync","--disable-component-update",
      "--no-first-run","--no-default-browser-check","--host-resolver-rules=MAP * ~NOTFOUND",
      "--disable-extensions-except=" + extension,"--load-extension=" + extension]
  });
  try {
    const page = await browser.newPage();
    page.setDefaultTimeout(6000);
    const errors = [];
    page.on("pageerror", e => errors.push(e.message));
    page.on("request", request => {
      if (!request.url().startsWith(origin)) errors.push("Unexpected request");
    });
    // No toolbar action means no activeTab grant. Keep the real Brave query,
    // supplying only the URL and title on the one disposable tab it selected.
    await page.addInitScript(fixture => {
      if (location.protocol !== "chrome-extension:") return;
      const api = globalThis.browser || chrome;
      const query = api.tabs.query.bind(api.tabs);
      api.tabs.query = async options => {
        const selected = await query(options);
        window.tabCheck = {options, count:selected.length, active:selected[0]?.active};
        return selected.map(item => ({...item, ...fixture}));
      };
    },tab);
    await page.goto(origin + "popup.html");
    assert.equal(await page.evaluate(() => chrome.runtime.id),id);
    const manifest = await page.evaluate(() => chrome.runtime.getManifest());
    assert.equal(manifest.name,"Open in RipStream");
    assert.equal(manifest.version,require("../package.json").version);
    assert.deepEqual(manifest.permissions,["activeTab"]);
    await page.locator("#open").waitFor({state:"visible"});
    assert.deepEqual(await page.evaluate(() => window.tabCheck),
      {options:{active:true,currentWindow:true}, count:1, active:true});
    assert.equal(await page.locator("#title").textContent(),tab.title);
    const links = [];
    for (const [mode,url] of [["video",video],["batch",playlist]]) {
      await page.locator("#" + mode).click();
      assert.equal(await page.locator("#address").inputValue(),url);
      // Read the exact browser link without ever activating the OS protocol.
      const raw = await page.locator("#open").getAttribute("href");
      assert.equal(raw,"cutroom://open/?mode=" + mode + "&url=" + encodeURIComponent(url));
      links.push(raw);
    }
    assert.deepEqual(errors,[]);
    console.log("PASS Brave MV3 " + manifest.version + " emitted video and playlist links without tracking fields");
    return links;
  } finally { await browser.close(); }
}

async function main() {
  if (process.platform !== "win32" || !process.env.RIPSTREAM_TEST_BRAVE)
    throw new Error("Set RIPSTREAM_TEST_BRAVE to brave.exe on Windows x64.");
  const app = process.argv[2];
  if (!app || !/^[a-f0-9]{64}$/.test(sha256 || ""))
    throw new Error("Supply a verified RipStream.exe path and its trusted SHA-256.");
  const binary = fs.readFileSync(app);
  assert.equal(crypto.createHash("sha256").update(binary).digest("hex"),sha256,
    "RipStream.exe differs from the trusted SHA-256");
  const temp = path.resolve(os.tmpdir());
  const root = fs.mkdtempSync(path.join(temp,"RipStream-handoff-"));
  try {
    process.env.TEMP = process.env.TMP = root;
    fs.writeFileSync(path.join(root,"RipStream.exe"),binary,{flag:"wx"});
    const framework = path.join(process.env.WINDIR,"Microsoft.NET","Framework64","v4.0.30319");
    const runner = path.join(root,"WindowsHandoff.exe");
    const run = (exe,args) => execFileSync(exe,args,{cwd:root, windowsHide:true, stdio:"inherit", timeout:30000});
    run(path.join(framework,"csc.exe"),["/nologo","/platform:x64","/codepage:65001","/r:System.Xaml.dll",
      ...["PresentationCore","PresentationFramework","WindowsBase"].map(name => "/r:" + path.join(framework,"WPF",name + ".dll")),
      "/out:" + runner, path.join(__dirname,"WindowsHandoff.cs"),path.resolve(__dirname,"../../Windows/tests/Guard.cs")]);
    const links = await capture(root);
    run(runner,links);
  } finally {
    assert.equal(path.dirname(root),temp);
    assert.match(path.basename(root),/^RipStream-handoff-[a-zA-Z0-9]{6}$/);
    fs.rmSync(root,{recursive:true,force:true,maxRetries:8,retryDelay:300});
  }
}
main().catch(e => { console.error(e.message); process.exitCode=1; });
