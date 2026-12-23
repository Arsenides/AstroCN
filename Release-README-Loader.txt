星盘加载器（Astrolabe Loader）——《Melvor Idle 2》模组加载器（简体中文汉化版）
==========================================================================

需要游戏 0.11.9 或更高版本。请先在 Steam 中更新游戏。

选择哪个压缩包
- Windows：AstrolabeLoader-<版本>.zip（想要全部内容则用 AstrolabeAll-<版本>.zip）。
- Linux 与 Steam Deck 原生游戏：带 -Linux- 的压缩包。
- Linux 或 Steam Deck 通过 Proton 运行游戏（属性 > 兼容性）：使用 Windows 压缩包。
- Apple Silicon Mac（M1 或更新）：带 -Mac- 的压缩包。
各平台的模组压缩包通用。

安装
1. 关闭游戏。打开游戏目录：Steam > 右键《Melvor Idle 2》> 管理 > 浏览本地文件。
   Steam Deck：请在桌面模式下操作。
2. 将该压缩包解压到游戏目录，使 "override.cfg" 与游戏程序（Windows 上为 Melvor2.exe）及其
   "data_GamesByMalcs.Melvor2_..." 文件夹位于同一目录。
3. 启动游戏。左上角会出现绿色的「星盘加载器」标记；按 F1 打开模组菜单。
   在 Deck 上游戏模式下模组同样可用；F1 等按键需要键盘或 Steam Input 绑定。

在 Mac 上安装
1. 关闭游戏。
2. 打开终端，粘贴下面这行命令并回车：
   curl -fsSL https://raw.githubusercontent.com/Arsenides/AstroCN/main/Install-Release.sh | bash
   它会从最新发布安装加载器与全部模组。再次粘贴即可更新，每次游戏更新后也要重新执行
   （见「如果 macOS 提示游戏已损坏」）。
   只安装加载器时，把末尾的 "bash" 换成 "bash -s -- --loader-only"。
   如果游戏位于其他 Steam 库，在 "bash" 前加上 MI2_GAME_DIR="<包含 Melvor2.app 的文件夹>"。
3. 启动游戏。左上角会出现绿色的「星盘加载器」标记；按 F1 打开模组菜单
   （如果你的键盘设置需要，请同时按住 fn）。
   macOS 会占用部分 F 键（例如调度中心）。如果某个模组的按键无效，请在系统设置 > 键盘 >
   键盘快捷键中关闭对应快捷键，或在模组菜单中更改该模组的按键。

在 Mac 上不使用安装命令的安装方式
关闭游戏，然后二选一：
- 在终端中用一条命令解压压缩包，它会将文件加入游戏并替换旧文件：
     ditto -x -k ~/Downloads/<压缩包文件名> "$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2"
  （如果游戏在其他 Steam 库，请在引号中填入包含 Melvor2.app 的文件夹。）
- 或在访达中手动复制：
  1. 双击压缩包解压，并打开游戏目录（Steam > 右键《Melvor Idle 2》> 管理 > 浏览本地文件）。
  2. 右键解压出的 "Melvor2.app" > 显示包内容，选中 "Contents" 并按 Command-C。
     右键游戏目录中的 "Melvor2.app" > 显示包内容，按 Command-V 并选择「合并」。
  3. 选中解压出的 "mods" 文件夹，按 Command-C，再到游戏目录中按 Command-V，如被询问则选择「合并」。
  请复制粘贴，不要拖拽。拖拽只会提供「替换」，直接粘贴 "Melvor2.app" 本身也一样。「替换」会删除
  游戏自身的文件或你的模组设置；「合并」会保留每个文件较新的副本，因此若要回到旧版本，需要使用
  ditto 命令或安装命令。
无论用哪种方式，接下来都要粘贴「如果 macOS 提示游戏已损坏」中的命令，否则 macOS 不会打开游戏。

