# 本机识别素材

公开源码和公开运行包不包含游戏图像。`assets.manifest.json` 只列出所需文件名、尺寸（字节数）和 SHA-256，用于确认与当前识别算法的版本匹配。它不是下载地址。

维护者本机保留完整素材包，其中有 `assets/` 目录。已有本机助手的用户也可以从自己使用的 2026-12-10 预览版目录导入；导入器会从旧规则 DLL 读取两个内嵌的腐蚀识别样本。不要把整个 Downloads、玩家存档或旧发布目录复制进源码。

源码目录中运行：

```powershell
.\scripts\import-assets.ps1 -Path 'D:\本机素材包.zip'
# 或导入自己已有的助手目录（包含 assets 和 TaskbarHeroItemRules.dll）
.\scripts\import-assets.ps1 -Path 'D:\已有助手'
.\build.ps1
```

源码工程默认导入到 `local-assets/assets`；独立运行包默认导入到 EXE 旁的 `assets`。也可用 `-Destination` 明确指定。导入器先验证全部文件，再复制白名单内的资源，不导入配置、日志、存档或分析口令。

图像回归还需要对应版本的测试截图放在 `local-assets/fixtures/{warehouse,synthesis,chests}`。这些截图同样仅留本机，公开 CI 只运行无需截图的测试。

当前尚未提供从任意全新游戏安装自动生成全部裁切样本的工具。因此，**没有本机匹配素材的用户可以编译、查看界面和运行基础测试，但不能直接挂机**。后续可新增经过授权的素材包或校准工具；不能用其他版本图片绕过校验来声称兼容。

`src/Rules` 中的腐蚀文字和计数识别改为运行时读取 PNG，避免将游戏图像藏进公开 DLL。缺少素材时开始操作会给出提示，尚未执行游戏输入。
