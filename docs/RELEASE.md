# 发布步骤

1. 确认 `LICENSE` 署名、版本与 `CHANGELOG.md`。运行完整构建及与变更相关的测试。
2. 运行 `./scripts/package.ps1`。脚本按白名单生成源码 ZIP 与不含游戏素材的 Windows ZIP，并输出 SHA-256。它不提交 Git、不推送、不创建远程仓库。
3. 在另一个目录解压源码 ZIP，重新执行 `./build.ps1` 与 `./test.ps1`，确认没有读取原工程或旧 EXE。
4. 查看 ZIP 清单与 `git diff`。仅上传 `dist/TaskbarHeroAssistant-source-0.1.0-rc1.zip` 和 `dist/TaskbarHeroAssistant-windows-x64-0.1.0-rc1.zip` 等公开产物。**不要上传本机素材包、local-assets、.cache、build 或整个 Downloads。**
5. 发布说明保留素材依赖、游戏版本与未验证场景。GitHub Actions 目前只验证托管构建与基础测试，首次远程运行结果需要发布后观察。

正式稳定版仍需完成真实幕首领开箱、三仓入库、当前显示器连接下物理关屏及持续挂机验证。源码准备不会自动替换正在运行的助手。
