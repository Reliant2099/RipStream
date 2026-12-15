// Run against the local output of catalog.py. Never click remote downloads.
const {chromium} = require('playwright');
const {pathToFileURL} = require('node:url');
const path = require('node:path');
const fs = require('node:fs');
const assert = require('node:assert/strict');
const records = require('../../updates/catalog.json').preview;
const repo = 'https://github.com/Reliant2099/RipStream';
const script = fs.readFileSync(path.resolve(process.argv[2], 'site.js'), 'utf8');
if (Object.values(records).some(r => !r.filename)) assert.ok(script.includes('build.guide'));
assert.doesNotMatch(script, /RipStream-Testers/i);
const site = pathToFileURL(path.resolve(process.argv[2], 'index.html')).href;
const evidence = path.resolve(process.argv[3]);
fs.mkdirSync(evidence, {recursive:true});
(async () => {
  const browser = await chromium.launch({headless:true, executablePath:process.env.RIPSTREAM_TEST_BROWSER,
    args:['--disable-background-networking','--disable-sync','--no-first-run']});
  try {
    for (const width of [1440,390,320]) {
      const page = await browser.newPage({viewport:{width,height:900},offline:true});
      const errors=[];
      page.on('console',m=>{if (['error','warning'].includes(m.type())) errors.push(m.text())});
      page.on('pageerror',e=>errors.push(e.message));
      page.on('request',r=>{if (/^https?:/.test(r.url())) errors.push(r.url())});
      await page.goto(site);
      assert.match(await page.title(), /RipStream/);
      assert.doesNotMatch(await page.content(), /RipStream-Testers/i);
      assert.equal(await page.getByRole('tab').count(),5);
      await page.locator('#get').click();
      await page.locator('#tab-windows').focus();
      await page.keyboard.press('ArrowRight');
      assert.equal(await page.locator('#tab-macos').getAttribute('aria-selected'), 'true');
      for (const [id,r] of Object.entries(records)) {
        await page.goto(site+'#'+id);
        await page.waitForSelector('#tab-'+id+'[aria-selected=true]',{timeout:4000});
        assert.equal(page.url(),site+'#'+id);
        assert.ok((await page.locator('#title').innerText()).length>3);
        const sourceOnly = !r.filename;
        const href = await page.locator('#download').getAttribute('href');
        const label = (await page.locator('#download span').innerText()).trim();
        if (sourceOnly) {
          assert.ok(['windows','android'].includes(id));
          assert.equal(label,'View build guide');
          assert.match(await page.locator('#version').innerText(), /^Source only/);
          const folder = id === 'windows' ? 'Windows' : 'Android';
          assert.equal(href, repo+'/blob/master/Source/'+folder+'/README.md');
          assert.ok(await page.locator('.verify').isHidden());
          assert.equal(await page.locator('#hash').textContent(), '');
        } else {
          assert.equal(label,'Download '+path.extname(r.filename).slice(1).toUpperCase());
          assert.ok((await page.locator('#version').innerText()).includes(r.version));
          const base = repo+'/releases/download/'+r.tag;
          assert.equal(href, base+'/'+r.filename);
          await page.locator('.verify summary').click();
          assert.equal(await page.locator('#hash').innerText(),r.sha256);
        }
        assert.ok(await page.evaluate(()=>document.documentElement.scrollWidth<=window.innerWidth+1));
        assert.equal(await page.locator('nextjs-portal, vite-error-overlay').count(),0);
        if (id === (width>500 ? 'windows' : 'android')) {
          await page.locator('#downloads').evaluate(e=>e.scrollIntoView({behavior:'instant'}));
          await page.screenshot({path:path.join(evidence,'downloads-'+width+'.png')});
        }
        if (!sourceOnly) await page.locator('.verify summary').click();
      }
      assert.deepEqual(errors, []);
      console.log('PASS',width,'five deep links, versions, hashes, access URLs, keyboard and layout');
      await page.close();
    }
  } finally { await browser.close() }
})().catch(error=>{ console.error(error); process.exitCode=1; });
