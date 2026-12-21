<div align="center">
  <img src="honey-bear/Pets/winter/preview.gif" width="168" alt="戴着蓝色耳罩和围巾的小满桌宠">
  <h1>小满</h1>
  <p>戴着蓝色耳罩的 Codex 冬日小熊</p>
  <p>
    <strong><a href="https://github.com/daniei-chen/xiaoman-pet/releases/latest/download/xiaoman-pet.zip">下载桌宠</a></strong>
    &nbsp;·&nbsp;
    <a href="#表情包">表情包</a>
    &nbsp;·&nbsp;
    <a href="#安装桌宠">安装方法</a>
  </p>
</div>

## 表情包

<p align="center">
  <img src="honey-bear/xiaoman-stickers/stickers/07-嗨.gif" width="148" alt="小满挥爪打招呼">
  <img src="honey-bear/xiaoman-stickers-vol2/stickers/02-谢谢你.gif" width="148" alt="小满捧着爱心说谢谢你">
  <img src="honey-bear/xiaoman-stickers-vol2/stickers/05-哈哈哈.gif" width="148" alt="小满哈哈大笑">
</p>

| 合集 | 内容 | 下载 |
| --- | --- | --- |
| 小满的冬日表情 | 8 张，含 6 张 PNG 和 2 张 GIF | [下载冬日表情 ZIP](https://github.com/daniei-chen/xiaoman-pet/releases/latest/download/xiaoman-winter-stickers.zip) |
| 小满今天也很忙 | 10 张透明底 GIF | [下载全动图 ZIP](https://github.com/daniei-chen/xiaoman-pet/releases/latest/download/xiaoman-10-gifs.zip) |

<details>
<summary>查看全部 18 张表情</summary>

![小满的冬日表情，8 张](honey-bear/xiaoman-stickers/preview.png)

![小满今天也很忙，10 张动图的预览](honey-bear/xiaoman-stickers-vol2/preview.png)

</details>

## 安装桌宠

1. 解压桌宠安装包，找到包含 `pet.json` 和 `spritesheet.webp` 的 `xiaoman` 文件夹。
2. 把整个文件夹放进 Codex 的 `pets` 目录。默认位置是 `~/.codex/pets`，设置了 `CODEX_HOME` 时使用该目录下的 `pets`。
3. 在 Codex 的宠物列表里选择「小满」。

## Windows 视线跟随

鼠标在小满附近移动时，它会站在原地朝鼠标看。

<details>
<summary>编译和运行视线跟随工具</summary>

在仓库根目录运行以下 PowerShell 命令，使用 Windows 的 .NET Framework 编译工具生成 `HoneyBearFollower.exe`。

```powershell
.\honey-bear\desktop-follow\build-follow.ps1
```

显示小满桌宠后，双击 `honey-bear/desktop-follow/HoneyBearFollower.exe`。[视线跟随使用说明](honey-bear/desktop-follow/使用说明.md)

</details>

<details>
<summary>本地预览和重新生成表情包</summary>

下载整个项目后，在浏览器打开 `小满成品/打开预览.html`，可以试玩桌宠的视线跟随，也可以逐张查看和下载表情。

在仓库根目录使用 Node.js 安装生成脚本的依赖，再执行两套表情的构建。

```sh
npm install --no-save --no-package-lock sharp@0.35.6 jszip@3.10.1 playwright@1.62.1
npx playwright install chromium
node honey-bear/xiaoman-stickers/build.cjs
node honey-bear/xiaoman-stickers/build.cjs --pack=honey-bear/xiaoman-stickers-vol2
```

生成的表情、ZIP 和 `preview.html` 位于各自的表情包项目目录中。

</details>
