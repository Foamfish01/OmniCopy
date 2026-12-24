<p align="center"><img src="extension/icons/128.png" width="76" height="76" alt=""></p>

<h1 align="center">OmniCopy · 万能框选</h1>

<p align="center"><strong>把几页商品汇成一张表，把一摞扫描件整理成 Excel。</strong><br>
框选网页或桌面，提取需要的图片、文字和表格。全程在本机处理。</p>

<p align="center">
<a href="https://foamfish01.github.io/OmniCopy/studio.html">打开截图工作台</a> ·
<a href="https://foamfish01.github.io/OmniCopy/#demo">网页练习区</a> ·
<a href="https://github.com/Foamfish01/OmniCopy/releases/tag/v0.3.0">下载 v0.3.0</a> ·
<a href="README.en.md">English</a> ·
<a href="https://github.com/Foamfish01/OmniCopy/actions/workflows/checks.yml"><img src="https://github.com/Foamfish01/OmniCopy/actions/workflows/checks.yml/badge.svg" alt="Verify"></a>
</p>

[![实际扩展操作。框选三张海报后查看截图、编辑表格列、提取独立图片、链接和文字](docs/art/demo.gif)](https://foamfish01.github.io/OmniCopy/art/demo.mp4)

## 选一个入口

| 要做的事 | 从这里开始 |
| --- | --- |
| 拼接聊天截图、遮住姓名再分享 | [截图工作台](https://foamfish01.github.io/OmniCopy/studio.html) 打开即用，也可以[先试三张样图](https://foamfish01.github.io/OmniCopy/studio.html#sample) |
| 从网页取图、跨页汇总表格、向下截长图 | [Chrome / Edge 独立扩展](https://github.com/Foamfish01/OmniCopy/releases/download/v0.3.0/OmniCopy-Extension.zip) |
| 桌面截图、贴图、标注、批量识别图片和 PDF | [Windows 版](https://github.com/Foamfish01/OmniCopy/releases/download/v0.3.0/OmniCopy-Windows.zip) 解压运行 `OmniCopy.exe`，已内置扩展 |

**v0.3.0 公开测试版**的桌面程序需要 Windows 10/11 x64 和 .NET Framework 4.8。程序尚未签名，扩展尚未上架商店。请核对 [SHA256SUMS.txt](https://github.com/Foamfish01/OmniCopy/releases/download/v0.3.0/SHA256SUMS.txt)。[查看更新记录](CHANGELOG.md)

## 在网页上收集资料

1. 解压独立扩展到长期保留的位置。需要网页 OCR 或智能粘贴时，可直接使用 Windows 包，打开「浏览器扩展」→「安装助手」→「复制扩展路径」。
2. 打开 `chrome://extensions/` 或 `edge://extensions/`，启用开发人员模式，点「加载已解压的扩展」，选中包含 `manifest.json` 的 `extension` 文件夹。已加载独立扩展就无需重复加载。
3. 在[练习区](https://foamfish01.github.io/OmniCopy/#demo)按 **Alt + Shift + X** 或点扩展图标，框住三张海报。切到「表格」，勾选要保留的列，点单元格校对价格。也可以切到「图片」打包下载，或复制文字、网址和 Markdown 链接。

### 把多个页面合成一张表

点「加入收集夹」，换一页继续框选。按 **Alt + Shift + C** 打开收集夹，搜索站点或内容，勾选几份表格，确认表头。即使各页的列顺序不同，也可按列名对齐。按需去重、附上来源站点，导出 XLSX 或 CSV。混选文字、截图和图片时可一次下载 ZIP。

<img src="docs/art/collection.png" width="840" alt="收集夹中选中多份表格，按列名合并并检查预览">

### 从选区上沿截到页底

先框出想要的宽度，再到「截图」点「向下截长图」。保持当前标签可见，完成后复制、保存 PNG 或加入收集夹。按 Esc 可取消，结束时会尝试回到原位置。最多 16 屏、16,000 像素高或 1,600 万像素，以先达到的限制为准。内嵌滚动区、动态列表和吸顶栏可能错位。

## 在 Windows 上截图和识别

桌面功能解压即用。点「开始框选」，或勾选 **Ctrl + Alt + X** 并保持主窗打开或最小化。关闭主窗后快捷键释放。

| 当前操作 | 快捷方式 |
| --- | --- |
| 桌面框选 | 直接松开进入识别，按住 **Ctrl** 松开复制截图，按住 **Shift** 松开置顶贴图。Esc 取消 |
| 主窗口 | **Ctrl + V** 打开剪贴板图片或已复制的文件。**Ctrl + O** 选择图片或 PDF |
| 结果预览 | 单击查看原始像素。**Ctrl + E** 裁剪与标注，**Ctrl + P** 贴图 |
| 复制和保存 | **Ctrl + Shift + C** 复制截图，**Ctrl + S** 保存 PNG，**Ctrl + Enter** 复制当前文字或表格 |
| 置顶贴图 | 拖动移位、滚轮缩放、右键调整透明度，双击或 Esc 关闭 |

在「裁剪与标注」里用实色遮挡隐私，画框、加箭头或高亮。「查找遮挡」可按姓名等关键词查找本机 OCR 结果，或自动查找手机号、邮箱和证件长号，按整词遮挡。**Ctrl + Z** 可一次撤销整批遮挡，**Ctrl + Y** 重做。识别可能漏项，请放大核对后再分享。「应用并重新识别」会更新文字和表格，请先标注，再校对。

### 批量处理发票、清单和扫描件

把 PNG、JPEG、BMP 或未加密 PDF 拖到主窗。单个文件最多 64 MB，每批最多 100 页。每张图或每页 PDF 单独识别。用 **Ctrl + F** 搜索文件名或内容，**Alt + ↑ / ↓** 调整页序。在每页选「文字」或「表格」，双击单元格修正错字。按 **Ctrl + S**「合并导出」为 XLSX、CSV 或 TXT。请核对金额和列对齐，复杂表格、混排和小字号容易误识别。需要相应语言的 Windows OCR 组件。

<img src="docs/art/batch.png" width="840" alt="Windows 批量识别界面，逐页校对表格后合并导出">

<details>
<summary>在浏览器和 Windows 之间使用智能粘贴</summary>

安装助手后，在**网页**预览中点「智能粘贴」，或按住 **Ctrl** 松开鼠标。看到就绪提示后，切到目标窗口，稍候按 **Ctrl + V**。Excel 和 WPS 表格接收制表符分隔的单元格，资源管理器和桌面接收 PNG 文件，记事本、Word、VS Code 接收纯文字，其他应用默认接收截图。网页表格请直接点「复制表格」。

助手会随前台窗口替换剪贴板，粘贴仍需手动触发。复制新内容、双击托盘图标、浏览器断开或 10 分钟到期都会结束会话。图片暂存在 `%LocalAppData%\OmniCopy\Cache`，后续使用时尝试清理超过 24 小时的缓存。其他剪贴板工具可能另存副本。

</details>

## 浏览器截图工作台

把几张截图拖进[工作台](https://foamfish01.github.io/OmniCopy/studio.html)，也可粘贴或选文件。拖动排序，选择纵向或横向拼接。自动去重叠会跳过把握不足的接缝，可逐张裁去多余边缘。拖出实色遮挡框，按原尺寸复制或下载 PNG。刷新页面会清空素材，请先导出。

## 数据、更新和卸载

- 扩展按需访问当前标签，无常驻全站权限。收集夹只在主动加入时保存所选内容和来源域名，保留在当前浏览器配置里，重启后仍在，隐身模式禁用。可删除所选或清空。请在卸载前导出重要内容。[隐私说明](https://foamfish01.github.io/OmniCopy/privacy.html)
- 浏览器内置页面、受保护窗口和内嵌内容受限。图片最多处理 36 个候选，跨域时可能改用屏幕裁图，大图可能缩小。桌面截图无法还原网页链接。分享前检查个人信息和链接参数。
- 助手仅安装到当前用户，不设开机启动。连接异常时在扩展选项中「测试连接」。更新时退出智能粘贴，用新版程序点「浏览器扩展」→「更新 / 修复」。独立扩展用户替换原目录文件。两种方式都需在浏览器重新加载。
- 移除时先点「卸载助手」，再从浏览器移除扩展，最后按需删除已解压的文件。

## 参与开发

见[构建与测试指南](CONTRIBUTING.md)和[自动验证](.github/workflows/checks.yml)。欢迎用公开样例或虚构数据[提交问题](https://github.com/Foamfish01/OmniCopy/issues)。

代码采用 [MIT](LICENSE) · Foamfish01。界面字体 [MiSans Medium](https://hyperos.mi.com/font/zh/download/) 由小米提供，另适用小米字体许可。
