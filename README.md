# TaskbarHero Assistant

Windows 上的 TaskbarHero 挂机助手。自动领取宝箱、合成允许品质的装备，并把装备和材料分送到指定仓库。作者：**orrkri**。

![助手界面](docs/overview.png)

## 功能

- 自动领取普通、瘟疫及幕首领宝箱，点击前再次核对画面。空位不足 3 格时，优先尝试一批已允许的合成，复查空位后再开箱。
- 合成前自动选择“装备”，关闭“包含仓库物品”，悬停后复核亮剑图标和来源，逐格检查材料和配方。
- 默认只允许普通、罕见、稀有合成；传奇及以上选项默认关闭。白装腐蚀默认开启，开启时普通装备优先腐蚀、不参与合成。
- 装备、材料各自选择 1–3 号仓库。新版装备对比框同为灰边时，通过背包操作图标和已装备标记区分。目标仓库满或无法确认时，保留背包物品，不改投其他仓库。
- 装备入库只接收勾选的传奇／不朽武器和护甲，保留仓库原有收藏。材料由独立开关控制。
- 支持后台输入与 D3D11 游戏画面采集；F8 开始／暂停，F9 停止。
- 经验、金币及 DPS 分析为可选功能，见 [分析组件](docs/ANALYTICS.md)。

## 当前发布范围

这是 **0.1.0 开源候选版**。主程序与后台输入、采集模块均可从本仓库源码构建，不需要历史 EXE、反编译工具或相邻旧工程。

**公开包不附带游戏识别图片。** 图片与截图样本尚未取得可再分发授权，保存在本机素材包中，不属于 MIT 许可。构建和基础测试无需素材；实际挂机与图像回归需要先按 [素材导入说明](docs/ASSETS.md) 准备匹配的本机素材。尚无适用于任意游戏版本的一键素材生成器。

兼容目标是 Windows 10/11 x64、.NET Framework 4.8、中文游戏界面与中文 Windows OCR。识别基线为游戏 1.3.2。已适配 1.4.0 英雄面板六按钮布局和魔方材料来源图标，其他功能尚未在 1.4.0 全面验证。后台模式需保持游戏非最小化，物理关屏能否继续渲染还受显卡、连接方式与游戏版本影响。

## 使用运行包

解压 Windows x64 运行包，导入自己的匹配素材，再打开 `TaskbarHero挂机助手.exe`：

```powershell
.\scripts\import-assets.ps1 -Path 'D:\本机素材包.zip'
.\TaskbarHero挂机助手.exe
```

先选择装备和材料的目标仓库并保存规则，在游戏可见时完成后台检测，再开始挂机。F8 暂停／继续，F9 停止。没有匹配素材时可查看界面，开始操作会提示缺失素材。

## 构建

需要 Windows PowerShell 5.1 或 PowerShell 7，及 x64 MinGW-w64 `g++`。编译器加入 PATH 后，在项目根目录运行：

```powershell
.\build.ps1
.\test.ps1
```

也可显式选择编译器：

```powershell
.\build.ps1 -NativeCompiler 'C:\msys64\ucrt64\bin\g++.exe'
```

脚本从固定地址下载 AntdUI 2.4.19、Mono.Cecil 0.11.6，并按 `dependencies.lock.json` 校验 SHA-256。首次构建需要网络；依赖缓存位于 `.cache`。主程序输出为 `build\app\TaskbarHero挂机助手.exe`。

只检查托管源码、不生成后台原生模块：

```powershell
.\build.ps1 -ManagedOnly
```

实际使用前导入素材，再完整构建。先在游戏可见时完成一次“后台检测”；暂停并关闭旧助手、正常重启游戏后再切换目录，避免游戏仍加载旧目录的原生模块。

## 验证

```powershell
.\test.ps1                         # 配置与采集恢复等基础测试，无需游戏
.\test.ps1 -Visual                 # 本机素材和截图回归，需要 local-assets\fixtures
.\test.ps1 -Native                 # 编译独立 D3D11 测试窗口，需要 g++ 和可用显卡
```

测试使用隔离目录、模拟输入及独立窗口，不点击真实游戏。原生测试不等同于实机物理关屏测试。幕首领箱已通过模板回放，候选版尚未重新完成实机开箱与整夜挂机验证。详见 [验证记录](docs/VALIDATION.md)。

## 结构与参与

- `src/App`：界面、任务控制、识别、仓库与魔方流程。
- `src/Rules`：品质保护、材料目录、仓库设置与主题。
- `src/Capture`：采集通信、日志及有限重试。
- `src/Analytics`：只读分析与战报展示。
- `native`：后台输入、D3D11 采集和 MinHook 源码。
- `tests`：基础、图像回放及原生测试。
- `integrations`：可选分析 CLI 和游戏端 DPS 桥接源码。

[贡献说明](CONTRIBUTING.md) · [工作原理与数据](docs/ARCHITECTURE.md) · [发布步骤](docs/RELEASE.md)

## 许可

项目自身代码采用 [MIT](LICENSE)，版权署名 `Copyright (c) 2026 orrkri`。第三方组件保持原许可，见 [第三方声明](THIRD_PARTY_NOTICES.md)。TaskbarHero 名称与游戏资源属于各自权利人。本项目是独立工具，与游戏开发方无隶属关系。
