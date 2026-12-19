# OmniCopy

[中文](README.md) · [Try the interactive demo](https://foamfish01.github.io/OmniCopy/) · [Download v0.2.0](https://github.com/Foamfish01/OmniCopy/releases/tag/v0.2.0) · [MIT](LICENSE)

Drag a rectangle around a set of listings. Take the screenshot into a chat, paste a table into a spreadsheet, or save the individual images. OmniCopy processes the selection locally. The current interface is in Simplified Chinese.

[![One real selection with screenshot, table, images, links and text views](docs/art/demo.gif)](https://foamfish01.github.io/OmniCopy/art/demo.mp4)

## Getting started

- **Browser only**. Unzip [OmniCopy-Extension.zip](https://github.com/Foamfish01/OmniCopy/releases/download/v0.2.0/OmniCopy-Extension.zip) to a permanent directory.
- **Windows 10/11 x64**. Extract [OmniCopy-Windows.zip](https://github.com/Foamfish01/OmniCopy/releases/download/v0.2.0/OmniCopy-Windows.zip) and run `OmniCopy.exe`. This includes the extension. Choose **浏览器扩展** and then **安装助手** to install for the current user, then **复制扩展路径** to copy the extension folder path. No administrator rights or startup service are required.

1. Open `chrome://extensions/` or `edge://extensions/`, enable Developer mode and choose Load unpacked. Select the directory containing `manifest.json`.
2. Visit the [demo](https://foamfish01.github.io/OmniCopy/#demo) or another ordinary HTTPS page. Press **Alt + Shift + X** or click the extension icon. Drag to select an area and release to preview.
3. Switch between screenshot, table, images, links and text. Edit cells and choose columns, copy the results or save PNG, XLSX, CSV, ZIP, Markdown and plain text. Press Esc to leave.

This public beta is distributed as an unpacked extension and an unsigned Windows executable. Compare the SHA-256 digest with [the published checksums](https://github.com/Foamfish01/OmniCopy/releases/download/v0.2.0/SHA256SUMS.txt). The desktop executable requires .NET Framework 4.8.

## Windows features

**Smart Paste**. With the companion installed, press Ctrl while releasing the mouse or click **智能粘贴**. After the confirmation, switch windows and allow a moment before pressing Ctrl + V. The helper changes the clipboard format based on the foreground application.

| Target | Clipboard format |
| --- | --- |
| Excel or WPS Spreadsheets | Tab-separated cells |
| File Explorer folder | PNG file list, falling back to the selection screenshot |
| Notepad, Word or VS Code | Plain text |
| Other applications | Bitmap screenshot |

Smart Paste replaces your clipboard. A new copy, a double-click on the tray icon, browser disconnection or a ten-minute timeout ends the session. Paste support depends on how each application handles the clipboard. Browser-based spreadsheets should use the panel's direct table copy.

**Desktop capture**. Run the EXE and click **开始框选**. No installation is required for this mode. Enable the optional **Ctrl + Alt + X** shortcut while the launcher is open. Click a preview to inspect the original pixels. Save PNG with Ctrl + S, copy a screenshot with Ctrl + Shift + C, or copy edited text and aligned tables with Ctrl + Enter. Text and tables can also be exported as TXT and CSV. Recognition uses the Windows OCR language components. Check prices, columns and multilingual text before sharing.

## Local data and limitations

- The extension requests temporary access to the active tab. It takes a visible-tab screenshot, crops it locally and examines visible page elements. No account, telemetry or capture upload is required.
- Smart Paste stores PNG files under `%LocalAppData%\OmniCopy\Cache`. A subsequent session attempts to remove files older than 24 hours. System clipboard tools can keep separate copies.
- Desktop capture freezes the desktop in memory on demand and retains the selected region for preview. Desktop mode has no access to a browser's underlying link or image data.
- Protected pages, nested frames, complex tables and dynamically rendered content have limitations. Cross-origin images can fall back to a screen crop. Images are limited to 36 candidates per selection and may be downscaled.
- To update, end active sessions, run the new helper and choose **更新 / 修复**, or replace the standalone extension files. Reload the extension. To uninstall, use **卸载助手** in the downloaded program, remove the browser extension, then delete the remaining extension directory if desired.

## Development

The code is MIT licensed. [MiSans Medium by Xiaomi](https://hyperos.mi.com/font/zh/download/) is covered by its own terms. Review them before preparing the embedded resources. The script below downloads the official package and verifies the TTF and WOFF2. Alternatively, run `./tools/fonts.ps1 -Source "path/to/MiSans"` on a local distribution containing both folders. No system-wide font installation is needed.

Load the source `extension/` folder directly. For Windows packaging and tests, use PowerShell 7, .NET Framework 4.8 and Node.js.

```powershell
./tools/fonts.ps1 -Download
npm ci --ignore-scripts
npx --no-install playwright-core install chromium --no-shell
./tools/package.ps1
npm test
```

See [the workflow](.github/workflows/checks.yml) for the disposable Windows integration tests. The automated browser test uses an ephemeral Chromium profile and a temporary permission grant in the test copy. The public extension ships without persistent host permissions.
