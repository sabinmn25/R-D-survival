const { chromium } = require('playwright');
(async () => {
const [, , ver, outDir, ...scenes] = process.argv;
const browser = await chromium.launch({ args: ['--use-gl=angle', '--use-angle=swiftshader', '--enable-unsafe-swiftshader', '--ignore-gpu-blocklist'] });
const page = await browser.newPage({ viewport: { width: 1920, height: 1080 }, deviceScaleFactor: 1 });
page.on('console', m => { if (m.type() === 'error' || m.type() === 'warning') console.log('[page]', m.text()); });
for (const s of scenes) {
  await page.goto(`http://127.0.0.1:${process.env.PORT || 8765}/index.html?scene=${s}&v=${ver}`);
  await page.waitForFunction(() => window.__done || window.__error, null, { timeout: 180000 });
  const err = await page.evaluate(() => window.__error);
  if (err) { console.log('ERROR', s, err); continue; }
  await page.evaluate(() => { const ui = document.getElementById('ui').getContext('2d'); });
  await page.screenshot({ path: `${outDir}/${s}.png` });
  console.log('shot', s);
}
await browser.close();
})();
