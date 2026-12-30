// Makes a PNG of a drawing with the linework tool itself, without its window.
// node render.cjs drawing.json picture.png [pixels for each unit] [background color]
const fs = require('fs'), path = require('path');
const { chromium } = require('playwright');

const [source, target, scale = '2', background] = process.argv.slice(2);
if (!source || !target || !(+scale > 0)) {
  console.error('Usage: node render.cjs drawing.json picture.png [scale] [background color]');
  process.exit(2);
}

(async () => {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage();
    const problems = [];
    page.on('pageerror', e => problems.push(e.message));
    await page.goto('file://' + path.join(__dirname, 'index.html'), { waitUntil: 'domcontentloaded' });
    const url = await page.evaluate(async ([text, k, color]) => {
      window.linework.open(text);
      const png = window.linework.png(k);
      if (!color) return png;
      // A background is only for looking at the design. The tool itself always saves transparent pictures
      const image = new Image(); image.src = png; await image.decode();
      const c = document.createElement('canvas'), edge = 24 * k;
      c.width = image.width + 2 * edge; c.height = image.height + 2 * edge;
      const g = c.getContext('2d'); g.fillStyle = color; g.fillRect(0, 0, c.width, c.height); g.drawImage(image, edge, edge);
      return c.toDataURL('image/png');
    }, [fs.readFileSync(source, 'utf8'), +scale, background]);
    if (problems.length) throw new Error(problems.join('\n'));
    fs.writeFileSync(target, Buffer.from(url.split(',')[1], 'base64'));
  } finally { await browser.close(); }
})().catch(e => { console.error(e.message); process.exit(1); });
