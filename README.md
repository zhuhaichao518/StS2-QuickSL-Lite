# Quick SL Lite · 杀戮尖塔 2 快速读档

在单人局中**长按 R 两秒**，或按 **Esc → 快速读档**，回到最近一次自动存档。提前松开 R 会取消读档，持续按住只会触发一次。鼠标旁的进度条会显示还需要按多久。

适配 Windows 版《杀戮尖塔 2》**v0.115.0**。只需要游戏自带的 Mod 加载器，无需 BaseLib、Harmony 补丁或其他 Mod。多人局不显示按钮，也不响应热键。

## 安装

1. 退出游戏，从 [GitHub Releases](https://github.com/zhuhaichao518/StS2-QuickSL-Lite/releases/latest) 下载 `QuickSLLite-1.0.0.zip`。
2. 在 Steam 库中右键《杀戮尖塔 2》，选择「管理 → 浏览本地文件」。把压缩包中的 `QuickSLLite` 文件夹解压到游戏目录的 `mods` 下。没有 `mods` 就新建一个。
3. 启动游戏，阅读首次使用 Mod 的提示，选择启用并按提示重启。在模组列表确认「快速 SL · Quick SL Lite」已开启。

```text
Slay the Spire 2/
└── mods/
    └── QuickSLLite/
        ├── QuickSLLite.dll
        └── QuickSLLite.json
```

如已安装其他重载房间的 Mod，请先停用，避免同一按键触发多次。卸载时退出游戏并删除 `mods/QuickSLLite` 文件夹即可。

## 存档与限制

- 游戏将模组进度和原版进度分开保存。首次启用时，若模组存档目录尚不存在，v0.115.0 会尝试复制原版进度。之后两边独立发展。建议先备份存档。
- 读档会丢弃最近一次自动保存之后的操作，游戏照常记录重载次数。已经写入自动存档的结果无法撤销。
- 切换房间、转场、写入存档、结算和重复读档期间会忽略请求。读取失败或存档种子不匹配时会保留当前场景。如果游戏在重建场景时抛出异常，Mod 会尝试返回主菜单。
- Mod 通过游戏的存档接口读取和继续游戏。源码不包含直接文件读写、外部网络请求、进程启动或自动更新。游戏更新后可能需要重新适配。

## 从源码构建

需要 .NET 9 SDK 和本机已安装的 Windows 版游戏。在项目目录用 PowerShell 执行以下命令，将示例路径改成实际游戏目录。

```powershell
dotnet build -c Release "-p:GameDir=C:\Games\Steam\steamapps\common\Slay the Spire 2"
```

编译产物位于 `bin/Release/net9.0/`。仅复制上面列出的两个文件。构建项目直接引用本机的 `sts2.dll` 与 `GodotSharp.dll`，仓库及发布包不包含游戏文件。

## 测试

在 v0.115.0 的独立测试目录中关闭 Steam 联动，用存档副本继续单人闪击模式战斗。验证短按取消、长按重载、通过暂停菜单再次重载，以及重载后游戏仍处于对局中且已解除暂停。测试使用无窗口模式，未覆盖所有房间、其他 Mod 组合或未来版本。

## 来源与许可

本项目基于 Erasels 的 [Quick Restart 2](https://github.com/erasels/StS2-Quick-Restart/tree/25b0ef2e2ab4c59ad6c5ac02a1243c034ed9e3bb) 改写，沿用 [GNU GPL v3](LICENSE)。感谢原作者提供重载流程与暂停菜单实现。2026-12-14 的改版使用 Godot 场景树信号接入菜单和输入，移除第三方前置库、配置界面和资源包，并在清理当前房间前校验存档。

This unofficial single-player mod reloads the last autosave. Hold **R** for two seconds or choose **Quick Reload** in the pause menu. Extract the release folder into the game's `mods` directory and enable mods in game. Tested with Windows v0.115.0.
