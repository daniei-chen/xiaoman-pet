const fs = require("node:fs/promises");
const path = require("node:path");

const frameDelays = [180, 80, 70, 70, 70, 80, 90, 100, 80, 70, 70, 90, 120, 180, 170, 130];
const originals = {
  "01-morning": "01",
  "02-thanks": "02",
  "03-what": "03",
  "04-earmuffs": "04",
  "05-laugh": "05",
  "06-dinner": "06"
};

async function animateCutout(page, root, sticker) {
  const number = originals[sticker.key];
  const original = await fs.readFile(path.join(root, "sources", "motion-references", number + ".png"));
  const source = "data:image/png;base64," + original.toString("base64");
  const result = await page.evaluate(async ({ source, key, frames }) => {
    const sprite = new Image();
    sprite.src = source;
    await sprite.decode();
    const size = sprite.naturalWidth;
    const captionTop = 316;
    const canvas = document.createElement("canvas");
    canvas.width = canvas.height = size;
    const brush = canvas.getContext("2d");
    brush.imageSmoothingQuality = "high";
    const cycle = Math.PI * 2;
    const output = [];

    function heart(x, y, radius, alpha) {
      brush.save();
      brush.translate(x, y);
      brush.scale(radius, radius);
      brush.globalAlpha = alpha;
      brush.fillStyle = "#e389a2";
      brush.strokeStyle = "#fff4f3";
      brush.lineWidth = 0.14;
      brush.beginPath();
      brush.moveTo(0, 0.80);
      brush.bezierCurveTo(-0.22, 0.52, -0.83, 0.23, -0.69, -0.26);
      brush.bezierCurveTo(-0.57, -0.66, -0.12, -0.59, 0, -0.27);
      brush.bezierCurveTo(0.16, -0.59, 0.56, -0.66, 0.69, -0.26);
      brush.bezierCurveTo(0.83, 0.23, 0.22, 0.52, 0, 0.80);
      brush.closePath();
      brush.stroke();
      brush.fill();
      brush.restore();
    }

    function spark(x, y, radius, alpha) {
      brush.save();
      brush.globalAlpha = alpha;
      brush.fillStyle = "#f4c073";
      brush.strokeStyle = "#fff5e1";
      brush.lineWidth = 2.4;
      brush.beginPath();
      brush.moveTo(x, y - radius);
      brush.quadraticCurveTo(x + 1.7, y - 1.7, x + radius, y);
      brush.quadraticCurveTo(x + 1.7, y + 1.7, x, y + radius);
      brush.quadraticCurveTo(x - 1.7, y + 1.7, x - radius, y);
      brush.quadraticCurveTo(x - 1.7, y - 1.7, x, y - radius);
      brush.closePath();
      brush.stroke();
      brush.fill();
      brush.restore();
    }

    function strokes(x, y, sign, alpha, radius, color) {
      brush.save();
      brush.translate(x, y);
      brush.scale(sign, 1);
      brush.globalAlpha = alpha;
      brush.lineCap = "round";
      brush.strokeStyle = color;
      brush.lineWidth = 3;
      brush.beginPath();
      brush.moveTo(0, 0);
      brush.quadraticCurveTo(radius * 0.42, -radius * 0.16, radius, -radius * 0.5);
      brush.moveTo(0.5, 9);
      brush.quadraticCurveTo(radius * 0.64, 12, radius + 3, 10);
      brush.stroke();
      brush.restore();
    }

    function steam(time) {
      for (let wave = 0; wave < 2; wave++) {
        const progress = (time + wave * 0.45) % 1;
        const x = 177 + wave * 10 - 11 * progress;
        const y = 197 - 31 * progress;
        brush.save();
        brush.globalAlpha = Math.sin(progress * Math.PI) * 0.72;
        brush.strokeStyle = "#fff8eb";
        brush.shadowColor = "#a79680";
        brush.shadowBlur = 2;
        brush.lineCap = "round";
        brush.lineWidth = 2.5;
        brush.beginPath();
        brush.moveTo(x, y);
        brush.bezierCurveTo(x - 9, y - 7, x + 8, y - 10, x, y - 18);
        brush.stroke();
        brush.restore();
      }
    }

    for (let index = 0; index < frames; index++) {
      const time = index / frames;
      const t = time * cycle;
      const rise = (1 - Math.cos(t)) / 2;
      const bounce = Math.abs(Math.sin(t));
      let y = 0;
      let tilt = 0;
      switch (key) {
        case "01-morning": tilt = -0.038 * Math.sin(t); break;
        case "02-thanks": tilt = 0.092 * rise; break;
        case "03-what": tilt = -0.1 * Math.pow(rise, 2); y = -9 * Math.pow(rise, 2); break;
        case "04-earmuffs": tilt = 0.082 * Math.sin(t * 2) * (0.45 + 0.55 * rise); break;
        case "05-laugh": tilt = -0.064 * Math.sin(t * 2); y = -11 * bounce * bounce; break;
        case "06-dinner": tilt = 0.06 * rise; break;
      }

      brush.clearRect(0, 0, size, size);
      brush.save();
      brush.translate(size / 2, 305 + y);
      brush.rotate(tilt);
      brush.drawImage(sprite, 0, 0, size, captionTop, -size / 2, -305, size, captionTop);
      brush.restore();

      if (key === "01-morning") {
        steam(time);
        strokes(303, 145 - 2 * rise, 1, 0.22 + 0.63 * rise, 14, "#638daf");
      } else if (key === "02-thanks") {
        for (let index = 0; index < 2; index++) {
          const lift = (time + index * 0.42) % 1;
          heart(index ? 304 + 11 * lift : 69 - 13 * lift,
            147 - 43 * lift - index * 22, 7 + 6 * lift, Math.sin(lift * Math.PI) * 0.96);
        }
      } else if (key === "03-what") {
        strokes(292 + 7 * rise, 86 - 8 * rise, 1, Math.pow(rise, 0.7), 17, "#688099");
        strokes(81 - 9 * rise, 72 - 5 * rise, -1, rise * 0.75, 11, "#bc905c");
      } else if (key === "04-earmuffs") {
        strokes(300 + 8 * bounce, 131, 1, bounce * 0.86, 13, "#7283a2");
        strokes(83 - 7 * bounce, 131, -1, bounce * 0.86, 13, "#7283a2");
      } else if (key === "05-laugh") {
        strokes(292 + 5 * bounce, 101 - 9 * bounce, 1, 0.8 * bounce, 11, "#be8675");
        strokes(77 - 5 * bounce, 90 - 9 * bounce, -1, 0.8 * bounce, 11, "#be8675");
      } else if (key === "06-dinner") {
        spark(292, 129 - 8 * rise, 3 + 9 * rise, 0.87 * rise);
        spark(306, 145 - 7 * bounce, 3 + 5 * bounce, 0.85 * bounce);
      }

      brush.drawImage(sprite, 0, captionTop, size, size - captionTop, 0, captionTop, size, size - captionTop);
      output.push(canvas.toDataURL("image/png").split(",")[1]);
    }
    return output;
  }, { source, key: sticker.key, frames: frameDelays.length });
  return result.map(image => Buffer.from(image, "base64"));
}

module.exports = { animateCutout, frameDelays };
