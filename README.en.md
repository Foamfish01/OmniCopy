# OmniCopy

[中文](README.md) · [Screenshot studio](https://foamfish01.github.io/OmniCopy/studio.html) · [Try the demo](https://foamfish01.github.io/OmniCopy/#demo) · [Download v0.3.0](https://github.com/Foamfish01/OmniCopy/releases/tag/v0.3.0)

Drag around a few product listings, pick the columns you want, then repeat on another page. Export one spreadsheet with prices, image URLs and source sites. On Windows, you can also extract tables from screenshots and PDFs. Processing runs locally. The interface is in Simplified Chinese.

[![Switching between screenshot, table, images, links and text after one selection](docs/art/demo.gif)](https://foamfish01.github.io/OmniCopy/art/demo.mp4)

## Choose a starting point

| What you need | Where to start |
| --- | --- |
| Stitch or redact screenshots in a browser | [Open the studio](https://foamfish01.github.io/OmniCopy/studio.html) or [load sample images](https://foamfish01.github.io/OmniCopy/studio.html#sample) |
| Extract web content, collect across pages or take scrolling screenshots | [Chrome / Edge extension ZIP](https://github.com/Foamfish01/OmniCopy/releases/download/v0.3.0/OmniCopy-Extension.zip) |
| Capture the desktop, pin screenshots or process scans in batches | [Windows ZIP](https://github.com/Foamfish01/OmniCopy/releases/download/v0.3.0/OmniCopy-Windows.zip) including the extension |

The v0.3.0 public beta ships as an unpacked extension and an unsigned Windows application. Verify [the SHA-256 checksums](https://github.com/Foamfish01/OmniCopy/releases/download/v0.3.0/SHA256SUMS.txt). The Windows app requires Windows 10/11 x64 and .NET Framework 4.8.

## Collect from multiple sites in Chrome or Edge

1. Extract the standalone extension to a permanent directory. For browser OCR or Smart Paste, use the Windows package and run `OmniCopy.exe`. Choose **浏览器扩展** → **安装助手** → **复制扩展路径** to install the helper and copy the extension path.
2. Go to `chrome://extensions/` or `edge://extensions/`. Enable Developer mode and choose Load unpacked. Select the `extension` directory containing `manifest.json`. Only load one copy.
3. Open the [practice page](https://foamfish01.github.io/OmniCopy/#demo). Press **Alt + Shift + X** or click the extension icon. Select the posters. In **表格** (table), edit the prices and choose columns to keep. You can also save individual images or a ZIP, edit plain text and copy links as URLs or Markdown.
4. Click **加入收集夹** (add to collection) and repeat on other pages. Press **Alt + Shift + C** to open the collection. Search by text or site, select tables and check the header setting. Merge by column name, remove duplicate rows and optionally include source domains. Export XLSX or CSV. Mixed items can be downloaded together as a ZIP.

<img src="docs/art/collection.png" width="840" alt="Reviewing the combined table in the local collection">

**Scrolling screenshots**. Select the desired width, then choose **截图** → **向下截长图**. Capture starts at the selection's top edge and scrolls toward the end of the page. Keep the tab in view. Press Esc to cancel. The extension tries to restore your scroll position. Copy the result, save a PNG or add it to your collection. Capture stops at 16 screens, 16,000 pixels in height or 16 megapixels, whichever comes first. Sticky headers, nested scrolling areas and dynamic pages can produce gaps or duplicates.

## Capture, annotate and pin on Windows

Extract and run `OmniCopy.exe`. Desktop features work without installation. Click **开始框选** or enable **Ctrl + Alt + X** while the launcher stays open or minimized.

| Context | Action |
| --- | --- |
| Desktop selection | Release to review OCR, hold **Ctrl** on release to copy the screenshot or **Shift** to pin it. Esc cancels |
| Launcher | **Ctrl + V** opens a clipboard image or copied files. **Ctrl + O** opens images or PDFs |
| Preview | Click for original pixels. **Ctrl + E** edits the screenshot. **Ctrl + P** pins it |
| Preview output | **Ctrl + Shift + C** copies the screenshot. **Ctrl + S** saves PNG. **Ctrl + Enter** copies text or cells |
| Pinned screenshot | Drag to move, scroll to zoom, right-click for opacity and other options. Double-click or press Esc to close |

Crop, cover sensitive information with a solid block, highlight text or add arrows and boxes. Choose **查找遮挡** to search local OCR results for a name or another keyword, or detect phone numbers, email addresses and long ID numbers. Redaction covers entire matched words. **Ctrl + Z** undoes a batch in one step and **Ctrl + Y** redoes it. OCR can miss private data. Zoom in and review before sharing. **应用并重新识别** runs OCR again, so annotate before proofreading.

### Process a batch of scans

Drop PNG, JPEG, BMP or unencrypted PDF files onto the launcher. The limits are 64 MB per file and 100 pages per batch. Each image or PDF page becomes a separate entry. Search filenames or content with **Ctrl + F**, reorder pages with **Alt + ↑ / ↓**, choose **文字** (text) or **表格** (table) per page and double-click cells to fix errors. Press **Ctrl + S** for **合并导出** (combined export) and save XLSX, CSV or TXT. Install the appropriate Windows OCR language components. Check numbers, columns, small print and multilingual text before sharing.

<img src="docs/art/batch.png" width="840" alt="Proofreading a table in the Windows batch editor">

<details>
<summary>Smart Paste from the extension to Windows applications</summary>

Install the helper, then click **智能粘贴** in the web preview or hold **Ctrl** when releasing the mouse **in the browser**. After confirmation, switch windows, wait a moment and press **Ctrl + V**. Excel and WPS Spreadsheets get tab-separated cells. File Explorer and the desktop get PNG files. Notepad, Word and VS Code get plain text. Other apps default to a bitmap. Use the panel's direct table copy for web spreadsheets.

Smart Paste replaces your clipboard as you switch apps. A new copy, double-clicking the tray icon, browser disconnection or a ten-minute timeout ends the session. Images are cached in `%LocalAppData%\OmniCopy\Cache`. Later sessions attempt to clean up files older than 24 hours. Clipboard managers may keep separate copies.

</details>

## Stitch screenshots without installing anything

Drop, paste or select images in the [studio](https://foamfish01.github.io/OmniCopy/studio.html). Drag to reorder, then stack vertically or horizontally. **自动去重叠** trims matching edges and skips uncertain matches. Crop individual edges manually if needed. Use **遮挡** to cover private details with solid rectangles. Copy or save a full-resolution PNG before refreshing the page, which clears your work.

## Local data, updates and removal

- The extension requests temporary access to the active tab. Your collection stores selected content and source domains in the current browser profile until deleted. Collection is unavailable in private windows. Export anything important before uninstalling. [Privacy details](https://foamfish01.github.io/OmniCopy/privacy.html)
- Internal browser pages, protected windows and embedded frames have restrictions. Image extraction considers up to 36 candidates. Large images may be downscaled and cross-origin images may fall back to screen crops. Desktop screenshots contain no underlying link data.
- The helper installs for the current user without a startup service. Use **测试连接** in extension options to test it. To update, end Smart Paste and choose **浏览器扩展** → **更新 / 修复** in the new executable. For a standalone install, replace the extension files in place. Reload the extension in either case.
- To remove, choose **卸载助手** if installed, remove the browser extension and delete the extracted files.

## Development

See the [contribution guide](CONTRIBUTING.md) and [CI workflow](.github/workflows/checks.yml). Use public examples or synthetic data in [issue reports](https://github.com/Foamfish01/OmniCopy/issues).

Code by Foamfish01 under [MIT](LICENSE). [MiSans Medium by Xiaomi](https://hyperos.mi.com/font/zh/download/) is covered by its own font license.
