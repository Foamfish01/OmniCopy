# OmniCopy · 万能框选

框一次网页，同时提取截图、表格、图片、链接和文字。在 Chrome 或 Edge 本地运行。Windows 助手可以根据正在使用的应用切换粘贴格式。

**测试版正在验证中。** [扩展使用指南](extension/help.html) · [MIT](LICENSE)

## 从源码使用

1. 下载仓库，在 Chrome 或 Edge 的扩展管理页开启开发人员模式，加载解压缩的 `extension` 目录。
2. 打开普通网页，点扩展图标或按 Alt+Shift+X，拖动框选内容。预览后直接复制或保存。
3. 可选 Windows 助手。在 PowerShell 中运行 `./tools/build.ps1 -Test`，再运行 `dist/OmniCopy.exe`，点击安装。无需管理员权限。

The extension runs on demand and does not send captures to any server. The optional Windows helper uses native messaging and writes temporary PNGs under the current user's local app data. Only activate smart paste when you want to replace your clipboard. Card parsing is heuristic and may miss fields or include nearby content.
