# 贡献指南

欢迎带一个具体场景来。最有价值的报告通常能说明框了哪几项、想把结果用在哪里，以及实际结果和预期差在哪儿。

## 提交问题

请先检查[已有反馈](https://github.com/Foamfish01/OmniCopy/issues)。写明版本、操作系统、浏览器和最少复现步骤，优先使用[海报练习区](https://foamfish01.github.io/OmniCopy/#demo)、[工作台样图](https://foamfish01.github.io/OmniCopy/studio.html#sample)或虚构数据。

| 现象 | 能帮助复现的信息 |
| --- | --- |
| 桌面框选偏移、卡顿或文字不清 | 显示器排列、各屏缩放比例、选区像素尺寸、松开鼠标时的按键 |
| 图片或 PDF 识别有误 | OCR 语言、文件格式、出错页码、文字字号、列对齐方式和预期的几行数据 |
| 收集夹合并结果有误 | 两组最小输入行、表头选项、是否去重、期望的列顺序 |
| 网页长图重复或断开 | 页面缩放、滚动位置、是否有固定栏或内嵌滚动区，可复现的公开页面 |
| 工作台拼图或遮挡错位 | 图片尺寸、排列方向、裁边值、预览和导出 PNG 的差异 |

请勿提交私密页面、带身份参数的网址、真实票据、剪贴板记录或用户目录内容。涉及敏感信息暴露的问题，请使用仓库的私密安全报告入口。

## 本地构建

构建测试程序后，可运行 `./dist/NativeTests.exe --bench` 比较框选重绘速度。在同一台机器上用 3840 × 2160 的离屏位图预热 40 帧，记录后续 300 帧的中位数和 P95。它不读取桌面，测量范围不含物理输入和屏幕呈现。

从 `main` 创建分支。完整打包使用 Windows 10/11 x64、.NET Framework 4.8、PowerShell 7 和 Node.js。浏览器端使用原生 JavaScript，Node.js 和 Playwright 仅供开发验证。

代码采用 MIT 协议，界面字体 [MiSans Medium](https://hyperos.mi.com/font/zh/download/) 另适用小米字体许可。请先阅读许可。以下脚本从小米官网下载字包并校验 TTF 和 WOFF2。已有解压包时，用 `./tools/fonts.ps1 -Source "path/to/MiSans"` 替代第一行，指向同时包含 `ttf` 和 `woff2` 的目录。无需安装系统字体，请勿提交下载的字体。

```powershell
./tools/fonts.ps1 -Download
npm ci --ignore-scripts
npx --no-install playwright-core install chromium --no-shell
./tools/package.ps1
npm test
```

- 在 Chrome 或 Edge 中加载已解压的 `extension/`。修改后到扩展管理页重新加载。
- `npm run build:site` 生成 `.temp/site/`。预览时以这个目录为站点根目录，构建脚本会补齐共享图标、字体和导出模块。
- `./tools/build.ps1 -Test` 编译并运行 Windows 原生测试。`./tools/package.ps1` 同时执行原生测试、核对内嵌资源并在 `dist/` 生成两个 ZIP 和校验文件。

## 针对改动运行测试

| 范围 | 命令和样例 |
| --- | --- |
| 网页提取、跨页收集、滚动截图 | `npm run test:browser` · [tests/browser.cjs](tests/browser.cjs) |
| 官网入口和交互示例 | `npm run test:site` · [tests/site.cjs](tests/site.cjs) |
| 工作台拼图、遮挡与像素校验 | `npm run test:studio` · [tests/studio.cjs](tests/studio.cjs) |
| 桌面操作、标注、页序与工作簿 | `./tools/build.ps1 -Test` · [NativeTests](tests/NativeTests.cs)、[FlowTests](tests/FlowTests.cs)、[BatchTests](tests/BatchTests.cs) |

`npm test` 顺序运行通信、扩展、官网和工作台测试。Windows 以外可单独运行浏览器相关命令。已有兼容 Chromium 时，可将 `OMNI_CHROMIUM` 设为可执行文件的完整路径。官网和工作台默认检查本地构建，`OMNI_SITE` 可指定以斜杠结尾的测试站点地址。请只使用合成数据。

原生测试可通过 `OMNICOPY_TEST_OCR=yes` 启用实际 OCR 检查，需安装相应的 Windows 中文 OCR 组件。`OMNICOPY_TEST_RENDER=yes` 启用界面渲染检查。请在报告里区分通过的测试与跳过的测试。

浏览器测试使用临时配置，测试站点权限仅加入测试副本。本机没有隔离窗口站时，原生测试跳过系统剪贴板读写。[自动验证](.github/workflows/checks.yml) 在一次性 Windows 运行器检查安装注册、卸载、真实剪贴板和助手连接。请勿在日常环境设置托管运行器或一次性剪贴板标志。

## 提交修改

1. 用最小样例覆盖正常结果和边界。网页提取请同时检查应选与不应选的内容。涉及拼图或遮挡时请检查导出像素。查找遮挡请加入虚构的命中词、相近但不匹配的词和整批撤销样例。涉及表格时请检查实际工作簿。
2. 新增打包资源时，同步检查[编译脚本](tools/build.ps1)、[打包脚本](tools/package.ps1)和内嵌资源测试。独立扩展与 Windows 内置副本应保持一致。
3. 保留本机处理的默认行为。新增权限、网络请求、持久存储或全局快捷键时，说明触发方式、生命周期和关闭方法，并同步更新[隐私说明](docs/privacy.html)。
4. 在拉取请求里说明场景、变更、验证平台和仍有限制的情况。界面变化请附不含私人数据的截图。
