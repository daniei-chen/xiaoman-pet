const fs = require("node:fs/promises");
const path = require("node:path");
const { pathToFileURL } = require("node:url");
const assert = require("node:assert/strict");
const sharp = require("sharp");
const JSZip = require("jszip");
const { chromium } = require("playwright");
const { animateCutout, frameDelays } = require("./cutout-motion.cjs");

const packOption = process.argv.find(argument => argument.startsWith("--pack="));
const root = packOption ? path.resolve(packOption.slice("--pack=".length)) : __dirname;
const pack = packOption ? require(path.join(root, "pack.json")) : {};
const title = pack.title || "小满的冬日表情";
const bundleName = pack.download || "xiaoman-stickers.zip";
const desktopColumns = pack.columns || 4;
const size = 384;
const art = { left: 17, top: 12, width: 350, height: 303 };
const staticStickers = pack.staticStickers || [
  { key: "01-received", label: "收到！", file: "01-收到.png", ink: "#68442f", paper: "#f1e8d8" },
  { key: "02-yay", label: "好耶！", file: "02-好耶.png", ink: "#8c4937", paper: "#f9e7db" },
  { key: "03-looking", label: "盯……", file: "03-盯.png", ink: "#35516a", paper: "#dfeaf1" },
  { key: "04-wait", label: "等我一下", file: "04-等我一下.png", ink: "#4a567a", paper: "#e8e7f0" },
  { key: "05-hug", label: "抱抱", file: "05-抱抱.png", ink: "#854c53", paper: "#f2e4e3" },
  { key: "06-goodnight", label: "晚安", file: "06-晚安.png", ink: "#4c5075", paper: "#e4e5ef" }
];
const animations = pack.animations || [
  { key: "07-wave", label: "嗨～", file: "07-嗨.gif", ink: "#4d6054", paper: "#e4ece0",
    row: 3, hold: [210, 210, 320, 260], poster: 2 },
  { key: "08-snow", label: "捏雪球", file: "08-捏雪球.gif", ink: "#355b72", paper: "#deedf3",
    row: 7, hold: [290, 170, 220, 240, 190, 300], poster: 3 }
];
const allStickers = [...staticStickers, ...animations];
if (pack.originalArtMotion || process.argv.includes("--original-art-motion")) {
  for (const sticker of animations.filter(item => item.strip)) {
    sticker.cutout = true;
    sticker.hold = frameDelays;
    sticker.poster = 7;
  }
}

function boundsFromAlpha(pixels, width, height, minimum) {
  let left = width;
  let top = height;
  let right = -1;
  let bottom = -1;
  let clear = 0;
  for (let row = 0; row < height; row++) {
    for (let column = 0; column < width; column++) {
      const alpha = pixels[(row * width + column) * 4 + 3];
      if (alpha < 12) clear++;
      if (alpha < minimum) continue;
      left = Math.min(left, column);
      top = Math.min(top, row);
      right = Math.max(right, column);
      bottom = Math.max(bottom, row);
    }
  }
  assert.ok(right >= left && bottom >= top, "Missing artwork");
  return { left, top, right, bottom, clear };
}

function expand(box, padding, width, height) {
  const left = Math.max(0, box.left - padding);
  const top = Math.max(0, box.top - padding);
  return {
    left,
    top,
    width: Math.min(width, box.right + padding + 1) - left,
    height: Math.min(height, box.bottom + padding + 1) - top
  };
}

async function caption(page, sticker) {
  const base64 = await page.evaluate(({ size, label, ink }) => {
    const canvas = document.createElement("canvas");
    canvas.width = size;
    canvas.height = size;
    const context = canvas.getContext("2d");
    const power = label.length >= 5 ? 44 : 50;
    context.font = "900 " + power + 'px "Noto Sans SC", "Microsoft YaHei UI", sans-serif';
    context.letterSpacing = "2.5px";
    context.textAlign = "center";
    const metrics = context.measureText(label);
    const center = 347 + (metrics.actualBoundingBoxAscent - metrics.actualBoundingBoxDescent) / 2;
    context.lineJoin = "round";
    context.lineWidth = 11;
    context.strokeStyle = "#fffdf8";
    context.strokeText(label, size / 2, center);
    context.fillStyle = ink;
    context.fillText(label, size / 2, center);
    return canvas.toDataURL("image/png").split(",")[1];
  }, { size, label: sticker.label, ink: sticker.ink });
  return Buffer.from(base64, "base64");
}

