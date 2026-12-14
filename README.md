# Quick SL Lite · 杀戮尖塔 2 快速读档

单人局按 **Esc** 打开暂停菜单，或使用下面的长按快捷键。提前松开取消，持续按住只触发一次。菜单仅显示已有记录、当前支持的选项。

| 操作 | 快捷键 | 作用 |
| --- | --- | --- |
| 快速读档 | R，2 秒 | 读取游戏最近一次自动存档 |
| 重打本回合 | F4，0.8 秒 | 在单人战斗中回到当前玩家回合的操作起点 |
| 上一存档 | F8，1.5 秒 | 回到上一个不同的自动存档，可连续回退 |
| 下一存档 | F9，1.5 秒 | 回到刚才回退前的存档，直到游戏保存新的进度 |

适配 Windows 版《杀戮尖塔 2》**v0.115.0**。只需要游戏自带的 Mod 加载器，无需 BaseLib、Harmony 补丁或其他 Mod。多人局不显示按钮，也不响应热键。

## 安装

1. 退出游戏，从 [GitHub Releases](https://github.com/zhuhaichao518/StS2-QuickSL-Lite/releases/latest) 下载 `QuickSLLite-1.1.0.zip`。
2. 在 Steam 库中右键《杀戮尖塔 2》，选择「管理 → 浏览本地文件」。把压缩包中的 `QuickSLLite` 文件夹解压到游戏目录的 `mods` 下。没有 `mods` 就新建一个。
3. 启动游戏，阅读首次使用 Mod 的提示，选择加载后游戏会自动退出。请从 Steam 再次启动。在模组列表确认「快速 SL · Quick SL Lite」已开启。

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
- **存档历史从安装 1.1.0 之后开始**。每个存档槽保留当前这局最近 6 个不同的自动存档，包含最新档。只变更用时、重载次数或地图涂鸦不会增加记录。只有一个存档时没有可回退的目标。退出游戏后记录仍在，开新局会替换旧局记录。
- 读档会丢弃存档之后未保存的操作。上一档和下一档只能还原游戏保存过的状态。回退后如果游戏保存了不同的新进度，会替换后面的分支。读档次数会正常增加，已解锁的内容、成就、历史战绩不随对局存档回退。
- 历史由游戏的 ModStorage 接口保存在本机，按账号和存档槽隔离。记录包含本局的游戏存档数据，不上传到网络，不跟随 Steam 云同步。卸载 Mod 不会删除这些本地记录。Mod 不直接编辑游戏存档文件，继续游戏时由游戏自身写入存档。
- **回合重打**从本场战斗的自动存档重新载入，按顺序加速执行之前的操作和选牌，逐回合核对战斗状态。战斗越长等待时间可能越长，重放期间请等待。记录只在本次战斗内生效，无法跨死亡、胜利或退出恢复。
- 仅支持从存档可直接进入的单人普通、精英和首领战斗。事件内嵌战斗、特殊强制选择及修改战斗流程的其他 Mod 可能无法重放。拖牌、选牌、敌方行动、切换房间及存档写入期间请等待。校验失败时会中止重放并尝试退回主菜单，可用「继续游戏」从自动存档重新进入。
- 代码无第三方依赖、外部网络请求、进程启动或自动更新。游戏更新后可能需要重新适配。

## 从源码构建

需要 .NET 9 SDK 和本机已安装的 Windows 版游戏。在项目目录用 PowerShell 执行以下命令，将示例路径改成实际游戏目录。

```powershell
dotnet build -c Release "-p:GameDir=C:\Games\Steam\steamapps\common\Slay the Spire 2"
```

编译产物位于 `bin/Release/net9.0/`。仅复制上面列出的两个文件。构建项目直接引用本机的 `sts2.dll` 与 `GodotSharp.dll`，仓库及发布包不包含游戏文件。

## 测试

在 v0.115.0 的独立测试目录中关闭 Steam 联动，用存档副本继续单人闪击模式战斗。验证短按取消、长按重载、暂停菜单读档、跨启动回退和前进。回合测试覆盖第一回合打出防御与杂技、选择弃牌、敌人行动、第二回合再次出牌，随后用热键和菜单分别重打第二回合。测试使用无窗口模式，未覆盖所有房间、其他 Mod 组合或未来版本。

## 1.1.0 · 2026-12-15

新增回合重放和自动存档历史。可在菜单中查看当前可用的回退操作，重放时顶部显示回合进度。更新前的历史无法补录。

## 来源与许可

本项目基于 Erasels 的 [Quick Restart 2](https://github.com/erasels/StS2-Quick-Restart/tree/25b0ef2e2ab4c59ad6c5ac02a1243c034ed9e3bb) 改写，沿用 [GNU GPL v3](LICENSE)。感谢原作者提供重载流程与暂停菜单实现。2026-12-14 的改版使用 Godot 场景树信号接入菜单和输入，移除第三方前置库、配置界面和资源包，并在清理当前房间前校验存档。

In single-player, hold **R** (2 s) for the latest autosave, **F4** (0.8 s) to replay to the beginning of the current turn, or **F8 / F9** (1.5 s) to navigate up to six local checkpoints. You can also use the pause menu. Extract the release folder into the game's `mods` directory and enable mods in game. Tested with Windows v0.115.0.
