# 星盘（Astrolabe）· 简体中文汉化版

适用于《Melvor Idle 2》的模组套件，外观与行为都像游戏本身的一部分：排程连续执行动作，查看仓库价值并按规则出售，收到提醒，查询任意物品，以及保留存档备份。非官方项目；不会修改游戏文件。

**关于本仓库**：这是 [Astrolabe-Melvor/loader](https://github.com/Astrolabe-Melvor/loader) 的简体中文汉化分支（fork），将加载器与全部模组的界面文本汉化，更新检查指向本仓库。版本号规则为「上游版本.汉化修订」，例如 `0.5.15.1` 表示上游 0.5.15 的第 1 次汉化修订。当前同步上游 **0.5.15**（加载器 0.5.15.1、航线 0.16.6.1、海图 0.1.3.1、望远镜 0.5.6.1）。原版说明与英文文档见上游仓库。

上游在游戏 0.11.9 上测试（Steam，Windows）；更早的版本曾在 Apple Silicon Mac 上的 0.11.8 测试。自 0.5.11 起，星盘需要游戏 0.11.9 或更高版本。

## 下载

**[最新发布（汉化版）](https://github.com/Arsenides/AstroCN/releases/latest)**。原版（英文）可在 [上游发布页](https://github.com/Astrolabe-Melvor/loader/releases/latest)、[Nexus Mods](https://www.nexusmods.com/melvoridle2/mods/55) 或 [星盘 Wiki 模组页](https://astrolabe-melvor.github.io/#/mods) 获取。

1. 关闭游戏。
2. 打开游戏目录：Steam > 右键《Melvor Idle 2》> 管理 > 浏览本地文件。
3. 将 `AstrolabeAll-<版本>.zip` 解压到这里，使 `override.cfg` 与游戏程序（Windows 上为 `Melvor2.exe`）位于同一目录。（也可以只解压加载器压缩包加你想要的模组包。）
4. 启动游戏。左上角会出现绿色的星盘标记，按 **F1** 打开模组菜单；每个模组窗口都带有「帮助」与「导览」。

**更新**：关闭游戏，将新压缩包覆盖解压到旧文件上即可，设置会保留。模组菜单会在有新版本时提示。
**卸载**：删除 `override.cfg` 和 `data_MelvorModLoader_windows_x86_64` 文件夹（Linux 上为 `..._linuxbsd_x86_64`）。`mods` 文件夹可以保留。

**Linux 与 Steam Deck**：原生游戏使用 `AstrolabeAll-Linux-<版本>.zip`（或 `AstrolabeLoader-Linux-<版本>.zip` 加各模组包）。如果 Steam 通过 Proton 运行游戏，请使用 Windows 压缩包。模组压缩包在各平台通用。在 Deck 上请在桌面模式下安装，之后游戏模式下模组同样可用。

**Mac（Apple Silicon）**：关闭游戏，打开终端并粘贴：

```sh
curl -fsSL https://raw.githubusercontent.com/Arsenides/AstroCN/main/Install-Release.sh | bash
```

它会从最新发布安装加载器与全部模组（`-Mac-` 压缩包）。再次粘贴即可更新，每次游戏更新后也应重新执行：在此之前 macOS 会提示 “Melvor2.app is damaged”（点“取消”，绝不要移到废纸篓）。macOS 会校验游戏文件是否带有开发者的签名，而加载器会添加文件，所以安装脚本会在你的 Mac 上重新为游戏签名；游戏更新会把开发者的签名带回来。只安装加载器时，在末尾改为 `bash -s -- --loader-only`；要安装已下载的模组压缩包，使用 `bash -s -- ~/Downloads/<Mod>.zip`。如果游戏位于其他 Steam 库，在 `bash` 前加上 `MI2_GAME_DIR="<包含 Melvor2.app 的文件夹>"`。卸载：右键 `Melvor2.app` > 显示包内容，删除 `Contents/MacOS/override.cfg` 和 `Contents/Resources/data_MelvorModLoader_macos_arm64`，然后粘贴下文的签名命令；与 `Melvor2.app` 同级的 `mods` 文件夹可以保留。暂不支持 Intel Mac。

不使用安装脚本时，关闭游戏，用一条命令解压下载的压缩包即可把文件加入游戏并替换旧文件（模组压缩包同理）：

```sh
ditto -x -k ~/Downloads/AstrolabeAll-Mac-<版本>.zip "$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2"
```

或者在访达中手动复制：

1. 双击压缩包解压，并打开游戏目录（Steam > 右键《Melvor Idle 2》> 管理 > 浏览本地文件）。
2. 右键解压出的 `Melvor2.app` > 显示包内容，选中 `Contents` 并按下 Command-C。右键游戏目录中的 `Melvor2.app` > 显示包内容，按 Command-V 并选择**合并**。
3. 选中解压出的 `mods` 文件夹，按 Command-C，再在游戏目录中按 Command-V，如被询问则选择**合并**。

请复制粘贴，不要拖拽。拖拽只会提供“替换”选项，直接粘贴 `Melvor2.app` 本身也一样。替换会删除游戏自身的文件或你的模组设置；合并会保留每个文件较新的副本，因此若要回退到旧版本，需要使用 `ditto` 或安装脚本。

无论用哪种方式（以及手动卸载加载器之后），接下来都要粘贴这条签名命令，否则 macOS 不会打开游戏（若游戏在其他 Steam 库，请先 `cd` 到 `Melvor2.app` 所在文件夹）。它会在你的 Mac 上重新签名游戏并放置一份副本以替换旧副本，因为一旦有人点过“取消”，macOS 会一直拒绝这个游戏：

```sh
cd "$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2" && codesign --force --deep --sign - --preserve-metadata=entitlements,flags,runtime Melvor2.app && cp -c -R Melvor2.app Melvor2.app.copy && mv Melvor2.app Melvor2.app.old && mv Melvor2.app.copy Melvor2.app && rm -rf Melvor2.app.old
```

**已经装了 Melvor Mod Loader？** 可以保留它：只解压你需要的模组压缩包（不要解压加载器包）。星盘的模组在它上面也能运行；Astrolabe Loader（星盘加载器）则在模组菜单中额外提供更新检查、报告问题与模组健康状态。

| 模组 | 按键 | 功能 |
|---|---|---|
| 航线（Course） | F6 | 将动作逐个排队，每一步执行到指定目标为止：等级、数量或时间。可规划整件物品的制作，运行屠杀者任务与扒窃食物，为每一步换上配装，并保存与分享队列。 |
| 航海日志（Logbook） | F7 | 本次会话的经验、物品与金币收入，按每小时统计，包含稀有掉落与历史会话。 |
| 信标（Beacon） | F8 | 有事需要你处理时，发出声音、通知、闪烁任务栏或发送 Discord 消息。 |
| 货舱（Hold） | F9 | 查看仓库价值，按规则出售，生成可安全出售的清理清单，并按规则在商店购买。 |
| 望远镜（Spyglass） | F10 | 查看任意物品的来源与用途；并可在航线中规划它。 |
| 锚点（Anchor） | F4 | 定时保存备份并附注记，可在游戏内恢复。 |
| 水手（Deckhand） | F3 | 牧场动物抚摸与圈舍修理、让磨坊持续运转、务农提醒。 |
| 海图（Chart） | F2 | 战斗模拟器：在隐藏的角色副本上运行游戏自身的战斗，按每小时为每场战斗排名（含屠杀者任务），比较配装，并为一场战斗或一个掉落物找出最佳装备、祝祭、药水与法术，以及值得获取的升级。 |

在 Mac 上，如果你的键盘设置需要，请按住 fn 再按这些键。macOS 会占用部分 F 键（例如调度中心）：请在系统设置 > 键盘 > 键盘快捷键中关闭对应快捷键，或在模组菜单中更改该模组的按键。

发现 bug？按 F1 > **报告问题** 会复制排查所需的一切信息；粘贴到 [新建 issue](https://github.com/Arsenides/AstroCN/issues/new)（汉化相关）或 [上游 issue](https://github.com/Astrolabe-Melvor/loader/issues/new)（原版问题，英文）。

## 模组菜单（F1）

- 每个模组的版本与健康状态：已加载、未加载、多次出错后自动暂停，或调用了游戏更新后已移除的代码。将鼠标悬停在状态上可查看详情。
- 每个模组窗口及其按键。点击按键即可更改。
- **更新**：加载器每天读取一次 GitHub 上的最新发布，列出有新版本的模组。不会下载或改动任何东西；**获取更新** 会打开发布页。取消勾选 **每天检查** 即可关闭。
- **报告问题**：汇总你的版本、模组、错误与日志末尾（会去除用户名与主目录），然后复制、保存到 `mods\bug-reports\`，或打开 GitHub issue 以便粘贴。

游戏更新后，加载器会在左上角标记中提示，检查每个模组调用的游戏代码是否已不存在，并通知缓存了游戏数据的模组刷新。

每个模组窗口的标题栏都有 **帮助** 与 **导览**。导览会逐项指出窗口的各个部分；在你打开并关闭过一次窗口之前，其「导览」按钮为绿色并显示 “Take the tour”。窗口会记住你拖动的位置与调整的大小。当窗口高度超过屏幕时，会优先缩短其中的表格，因此你滚动的是表格，而不是整个窗口。

## 从源码构建

需要 [.NET 10 SDK](https://dotnet.microsoft.com/download)。关闭游戏后运行 `Install.cmd`。

它会把加载器构建到游戏目录，在 `Melvor2.exe` 旁写入 `override.cfg`，并构建 `Mods\` 下的每个模组。如果游戏不在 `F:\SteamLibrary\steamapps\common\Melvor Idle 2`，请先设置 `MI2_GAME_DIR`。

启动游戏。左上角的绿色标记表示加载器已生效，按 **F1** 打开模组菜单。

`Uninstall.cmd` 会移除 `override.cfg` 与加载器文件夹，之后游戏会以未改动状态运行。

在 Mac 上，请改用 `./Install.sh` 与 `./Uninstall.sh`。与安装脚本一样，两者都会重新签名 `Melvor2.app` 并放置副本替换。它们适用于 Steam 默认目录中的 `Melvor2.app`；如果游戏位于其他库，请将 `MI2_GAME_DIR` 设为包含 `Melvor2.app` 的文件夹。`./Check.sh` 会运行加载器测试（`Tests/Loader.Tests`），并以警告视为错误的方式构建加载器与全部模组，不触碰游戏。`Tests/README.md` 列出了在运行中的游戏里要做的检查。

## 发布

`Package.cmd` 会把可直接分享的压缩包构建到 `dist\`：`AstrolabeLoader-<版本>.zip`、`AstrolabeLoader-Linux-<版本>.zip`、`AstrolabeLoader-Mac-<版本>.zip`，每个模组一个 `Astrolabe<模组>-<版本>.zip`，以及包含全部内容的 `AstrolabeAll-<版本>.zip`、`AstrolabeAll-Linux-<版本>.zip`、`AstrolabeAll-Mac-<版本>.zip`。Linux 与 Mac 加载器是同一份代码分别针对 `linux-x64` 与 `osx-arm64` 发布；`Zip.ps1` 以 `/` 路径写入压缩包，保证在 Linux 上正常解压。每个包都直接解压到游戏目录。`Package.cmd release` 还会把它们上传到本仓库（`Arsenides/AstroCN`）的 GitHub Release（需要 [gh CLI](https://cli.github.com) 并已登录），以 `RELEASE-NOTES.md` 作为发布说明。构建需要已安装游戏，因为模组是针对游戏 DLL 编译的。更新检查根据资产文件名识别版本，所以请保持 `Astrolabe<模组>-<版本>.zip` 的命名模式（会自动跳过 `-Linux-` 与 `-Mac-` 前缀的包）。

Mac 压缩包（Apple Silicon）由 Windows 上的 `Package.cmd` 构建；如果构建失败，本次发布将不包含它们。在 Mac 上，`./Package.sh` 会把同样的两个压缩包写入 `dist/`，再上传到发布页即可。它们按游戏目录结构排布（`Melvor2.app/Contents/...` 与 `mods/`），供 `Install-Release.sh` 使用；该脚本会安装最新发布中的 `AstrolabeAll-Mac`（或 `AstrolabeLoader-Mac`）压缩包。

汉化分支的版本号采用四段式「上游版本.汉化修订」，发布标签为 `v<版本>`（例如 `v0.5.15.1`），发布标题为「Astrolabe <版本> 汉化版」。

## 工作原理

Godot 在项目设置之前读取 `override.cfg`。我们的配置把 `dotnet/project/assembly_name` 设为 `MelvorModLoader`，于是引擎会从 `data_MelvorModLoader_windows_x86_64`（Linux 上为 `data_MelvorModLoader_linuxbsd_x86_64`，Mac 上为 `Melvor2.app/Contents/Resources/data_MelvorModLoader_macos_arm64`，此时 `override.cfg` 位于 `Contents/MacOS`）启动 .NET，并调用我们的入口点而不是游戏自身的入口点。加载器会完全按照 Godot 自身入口点的方式启动游戏，然后加载 `mods\` 与 `mods\<模组>\` 中所有带公共 `IMod` 类的 DLL。

不附带任何游戏文件，也不会修改游戏文件——Mac 除外：在 Mac 上，游戏的签名覆盖 `Melvor2.app` 内的每个文件，因此安装过程会在那台 Mac 上重新签名，并保留游戏原有的 entitlements（由 `Install.sh` 中的 `sign_game_again` 完成）。

## 编写模组

```csharp
using MelvorModLoader;
using Astrolabe.UI;

public sealed class Hello : IMod
{
    KitWindow? _win;

    public void OnLoad(ModContext ctx)
    {
        ctx.AddWindow("Hello", () =>
        {
            _win ??= new KitWindow("Hello", "my first mod");
            _win.Body.AddChild(Kit.Label("It works."));
            _win.Toggle();
        }, Godot.Key.F9);
    }
}
```

把项目放在 `Mods\Hello\Hello.csproj`，`Install.cmd` 会把它构建进游戏。`Mods\Directory.Build.props` 负责配置引用，并把 UI 工具包（`Kit\*.cs`）编译进模组。

### API

加载器 API（`MelvorModLoader` 命名空间）与 falorfrozen 的 Melvor Mod Loader 相同：

| | |
|---|---|
| `ModContext` | `Name`、`Directory`、`Tree`、`Log()`、`Frame` 事件、`AddWindow(title, toggle, key)` |
| `GameAccess` | `CurrentGame`、`FindGameView()`、`FindNode<T>()`、`IsComputingOffline` |
| `ModWindow` | `Title`、`Key`、`KeyLabel`、`Changed` |

UI 工具包（`Astrolabe.UI`）是编译进每个模组的源码，而不是加载器的一部分。因此用它构建的模组既能运行在 Astrolabe Loader 上，也能运行在 Melvor Mod Loader 上，且不需要其他文件。不同模组中的工具包副本通过命名应用程序域数据共享状态（消息、窗口设置、哪个窗口在最上层），见 `Kit\Shared.cs`。

| | |
|---|---|
| `Kit` | `Theme`、`Box()`、`Label()`、`Heading()`、`Btn()`、`Row()`、`Rows()`、`Icon()`、调色板颜色、游戏字体 |
| `KitWindow` | 带标题饰带的游戏风格窗口，支持拖动、`Body`、`HeaderExtras`、`Open/Close/Toggle`、`SetHelp(bbcode)`、`SetTour(steps)` |
| `TourStep` | `(title, text, target, before)`：窗口导览中的一站；`target` 返回要高亮描边的控件 |
| `Messages` | `Subscribe(topic, handler)`、`Publish(topic, data)`：模组之间无需互相引用即可通信 |
| `KitGame` | `Current`：当前打开角色的游戏实例，带缓存（在两种加载器上每帧调用都很便宜） |

Astrolabe Loader 的主题：`loader.gameupdated`（游戏版本号，在更新后启动时触发一次）。

主题变体：`Heading`、`Dim`、`ActionButton`、`Card`、`Ribbon`。

### 兼容性

`MelvorModLoader` 命名空间中的类型（`IMod`、`ModContext`、`GameAccess`、`ModWindow`、`KeyChord`）与 falorfrozen 的 Melvor Mod Loader 保持相同的名称与签名，因此为它构建的模组可以在 Astrolabe Loader 上加载，星盘的模组也可以在 Melvor Mod Loader 上加载。同一时间只能安装一种加载器。在 Melvor Mod Loader 上，Astrolabe Loader 的附加功能（模组菜单中的模组健康状态、更新检查、报告问题、游戏更新检查）不可用；模组本身的行为相同。

## 支持

星盘是免费的。如果它为你节省了时间，欢迎在 [Ko-fi](https://ko-fi.com/elo) 上支持原作者 Elocrypt。提交 bug 报告与在 Nexus 点赞同样有帮助。汉化版的使用问题请在本仓库提 issue。

## 许可证

MIT。见 [LICENSE](LICENSE)。与 Games by Malcs 或 Jagex 无关。