async function fitArtwork(input, labelImage, slide) {
  const moving = slide !== undefined;
  const resized = await sharp(input)
    .resize(moving ? 244 : art.width, moving ? 266 : art.height,
      { fit: "inside", kernel: sharp.kernel.lanczos3 })
    .png()
    .toBuffer({ resolveWithObject: true });
  return sharp({
    create: { width: size, height: size, channels: 4, background: { r: 0, g: 0, b: 0, alpha: 0 } }
  }).composite([
    { input: resized.data, left: Math.round((size - resized.info.width) / 2) + (slide || 0),
      top: moving ? art.top + art.height - resized.info.height : art.top + Math.round((art.height - resized.info.height) / 2) },
    { input: labelImage, left: 0, top: 0 }
  ]).png().toBuffer();
}

async function buildStill(sticker, runningBrowser) {
  const file = path.join(root, "sources", sticker.key + ".png");
  const png = sharp(file);
  assert.ok((await png.metadata()).hasAlpha, sticker.key + " needs a transparency channel");
  const decoded = await png.clone().ensureAlpha().raw().toBuffer({ resolveWithObject: true });
  const { width, height } = decoded.info;
  const bounds = boundsFromAlpha(decoded.data, width, height, 132);
  assert.ok(bounds.clear > width * height * 0.08, sticker.key + " needs a transparent surround");
  const crop = expand(bounds, Math.round(Math.min(width, height) * 0.018), width, height);
  const image = await png.extract(crop).png().toBuffer();
  const final = await fitArtwork(image, await caption(runningBrowser, sticker));
  await fs.writeFile(path.join(root, "stickers", sticker.file), final);
}

async function readAtlasFrames(sticker) {
  const sheet = path.join(root, "..", "Pets", "winter", "final", "spritesheet-extended.webp");
  const tileWidth = 192;
  const tileHeight = 208;
  const frameAssets = [];
  const combined = { left: tileWidth, top: tileHeight, right: 0, bottom: 0 };
  for (const column of sticker.hold.keys()) {
    const frame = await sharp(sheet)
      .extract({ left: column * tileWidth, top: sticker.row * tileHeight, width: tileWidth, height: tileHeight })
      .png().toBuffer();
    const pixels = await sharp(frame).ensureAlpha().raw().toBuffer();
    const bounds = boundsFromAlpha(pixels, tileWidth, tileHeight, 18);
    combined.left = Math.min(combined.left, bounds.left);
    combined.top = Math.min(combined.top, bounds.top);
    combined.right = Math.max(combined.right, bounds.right);
    combined.bottom = Math.max(combined.bottom, bounds.bottom);
    frameAssets.push(frame);
  }

  const crop = expand(combined, 3, tileWidth, tileHeight);
  return Promise.all(frameAssets.map(frame => sharp(frame).extract(crop).png().toBuffer()));
}

function findStripCuts(density, count, range, description) {
  const occupiedLimit = Math.max(7, Math.floor(range * 0.014));
  const step = density.length / count;
  const cuts = [0];
  for (let boundary = 1; boundary < count; boundary++) {
    const center = boundary * step;
    const radius = Math.round(step * 0.27);
    let bestCut = -1;
    let bestScore = Infinity;
    for (let position = Math.floor(center - radius); position <= Math.ceil(center + radius); position++) {
      let localMaximum = 0;
      for (let offset = -3; offset <= 3; offset++) {
        localMaximum = Math.max(localMaximum, density[position + offset] || 0);
      }
      const score = localMaximum + 0.014 * Math.abs(position - center);
      if (localMaximum <= occupiedLimit && score < bestScore) {
        bestCut = position;
        bestScore = score;
      }
    }
    assert.ok(bestCut > cuts[cuts.length - 1], description + " needs clear gaps between poses");
    cuts.push(bestCut);
  }
  return [...cuts, density.length];
}

function stripWindows(pixels, width, height, sticker) {
  const across = (top, bottom) => {
    const density = new Uint32Array(width);
    for (let y = top; y < bottom; y++) {
      for (let x = 0; x < width; x++) {
        if (pixels[(y * width + x) * 4 + 3] >= 175) density[x]++;
      }
    }
    return density;
  };
  const windows = [];
  if (sticker.stripLayout === "grid" || (sticker.stripLayout !== "row" && width / height < 1.65)) {
    const density = new Uint32Array(height);
    for (let y = 0; y < height; y++) {
      for (let x = 0; x < width; x++) {
        if (pixels[(y * width + x) * 4 + 3] >= 175) density[y]++;
      }
    }
    const rows = findStripCuts(density, 2, width, sticker.key);
    for (let row = 0; row < 2; row++) {
      const top = rows[row];
      const bottom = rows[row + 1];
      const cuts = findStripCuts(across(top, bottom), 2, bottom - top, sticker.key);
      for (let index = 0; index < 2; index++) {
        windows.push({ left: cuts[index], top, width: cuts[index + 1] - cuts[index], height: bottom - top });
      }
    }
  } else {
    const cuts = findStripCuts(across(0, height), 4, height, sticker.key);
    for (let index = 0; index < 4; index++) {
      windows.push({ left: cuts[index], top: 0, width: cuts[index + 1] - cuts[index], height });
    }
  }
  return windows;
}

