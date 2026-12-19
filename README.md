<p align="center"><img src="extension/icons/128.png" width="76" height="76" alt=""></p>

<h1 align="center">OmniCopy · 万能框选</h1>

<p align="center"><strong>网页框一次，粘贴随你选。</strong><br>
截图发给朋友，表格贴进 Excel，三张图片单独放进文件夹。</p>

<p align="center">
<a href="https://foamfish01.github.io/OmniCopy/">官网和在线练习</a> ·
<a href="https://github.com/Foamfish01/OmniCopy/releases/tag/v0.2.0">下载公开测试版</a> ·
<a href="README.en.md">English</a> ·
<a href="https://github.com/Foamfish01/OmniCopy/actions/workflows/checks.yml"><img src="https://github.com/Foamfish01/OmniCopy/actions/workflows/checks.yml/badge.svg" alt="Verify"></a>
</p>

[![实际扩展操作。框选三张海报后，依次查看截图、编辑表格列、查看独立图片、链接和文字](docs/art/demo.gif)](https://foamfish01.github.io/OmniCopy/art/demo.mp4)

试试把商店里的三张海报放进一张采购表。框住它们，OmniCopy 会寻找标题、价格、商品链接和图片地址。删掉不需要的列，改好识别错的价格，直接粘贴或保存为 XLSX。切到「图片」还能把三张海报分别保存下来。

## 从哪里开始

| 你想做什么 | 下载和使用 |
| --- | --- |
| 从 PDF、图片、聊天窗口里提取文字或简单表格 | [Windows 版](https://github.com/Foamfish01/OmniCopy/releases/download/v0.2.0/OmniCopy-Windows.zip) 解压运行，点「开始框选」。桌面框选免安装 |
| 只需网页截图、取图、导表或复制链接 | [独立扩展](https://github.com/Foamfish01/OmniCopy/releases/download/v0.2.0/OmniCopy-Extension.zip) 解压到一个长期保留的目录 |
| 框一次网页，在不同软件里按 Ctrl + V 自动换格式 | 下载 Windows 版，安装助手并加载内置扩展，无需重复下载 |

**v0.2.0 是公开测试版。** 请从 [GitHub Releases](https://github.com/Foamfish01/OmniCopy/releases/tag/v0.2.0) 获取文件，核对 [SHA256SUMS.txt](https://github.com/Foamfish01/OmniCopy/releases/download/v0.2.0/SHA256SUMS.txt)。Windows 程序尚未代码签名，扩展尚未上架商店。

### 在 Chrome 或 Edge 中加载

1. 使用 Windows 版时，解压并运行 `OmniCopy.exe`，进入「浏览器扩展」，点击「安装助手」。在助手中可以复制扩展路径。独立扩展用户直接使用解压后的 `extension` 文件夹。
2. 在 Chrome 地址栏输入 `chrome://extensions/`，或在 Edge 输入 `edge://extensions/`。开启开发人员模式，点「加载已解压的扩展」，选中含 `manifest.json` 的文件夹。
3. 打开 [海报练习区](https://foamfish01.github.io/OmniCopy/#demo)，按 **Alt + Shift + X** 或点扩展图标，框住三张海报。放开鼠标后切换结果，按 Esc 退出。网站上的点选示例也可独立体验，无需安装。

<details>
<summary>查看 Windows 助手界面和连接排查</summary>

![Windows 桌面框选主界面](docs/art/setup.png)

Windows 版面向 Windows 10/11 x64 和 .NET Framework 4.8。助手只注册在当前用户下，不添加开机启动项。扩展目录默认为 `%LocalAppData%\OmniCopy\extension`。加载后打开扩展选项，点击「测试连接」。可核对扩展 ID `hhjeheiehpnodliafmmfbofncibgbmgc`。连接异常时，退出托盘中的智能粘贴，再点「更新 / 修复」并在浏览器重新加载扩展。快捷键被占用时可从扩展管理页修改。

</details>

## 一个选区的五种用途

| 结果 | 可做的操作 |
| --- | --- |
| 截图 | 查看实际大小、复制或保存 PNG，还能调用 Windows 本机文字识别 |
| 表格 | 优先读取网页单元格，或推断图文卡片的字段。编辑单元格、勾选列、复制、导出 XLSX 或 CSV |
| 图片 | 去重，单张复制或保存，多张选取打包为 ZIP。受跨域限制时标记「屏幕裁图」 |
| 链接 | 查看标题和网址，复制为网址列表或 Markdown，保存 MD |
| 文字 | 在面板中修订内容，复制或保存 TXT |

### Windows 智能粘贴

预览中点「智能粘贴」，或在框选结束时**按住 Ctrl 松开鼠标**。看到就绪提示后切到目标应用，稍候按 **Ctrl + V**。一次会话可以多次切换窗口。

| 当前窗口 | 助手准备的剪贴板内容 |
| --- | --- |
| Excel、WPS 表格 | 用制表符和换行分隔的单元格 |
| 资源管理器文件夹、桌面 | 独立 PNG 文件。无可提取图片时提供整张选区截图 |
| 记事本、VS Code、Word 等 | 纯文字 |
| 其他应用，包括聊天窗口 | 位图截图 |

助手按前台进程名和窗口类别判断格式，不会代按粘贴键。应用版本、剪贴板管理器和目标窗口类型可能影响结果。网页里的在线表格请直接点「复制表格」。会话会替换当前剪贴板，在再次复制、双击托盘图标、浏览器断开或 10 分钟到期时结束。

### Windows 桌面框选

单击预览可查看原始像素，按 Esc 返回。编辑后的结果可另存为 CSV 或 TXT。按 `Ctrl + S` 保存截图，`Ctrl + Shift + C` 复制截图，`Ctrl + Enter` 复制当前文字或表格。

在助手窗口点「开始框选」。也可勾选 **Ctrl + Alt + X**，保留或最小化该窗口。快捷键随窗口关闭而释放。桌面模式支持截图和本机文字识别，简单表格可逐格修订后复制。桌面截图没有网页元素信息，无法恢复原始超链接或独立图片源。

![合成的三行三列样例通过 Windows OCR 恢复为可编辑单元格](docs/art/desktop.png)

## 隐私和边界

- 扩展仅在主动触发时访问当前标签页，无常驻全站访问权限。选区在本机处理，无账号、遥测或上传服务。详见 [隐私说明](https://foamfish01.github.io/OmniCopy/privacy.html)。
- 智能粘贴会把图片暂存到 `%LocalAppData%\OmniCopy\Cache`。后续启用智能粘贴时尝试清理超过 24 小时的缓存。助手为自动切换的内容设置 Windows 历史排除标记，其他剪贴板工具仍可能留存副本。
- 扩展只处理普通网页的当前可见区域，部分内嵌内容、浏览器内置页面和受保护窗口有限制。推荐使用 HTTPS。图片最多取前 36 个候选并去重，按像素预算缩放，统一输出 PNG。
- 卡片字段和 OCR 表格由规则推断。复杂版式、合并单元格、混排文字和小字号可能漏项或错位。OCR 依赖对应的 Windows 语言组件。分享前请校对文字、价格及链接参数。
- 更新时退出智能粘贴，运行新版，进入「浏览器扩展」点「更新 / 修复」，独立扩展用户替换文件即可。两种方式都需在浏览器重新加载扩展。卸载时运行解压包里的程序，进入「浏览器扩展」点「卸载助手」，在浏览器移除扩展，再按需删除安装目录。

## 开发和验证

界面使用小米 [MiSans Medium](https://hyperos.mi.com/font/zh/download/)，字体仍适用小米的字体许可，项目的 MIT 协议仅适用于代码。请先阅读授权条款。`./tools/fonts.ps1 -Download` 从小米官网下载字包，校验 TTF 和 WOFF2。已有官方解压包时，可改用 `./tools/fonts.ps1 -Source "path/to/MiSans"` 指向同时包含 `ttf` 和 `woff2` 的目录。构建过程无需向系统安装字体。

浏览器扩展是原生 JavaScript，准备好字体后直接加载 `extension/` 即可。运行时不需要 Node、Python 或云端密钥。Windows 程序由系统 .NET Framework 编译器构建。开发验证使用 PowerShell 7、Node.js 和 Playwright。

```powershell
./tools/fonts.ps1 -Download
npm ci --ignore-scripts
npx --no-install playwright-core install chromium --no-shell
./tools/package.ps1
npm test
```

- [extension/engine.js](extension/engine.js) 负责可见内容与表格推断，[capture.js](extension/capture.js) 负责框选、预览和编辑，[worker.js](extension/worker.js) 负责当前标签页截图和本机通信。
- [native/Session.cs](native/Session.cs) 维护剪贴板会话，[Desktop.cs](native/Desktop.cs) 实现独立桌面选区，[Recognition.cs](native/Recognition.cs) 与 [OcrLayout.cs](native/OcrLayout.cs) 处理 Windows OCR。
- [tools/package.ps1](tools/package.ps1) 编译、运行原生测试、比较内嵌扩展资源、按文件清单打包并校验。产物位于 `dist/`。
- [自动验证](.github/workflows/checks.yml) 在一次性 Windows 环境测试注册、卸载、剪贴板及扩展到助手的连接。本地测试不会向日常剪贴板写入测试数据。自动化使用临时 Chromium 配置，仅向测试副本添加页面权限以模拟工具栏授权。测试未覆盖所有实际聊天和办公客户端。

欢迎提交 [问题和建议](https://github.com/Foamfish01/OmniCopy/issues) 或阅读 [贡献指南](CONTRIBUTING.md)。请用公开网页或虚构数据复现，避免暴露私人内容。

[MIT License](LICENSE) · Foamfish01