模组
每个模组压缩包同样解压到游戏目录，最终位于 "mods/<模组名>/"。
在 Mac 上，可以把下载好的模组压缩包路径交给安装命令：在末尾加上 "bash -s -- " 和路径，例如
   curl -fsSL https://raw.githubusercontent.com/Arsenides/AstroCN/main/Install-Release.sh | bash -s -- ~/Downloads/SomeMod.zip
或按「在 Mac 上不使用安装命令的安装方式」中的 ditto 命令或手动方法解压（只需第 3 步）。
星盘的模组也能运行在 Melvor Mod Loader 上，Melvor Mod Loader 的模组也能在这里运行。只安装一种加载器，
不要同时安装两种：两者使用同一个 "data_MelvorModLoader_..." 文件夹，因此为任一种构建的模组都能在另一种上加载。

卸载
删除 "override.cfg" 与文件夹 "data_MelvorModLoader_windows_x86_64"
（Linux 上为 "data_MelvorModLoader_linuxbsd_x86_64"）。之后游戏会以未改动状态运行。你的 "mods" 文件夹可以保留。
在 Mac 上两者都在游戏包内：右键 Melvor2.app > 显示包内容，删除
"Contents/MacOS/override.cfg" 与 "Contents/Resources/data_MelvorModLoader_macos_arm64"，并粘贴
「如果 macOS 提示游戏已损坏」中的命令。之后在 Steam 中验证文件完整性（右键《Melvor Idle 2》> 属性 >
已安装文件）即可恢复游戏自身的签名。

模组菜单（F1）
- 查看每个模组的版本与是否正常工作。悬停在状态上可查看详情。
- 查看每个模组窗口及其按键；点击按键即可更改。
- 更新：每天检查一次 GitHub 上的新版本并列出。不会自动下载任何内容。
- 报告问题：复制一份包含版本信息与日志（游戏目录中的 AstrolabeLoader.log）的报告，可直接粘贴到 GitHub 或 Discord。
每个模组窗口的标题栏都有「帮助」与「导览」。

更新
关闭游戏，将新压缩包覆盖解压到旧文件上，设置（"mods" 文件夹）会保留。
在 Mac 上，关闭游戏后再次粘贴安装命令，或重复不使用安装命令的步骤。

游戏更新后
左上角的加载器标记会提示游戏已更新，并指出可能受影响的模组。
如果游戏无法启动，请删除 "override.cfg" 并等待更新后的加载器。
在 Mac 上，每次游戏更新后请先关闭游戏并重新粘贴安装命令再玩。否则 macOS 会提示游戏已损坏
（见下文），或者绿色标记消失。

如果 macOS 提示游戏已损坏
出现 "Melvor2.app is damaged and can't be opened"：点击「取消」，绝不要点「移到废纸篓」（那会删除游戏）。
游戏本身没有问题。macOS 会检查游戏文件是否带有开发者的签名，而加载器添加了文件，所以安装命令会在
你的 Mac 上重新为游戏签名。游戏更新或 Steam 的「验证文件完整性」会带回开发者的签名，但其中没有加载器的文件，
macOS 会一直拒绝打开游戏，直到重新签名。请关闭游戏并再次粘贴安装命令。如果是手动解压的压缩包，请改为粘贴
下面这行命令：
   cd "$HOME/Library/Application Support/Steam/steamapps/common/Melvor Idle 2" && codesign --force --deep --sign - --preserve-metadata=entitlements,flags,runtime Melvor2.app && cp -c -R Melvor2.app Melvor2.app.copy && mv Melvor2.app Melvor2.app.old && mv Melvor2.app.copy Melvor2.app && rm -rf Melvor2.app.old
（如果游戏在其他 Steam 库，请在引号中填入包含 Melvor2.app 的文件夹。）它会在你的 Mac 上重新签名游戏并放置
一份副本替换旧副本，因为一旦有人点过「取消」，macOS 会一直拒绝这个游戏。

与 Games by Malcs 或 Jagex 无关。源码：https://github.com/Arsenides/AstroCN（Astrolabe-Melvor/loader 的汉化分支）
Nexus Mods：https://www.nexusmods.com/melvoridle2/mods/55