async function readGeneratedFrames(sticker) {
  const source = path.join(root, "sources", sticker.key + "-motion.png");
  const image = sharp(source);
  const meta = await image.metadata();
  assert.ok(meta.hasAlpha, sticker.key + " needs transparent animation art");
  const { width, height } = meta;
  const pixels = await image.clone().ensureAlpha().raw().toBuffer();
  const windows = stripWindows(pixels, width, height, sticker);
  const frames = [];
  for (const window of windows) {
    const extracted = image.clone().extract(window);
    const raw = await extracted.clone().ensureAlpha().raw().toBuffer();
    const bounds = boundsFromAlpha(raw, window.width, window.height, 132);
    const heightOfBear = bounds.bottom - bounds.top + 1;
    const widthOfBear = bounds.right - bounds.left + 1;
    assert.ok(bounds.clear > window.width * window.height * 0.075, sticker.key + " has an opaque panel");
    assert.ok(widthOfBear > window.width * 0.26 && heightOfBear > window.height * 0.28, sticker.key + " has a missing pose");
    assert.ok(bounds.left > 4 && bounds.right < window.width - 5 && bounds.top > 2 &&
      bounds.bottom < window.height - 3, sticker.key + " has a clipped pose");

    const crop = expand(bounds, Math.max(8, Math.round(heightOfBear * 0.017)), window.width, window.height);
    let total = 0;
    let centerSum = 0;
    for (let y = bounds.bottom - Math.round(heightOfBear * 0.07); y <= bounds.bottom; y++) {
      for (let x = bounds.left; x <= bounds.right; x++) {
        if (raw[(y * window.width + x) * 4 + 3] > 200) {
          centerSum += x;
          total++;
        }
      }
    }
    const pivot = Math.round(total ? centerSum / total : (bounds.left + bounds.right) / 2) - crop.left;
    const ankleLine = bounds.bottom + 1 - crop.top;
    const frame = await image.clone().extract({
      left: window.left + crop.left, top: window.top + crop.top, width: crop.width, height: crop.height
    }).png().toBuffer();
    frames.push({ frame, pivot, ankleLine, width: crop.width, height: crop.height });
  }

  const half = Math.max(...frames.map(frame => Math.max(frame.pivot, frame.width - frame.pivot))) + 3;
  const baseline = Math.max(...frames.map(frame => frame.ankleLine)) + 3;
  const below = Math.max(...frames.map(frame => frame.height - frame.ankleLine)) + 3;
  return Promise.all(frames.map(frame => sharp({
    create: { width: half * 2, height: baseline + below, channels: 4, background: { r: 0, g: 0, b: 0, alpha: 0 } }
  }).composite([{ input: frame.frame, left: half - frame.pivot, top: baseline - frame.ankleLine }]).png().toBuffer()));
}

async function buildAnimation(sticker, runningBrowser) {
  let layers;
  if (sticker.cutout) {
    layers = await animateCutout(runningBrowser, root, sticker);
  } else {
    const frameAssets = sticker.strip ? await readGeneratedFrames(sticker) : await readAtlasFrames(sticker);
    const order = sticker.order || [...frameAssets.keys()];
    assert.equal(order.length, sticker.hold.length, sticker.key);
    const labelImage = await caption(runningBrowser, sticker);
    layers = [];
    for (const [index, selected] of order.entries()) {
      assert.ok(frameAssets[selected], sticker.key + " has a missing frame");
      layers.push(await fitArtwork(frameAssets[selected], labelImage, sticker.slide?.[index]));
    }
  }
  const raw = Buffer.concat(await Promise.all(layers.map(layer => sharp(layer).ensureAlpha().raw().toBuffer())));
  await sharp(raw, { raw: { width: size, height: size * layers.length, pageHeight: size, channels: 4 } })
    .gif({ loop: 0, delay: sticker.hold, dither: 0.55, colours: 256, keepDuplicateFrames: true })
    .toFile(path.join(root, "stickers", sticker.file));
  await fs.writeFile(path.join(root, "sources", sticker.key + "-poster.png"), layers[sticker.poster]);
}

