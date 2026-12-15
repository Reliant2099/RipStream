// On Windows with Playwright and Chrome, run from the checkout root:
// node Source/Packaging/render-brand.cjs dist/site dist/local/docs-refresh/brand.png
const {chromium} = require('playwright');
const fs = require('node:fs');
const path = require('node:path');

const [site, output] = process.argv.slice(2);
if (!site || !output || path.extname(output).toLowerCase() !== '.png') {
  throw new Error('Usage: node render-brand.cjs SITE_DIRECTORY OUTPUT.png');
}

// Embed just the four local assets. Rendering does not run the website or its update checks.
function asset(name) {
  const bytes = fs.readFileSync(path.resolve(site, name));
  return `data:image/${path.extname(name).slice(1)};base64,${bytes.toString('base64')}`;
}

const card = `<!doctype html>
<meta charset="utf-8">
<style>
  * {box-sizing:border-box}
  body {margin:0; background:#020914; color:#f6f8ff; font-family:"Segoe UI",system-ui,sans-serif}
  .wave {position:absolute; inset:0; width:100%; height:100%}
  main {position:absolute; left:77px; top:116px; white-space:nowrap}
  header {display:flex; align-items:center; gap:14px; font-size:50px; line-height:1; font-weight:700; letter-spacing:-.04em}
  h1 {margin:32px 0 0; font-size:78px; line-height:1.03; letter-spacing:-.045em}
  span {background:linear-gradient(105deg,#6bf5b9 15%,#75c9f8 96%); background-clip:text; color:transparent}
  p {margin:24px 0 0; font-size:32px; font-weight:600; line-height:1.3; letter-spacing:-.02em; color:#d2dced}
  .desktop {position:absolute; left:572px; top:94px; width:455px; border-radius:15px;
    border:1px solid #717d8a; box-shadow:0 20px 34px #0009,0 4px 12px #0006}
  .phone {position:absolute; right:64px; bottom:61px; width:202px; padding:15px 8px 19px;
    background:#05070a; border:1px solid #aeb6c0; border-radius:30px;
    box-shadow:0 14px 40px #000c,inset 0 0 0 2px #323943}
  .phone img {display:block; width:100%; border-radius:18px}
  .phone::after {content:""; position:absolute; bottom:6px; height:2px; width:29%; left:36%;
    border-radius:2px; background:#b6c0ca}
</style>
<img class="wave" src="${asset('wave.webp')}" alt="">
<main>
  <header><img src="${asset('logo.png')}" width="64" height="64" alt="">RipStream</header>
  <h1>Download<br><span>social videos.</span></h1>
  <p>Back up videos from six sites.<br>No ads or adware.</p>
</main>
<img class="desktop" src="${asset('windows.png')}" alt="RipStream for Windows">
<div class="phone"><img src="${asset('android.png')}" alt="RipStream for Android"></div>`;

(async () => {
  const browser = await chromium.launch({
    executablePath:process.env.RIPSTREAM_TEST_BROWSER || process.env.RIPSTREAM_CHROME ||
      'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
    args:['--disable-background-networking','--disable-sync','--no-first-run']
  });
  try {
    const page = await browser.newPage({viewport:{width:1280,height:640}, offline:true});
    await page.setContent(card);
    await page.evaluate(async () => {
      await Promise.all([...document.images].map(img => img.decode()));
      await document.fonts.ready;
      const rect = selector => document.querySelector(selector).getBoundingClientRect();
      if (rect('main').right > rect('.desktop').left - 32 || rect('main').bottom > 492 ||
          rect('.desktop').bottom > innerHeight - 32 || rect('.phone').top < 32) {
        throw new Error('Check font and screenshot dimensions. The preview no longer fits.');
      }
    });
    await page.screenshot({path:output, type:'png'});
  } finally {
    await browser.close();
  }
})();
