# 第三方组件

根目录 MIT 许可证适用于本项目自身代码，不替换下列第三方许可。构建和发布保留 `licenses/`。

| 组件 | 来源与固定版本 | 用途 | 许可 |
|---|---|---|---|
| AntdUI | [2.4.19](https://www.nuget.org/packages/AntdUI/2.4.19)，源码提交 `064ba625cd70495c562bfa88e45246cc41b7fbbc`，Copyright © Tom 2024–2030 | WinForms 界面；官方包未修改 | [Apache-2.0](licenses/AntdUI-Apache-2.0.txt) |
| MinHook | [1.3.4](https://github.com/TsudaKageyu/minhook/tree/v1.3.4)，Tsuda Kageyu；HDE 部分署名见全文 | 原生函数挂钩；保留源码 | [BSD 及 HDE 声明](licenses/MinHook-BSD.txt) |
| Mono.Cecil | [0.11.6](https://github.com/jbevain/cecil/tree/0.11.6)，Jb Evain、Novell | 仅测试中替换输入；生产程序无此依赖 | [MIT](licenses/Mono.Cecil-MIT.txt) |
| TBH-Optimizer | [v1.1.4 / c5732bf](https://github.com/Rupelio/TBH-Optimizer/releases/tag/v1.1.4)，Rupelio Colferai Junior | 可选只读分析器；上游 EXE 单独下载、固定校验，不包含在公开 ZIP；另保留本地 CLI 派生源码 | [MIT](licenses/TBH-Optimizer-MIT.txt) |
| WarmBed TBH DPS Meter | [v0.9.24](https://github.com/WarmBed/TBH-DPS-dashboard/releases/tag/v0.9.24)，WarmBed | 可选实时 DPS 插件，公开包不附带插件二进制 | [MIT](licenses/WarmBed-MIT.txt) |
| GCC 运行库 | 构建时所选 MinGW-w64 工具链 | 原生模块静态链接运行库 | [GPL-3.0](licenses/GCC-GPL-3.0.txt) 与 [GCC Runtime Library Exception](licenses/GCC-Runtime-Exception.txt) |
| MinGW-w64 CRT | 构建时所选 MinGW-w64 工具链 | Windows 原生运行库 | [声明](licenses/MinGW-w64.txt)、[运行库声明](licenses/MinGW-w64-runtime.txt) |

`integrations/TBH-Optimizer-core` 中的 fsnotify、x/crypto、x/sys 版本由该目录 `go.mod/go.sum` 固定；许可证保留在其 `licenses/`。本地派生改动说明在该目录 README 中。未把整个 Go 工具链打包。

Windows 系统库由系统提供，不在包中再分发。游戏安装文件、BepInEx/Unity 互操作 DLL、游戏识别 PNG、游戏图标和玩家截图均不在公开源码包中；用户本机导入的素材不适用本项目 MIT 许可。材料名称及数值表用于版本识别和计算，不代表获得游戏美术或商标许可。