function href(file) {
  return "stickers/" + encodeURIComponent(file);
}

function buildGallery(isCover, stickerUrls, bundleUrl) {
  const cards = allStickers.map(sticker => {
    const animated = Boolean(sticker.hold);
    const source = isCover
      ? animated ? "sources/" + sticker.key + "-poster.png" : href(sticker.file)
      : stickerUrls.get(sticker.file);
    const badge = animated && staticStickers.length ? '<span class="motion" aria-hidden="true">动图</span>' : "";
    return '<a class="sticker" style="--card:' + sticker.paper + '" href="' + href(sticker.file) +
      '" download="' + sticker.file + '" aria-label="保存' + sticker.label + '"><img src="' + source +
      '" alt="' + sticker.label + '" width="384" height="384">' + badge + "</a>";
  }).join("\n");
  const saveScript = isCover ? "" :
    '<script id="bundle" type="application/octet-stream">' + bundleUrl + '</script>' +
    '<script>' +
    'document.querySelectorAll("a[download]").forEach(link => link.addEventListener("click", event => {' +
      'event.preventDefault();' +
      'const image = link.querySelector("img");' +
      'const source = image ? image.src : document.getElementById("bundle").textContent;' +
      'const comma = source.indexOf(",");' +
      'const bytes = Uint8Array.from(atob(source.slice(comma + 1)), symbol => symbol.charCodeAt(0));' +
      'const type = source.slice(5, comma).split(";")[0];' +
      'const url = URL.createObjectURL(new Blob([bytes], {type}));' +
      'const download = document.createElement("a");' +
      'download.href = url; download.download = link.download;' +
      'document.body.appendChild(download); download.click(); download.remove();' +
      'setTimeout(() => URL.revokeObjectURL(url), 10000);' +
    '}));' +
    '</script>';
  return '<!doctype html><html lang="zh-CN"><meta charset="utf-8">' +
    '<meta name="viewport" content="width=device-width,initial-scale=1">' +
    '<title>' + title + '</title><style>' +
    '*{box-sizing:border-box}body{margin:0;background:#f9f6ef;color:#392b24;font:16px "Noto Sans SC","Microsoft YaHei",sans-serif}' +
    'main{max-width:1220px;margin:0 auto;padding:54px 60px 56px;background:radial-gradient(ellipse at 98% 0%,#e7eff5 0%,#f9f6ef 58%)}' +
    'header{display:flex;justify-content:space-between;align-items:center;gap:12px;margin-bottom:32px}' +
    'h1{font-size:44px;line-height:1.22;font-weight:900;letter-spacing:.05em;margin:0}' +
    'header p{margin:10px 0 0;color:#65564d;font-size:16px;letter-spacing:.08em}' +
    '.download{color:#fffaf2;background:#3d5265;border-radius:13px;padding:12px 18px;text-decoration:none;font-size:15px;font-weight:750;white-space:nowrap}' +
    '.items{display:grid;grid-template-columns:repeat(' + desktopColumns + ',minmax(0,1fr));gap:14px}' +
    '.sticker{display:grid;place-items:center;position:relative;text-decoration:none;background:var(--card);border-radius:23px;padding:12px}' +
    '.sticker:hover{box-shadow:inset 0 0 0 2px rgba(76,62,47,.2)}.sticker:focus-visible,.download:focus-visible{outline:3px solid #725644;outline-offset:2px}' +
    'img{display:block;width:100%;height:auto;aspect-ratio:1;object-fit:contain}' +
    '.motion{position:absolute;top:12px;right:13px;background:#fffdf8;color:#475864;padding:3px 8px;font-size:11px;font-weight:750;border-radius:14px}' +
    '@media(max-width:700px){main{padding:30px 16px}h1{font-size:28px}header{margin-bottom:20px}header p{font-size:12px}.items{grid-template-columns:repeat(2,minmax(0,1fr));gap:10px}.sticker{padding:5px;border-radius:16px}.motion{top:8px;right:8px}.download{padding:8px 11px;font-size:12px}}' +
    '</style><main><header><div><h1>' + title + '</h1><p>' +
    (staticStickers.length ? staticStickers.length + ' 张静态图 · ' + animations.length + ' 张动图'
      : animations.length + ' 张透明底 GIF') + '</p></div>' +
    (isCover ? "" : '<a class="download" download="' + bundleName + '" href="' + bundleName + '">下载全套</a>') +
    '</header><section class="items" aria-label="小满的表情">' + cards + '</section></main>' +
    saveScript + '</html>';
}

