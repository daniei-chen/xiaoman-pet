# 小满

小满是一只戴着蓝色耳罩的冬日小熊。这里有 Codex 桌宠、两套表情包，以及 Windows 上的视线跟随工具。

![小满说早呀](honey-bear/xiaoman-stickers-vol2/stickers/01-早呀.gif)

| 成品 | 内容 |
| --- | --- |
| [小满桌宠](小满成品/桌宠/小满桌宠.zip) | 冬日小熊安装包 |
| [小满的冬日表情](小满成品/表情包/小满冬日表情.zip) | 6 张 PNG、2 张 GIF |
| [小满今天也很忙](小满成品/表情包/小满今天也很忙（10张GIF）.zip) | 10 张透明底 GIF |

下载项目后，在浏览器打开 `小满成品/打开预览.html`，可以查看桌宠和两套表情。

## 安装桌宠

解压桌宠安装包，把包含 `pet.json` 和 `spritesheet.webp` 的 `xiaoman` 文件夹放到 Codex 用户目录的 `pets` 文件夹中。默认位置为 `~/.codex/pets`，设置了 `CODEX_HOME` 时使用该目录下的 `pets`。随后在 Codex 的宠物列表里选择「小满」。

## Windows 视线跟随

在仓库根目录运行以下 PowerShell 命令，使用 Windows 的 .NET Framework 编译工具生成 `HoneyBearFollower.exe`。

```powershell
.\honey-bear\desktop-follow\build-follow.ps1
```

显示小满桌宠后，双击 `honey-bear/desktop-follow/HoneyBearFollower.exe`。把鼠标移到桌宠附近，小满会朝鼠标看。[视线跟随使用说明](honey-bear/desktop-follow/使用说明.md)

## 重新生成表情包

在仓库根目录使用 Node.js 安装生成脚本的依赖，再执行两套表情的构建。

```sh
npm install --no-save --no-package-lock sharp@0.35.6 jszip@3.10.1 playwright@1.62.1
npx playwright install chromium
node honey-bear/xiaoman-stickers/build.cjs
node honey-bear/xiaoman-stickers/build.cjs --pack=honey-bear/xiaoman-stickers-vol2
```

生成的表情、ZIP 和 `preview.html` 位于各自的表情包项目目录中。
