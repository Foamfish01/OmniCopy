# 贡献指南

欢迎带一个具体场景来。最有价值的报告通常能说明框了哪几项、想在哪个程序里粘贴、得到的结果与预期差在哪儿。

## 提交问题

- 请先检查 [已有反馈](https://github.com/Foamfish01/OmniCopy/issues)。
- 提供操作系统、浏览器、版本号和最少复现步骤。优先用仓库的海报示例、公开页面或一小段去除个人数据的 HTML。
- 反馈 OCR 时请说明所选语言、字号和列对齐方式。截图请使用虚构数据。不要提交私密页面、账户参数、剪贴板记录或用户目录内容。
- 如果问题涉及敏感信息暴露，请使用仓库的私密安全报告入口，避免公开敏感细节。

## 修改代码

1. 从 main 创建分支。扩展无需构建，直接加载 `extension/`，修改后在浏览器中重新加载。
2. 网页提取规则请在 [tests/browser.cjs](tests/browser.cjs) 增加最小页面样例，检查选中项和不应带入的项。不要在打包扩展中加入测试用站点授权。
3. Windows 部分以系统 .NET Framework 编译器为基准。新增扩展资源时，同时更新 [编译脚本](tools/build.ps1)、[打包脚本](tools/package.ps1) 和内嵌文件数量测试。修改 `extension/zip.js` 后请同步 `docs/zip.js`。
4. 浏览器测试使用临时配置。PowerShell 7 下运行以下命令。

```powershell
npm ci --ignore-scripts
npx --no-install playwright-core install chromium --no-shell
./tools/package.ps1
npm test
```

Windows 以外可运行 `npm run test:browser` 与 `npm run test:site`。本机没有隔离窗口站时，原生测试会跳过系统剪贴板读写。安装、注册和真实剪贴板读写由 GitHub 托管的一次性 Windows 运行器验证。请勿在日常环境中模拟托管运行器标志。

5. 在拉取请求中列明复现条件、变更、已验证的平台和仍有限制的情况。界面变化请附无私人数据的截图。

请保留本地处理的默认行为。增加权限、网络请求、缓存或全局快捷键时，请说明使用时机、生命周期和关闭方法，并一起更新隐私说明。
