# 可选分析组件

基础挂机不依赖 Go、Python、BepInEx 或游戏端插件。

## 本机存档分析

运行包用户执行 `./scripts/install-analysis.ps1`；源码用户运行 `./build.ps1 -WithAnalytics`，会下载并验证 TBH-Optimizer v1.1.4 官方 `optimizer.exe`，放到 `build/app/integrations/TBH-Optimizer-core/bin`。分析还需本机导入的 `assets/analytics-current.json`。不会自动启动该工具的 HTTP 服务。公开 ZIP 不附带这个上游 EXE；其中包含的游戏素材与网页内容依照上游项目声明。

此前手动配置过分析口令的用户使用本仓库 `integrations/TBH-Optimizer-core` 的独立 CLI。该可选模块需符合其 `go.mod` 的 Go 版本；在该目录执行 `go build -trimpath -o ../../build/app/integrations/TBH-Optimizer-core/bin/tbh-core.exe ./cmd/core`。本次准备未重新安装 Go 或重跑该可选模块的全套测试；源文件和依赖锁保留，不能将主程序测试结果扩大为它的验证结果。

## 实时 DPS

从助手侧栏打开「DPS 与升级分析」，在顶部选择「实时 · 当前战斗」。显示每位英雄本场累计伤害除以共同的战斗时长，有伤害的英雄排在前面。无需配置存档分析。无当前战斗数据时显示横线，可另选单场战报或手动记录。

桥接源码在 `integrations/WarmBedBridge`，依赖用户自行安装的 [WarmBed v0.9.24](https://github.com/WarmBed/TBH-DPS-dashboard/releases/tag/v0.9.24) 与 BepInEx 6 IL2CPP。1.1.0 桥接增加 Windows x64 游戏 1.4.2 适配，实测加载器为 6.0.0-be.785、Il2CppInterop 1.5.3。请先让加载器在当前游戏版本下生成互操作程序集，再编译。更新助手本身不会更新游戏内的 DLL。

游戏保存退出后，按上游说明准备插件。使用 PowerShell 7：

```powershell
pwsh -File .\integrations\WarmBedBridge\build.ps1 -GameDir 'D:\游戏目录' -OutputPath '.\build\TbhHelper.DamageSnapshot.dll'
```

脚本只编译，不安装。安装时备份并复制到游戏 `BepInEx/plugins`；正常重启游戏后生效。卸载只移出本次安装的桥接 DLL，保留其他插件和配置。

桥接每秒写入游戏目录 `BepInEx/config/tbh-helper-live.tsv`。1.4.2 将伤害参数改成只读引用，旧插件可能仍显示正在战斗但始终为零次命中。新版通过 BepInEx 在原处理结束后读取怪物实际收到的伤害，只将已命中且能确定英雄的正数记入计量器。不会将全队估算值分给个人，也不推断伤害类型。该适配仅对已核对的游戏和计量器构建开启，其他版本继续依赖计量器原有采集。

检查 `BepInEx/LogOutput.log` 中的 `DPS adapter ready: 1.4.2` 和 `DPS event`。前者表示适配已加载，后者才表示开始收到事件。旧插件启动时可能先提示找不到原接口。助手打开实时页后每两秒刷新，快照过期会清掉旧数值。
