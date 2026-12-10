# 可选只读 CLI

派生自 [TBH-Optimizer v1.1.4](https://github.com/Rupelio/TBH-Optimizer/tree/c5732bfed385e738c56c90940da8019be02877b6)，保留原 MIT 许可。

本地新增 `cmd/core`、`internal/extracted_api*`、`internal/live_snapshot*` 等显式输入包装和测试，更新了 go.mod/go.sum 中依赖。入口不启动上游服务器或自动更新，只在 `snapshot` 命令下按 stdin 中显式指定的路径读取存档。口令通过 stdin 传递，不进入命令行。

此目录保留 CLI 需要的源码；上游网站、历史图像和验证输出没有打包。`go.mod` 是工具链版本与依赖的依据。安装匹配版本 Go 后执行：

```powershell
go test ./cmd/core -count=1
go build -trimpath -o ../../build/app/integrations/TBH-Optimizer-core/bin/tbh-core.exe ./cmd/core
```

旧 `internal` 中保留了一些依赖上游网站测试数据的测试；`go test ./...` 可能因此不适用于这个裁剪包。主项目默认使用校验过的官方 optimizer.exe，不依赖本目录的构建。本次开源准备没有重新执行 Go 模块测试。