async function bundleStickers() {
  const zip = new JSZip();
  const inputs = new Map();
  const stickerUrls = new Map();
  for (const sticker of allStickers) {
    const data = await fs.readFile(path.join(root, "stickers", sticker.file));
    const name = path.basename(bundleName, ".zip") + "/" + sticker.file;
    inputs.set(name, data);
    stickerUrls.set(sticker.file, (sticker.hold ? "data:image/gif;base64," : "data:image/png;base64,") + data.toString("base64"));
    zip.file(name, data, { createFolders: false });
  }
  const archive = await zip.generateAsync({
    type: "nodebuffer", compression: "DEFLATE", compressionOptions: { level: 6 }
  });
  const reopened = await JSZip.loadAsync(archive, { checkCRC32: true });
  assert.deepEqual(Object.keys(reopened.files), [...inputs.keys()]);
  for (const [name, data] of inputs) {
    assert.deepEqual(await reopened.file(name).async("nodebuffer"), data, name);
  }
  await fs.writeFile(path.join(root, bundleName), archive);
  return { stickerUrls, bundleUrl: "data:application/zip;base64," + archive.toString("base64") };
}

async function validateStickers(collection) {
  for (const sticker of collection) {
    const file = path.join(root, "stickers", sticker.file);
    const decoder = sharp(file, { animated: Boolean(sticker.hold) });
    const metadata = await decoder.metadata();
    assert.equal(metadata.width, size, sticker.key);
    assert.equal(metadata.pageHeight ?? metadata.height, size, sticker.key);
    assert.equal(metadata.pages ?? 1, sticker.hold?.length ?? 1, sticker.key);
    assert.ok(metadata.hasAlpha, sticker.key);
    if (sticker.hold) {
      assert.deepEqual(metadata.delay, sticker.hold, sticker.key);
      assert.equal(metadata.loop, 0, sticker.key);
    }
    const allPixels = await decoder.clone().ensureAlpha().raw().toBuffer();
    const cellBytes = size * size * 4;
    assert.equal(allPixels.length, cellBytes * (metadata.pages ?? 1), sticker.key);
    for (let offset = 0; offset < allPixels.length; offset += cellBytes) {
      const visible = boundsFromAlpha(allPixels.subarray(offset, offset + cellBytes), size, size, 32);
      assert.ok(visible.top >= 6 && visible.left >= 8 && visible.right < size - 7 && visible.bottom < size - 6, sticker.key);
    }
    console.log(sticker.file, metadata.pages ?? 1, (await fs.stat(file)).size);
  }
}

async function main() {
  const browser = await chromium.launch({ headless: true });
  try {
    const page = await browser.newPage({ viewport: { width: 1220, height: 860 } });
    await page.evaluate(async labels => {
      await document.fonts.load('900 50px "Noto Sans SC"', labels);
    }, allStickers.map(sticker => sticker.label).join(""));
    for (const sticker of animations) await buildAnimation(sticker, page);
    if (process.argv.includes("--motion-only")) {
      await validateStickers(animations);
      return;
    }
    for (const sticker of staticStickers) await buildStill(sticker, page);
    await validateStickers(allStickers);
    const { stickerUrls, bundleUrl } = await bundleStickers();
    const preview = path.join(root, "preview.html");
    const cover = path.join(root, "sources", "cover-page.html");
    await fs.writeFile(preview, buildGallery(false, stickerUrls, bundleUrl));
    await fs.writeFile(cover, buildGallery(true).replace("<main>", '<base href="../"><main>'));
    await page.goto(pathToFileURL(cover).href);
    await page.evaluate(async () => {
      await document.fonts.ready;
      await Promise.all(Array.from(document.images, image => image.decode()));
    });
    await page.locator("main").screenshot({ path: path.join(root, "preview.png") });
    await page.setViewportSize({ width: 390, height: 780 });
    await page.goto(pathToFileURL(preview).href);
    await page.evaluate(() => Promise.all(Array.from(document.images, image => image.decode())));
    assert.equal(await page.locator("a.sticker[download]").count(), allStickers.length);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= window.innerWidth));
    for (const [selector, expected] of [["a.download", bundleName], ["a.sticker:first-child", allStickers[0].file]]) {
      const [download] = await Promise.all([
        page.waitForEvent("download", { timeout: 6000 }),
        page.locator(selector).click()
      ]);
      assert.equal(download.suggestedFilename(), expected);
      assert.equal(await download.failure(), null);
    }
    console.log("Verified preview, mobile layout, and both ZIP and individual downloads.");
  } finally {
    await browser.close();
  }
}

main().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
