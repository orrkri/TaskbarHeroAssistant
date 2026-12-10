# 可选分析组件

基础挂机不依赖 Go、Python、BepInEx 或游戏端插件。

## 本机存档分析

运行包用户执行 `./scripts/install-analysis.ps1`；源码用户运行 `./build.ps1 -WithAnalytics`，会下载并验证 TBH-Optimizer v1.1.4 官方 `optimizer.exe`，放到 `build/app/integrations/TBH-Optimizer-core/bin`。分析还需本机导入的 `assets/analytics-current.json`。不会自动启动该工具的 HTTP 服务。公开 ZIP 不附带这个上游 EXE；其中包含的游戏素材与网页内容依照上游项目声明。

此前手动配置过分析口令的用户使用本仓库 `integrations/TBH-Optimizer-core` 的独立 CLI。该可选模块需符合其 `go.mod` 的 Go 版本；在该目录执行 `go build -trimpath -o ../../build/app/integrations/TBH-Optimizer-core/bin/tbh-core.exe ./cmd/core`。本次准备未重新安装 Go 或重跑该可选模块的全套测试；源文件和依赖锁保留，不能将主程序测试结果扩大为它的验证结果。

## 实时 DPS

源码在 `integrations/WarmBedBridge/DamageSnapshot.cs`。它依赖用户自行安装的 [WarmBed v0.9.24](https://github.com/WarmBed/TBH-DPS-dashboard/releases/tag/v0.9.24) 与 BepInEx 6 IL2CPP 互操作组件。

游戏保存退出后，按上游说明准备插件。使用 PowerShell 7：

```powershell
pwsh -File .\integrations\WarmBedBridge\build.ps1 -GameDir 'D:\游戏目录' -OutputPath '.\build\TbhHelper.DamageSnapshot.dll'
```

脚本只编译，不安装。安装时备份并复制到游戏 `BepInEx/plugins`；正常重启游戏后生效。卸载只移出本次安装的桥接 DLL，保留其他插件和配置。

桥接写入游戏目录 `BepInEx/config/tbh-helper-live.tsv`，助手从本机读取；WarmBed 已结算战报仍可单独导入。该可选游戏端组件本次未重新实机部署验证。
