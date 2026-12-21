using System;
using System.Linq;
using Godot;
using Astrolabe.UI;

namespace MelvorModLoader;

/// <summary>The F1 window: every mod window, its key, and the loader's own tools.</summary>
static class ModsMenu
{
    static KitWindow s_win = null!;
    static VBoxContainer s_list = null!;
    static Label s_loaded = null!;
    static VBoxContainer s_status = null!;
    static Label s_update = null!;
    static Button s_release = null!;
    static Button s_menuKey = null!;
    static Button? s_listening;
    static Action<KeyChord>? s_onKey;

    internal static void Install(SceneTree tree)
    {
        s_win = new KitWindow("Mods", "", new Vector2(640, 460), 70);

        // Autowrap labels need a fixed width or Godot sizes them one word per line (a window taller than the screen).
        s_loaded = Kit.Label("", null, 13, "Dim");
        s_loaded.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        s_loaded.CustomMinimumSize = new Vector2(600, 0);
        s_win.Body.AddChild(s_loaded);

        // Each mod's version and whether it is healthy; anything wrong is spelled out with a Report button.
        s_status = new VBoxContainer();
        s_win.Body.AddChild(s_status);

        // Updates: a daily look at the newest GitHub release. Nothing is downloaded.
        s_update = Kit.Label("", null, 13, "Dim");
        s_update.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        s_update.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        s_update.CustomMinimumSize = new Vector2(300, 0);
        var auto = Kit.Check("每日检查", LoaderState.Get().CheckUpdates, null, "每天向 GitHub 查询星盘的最新版本，只读取版本发布列表。");
        auto.Toggled += on => { LoaderState.Get().CheckUpdates = on; LoaderState.Save(); if (on) Updates.CheckNow(announce: false); else RefreshUpdate(); };
        Button now = Kit.Btn("立即检查", () => { Updates.CheckNow(announce: false); RefreshUpdate(); });
        s_release = Kit.Btn("获取更新", () => OS.ShellOpen(Updates.ReleasePage), action: true);
        s_release.TooltipText = "打开发布页。下载所列模组的压缩包，先关闭游戏，再解压覆盖旧文件。";
        Button report = Kit.Btn("报告问题", () => BugReport.Open());
        report.TooltipText = "汇总版本、模组与日志信息，方便定位并修复问题。";
        HBoxContainer updateRow = Kit.Row(Kit.Label("更新：", null, 0, "Dim"), s_update, s_release, now, auto, report);
        s_win.Body.AddChild(updateRow);
        Updates.Changed += () => { if (s_win.Visible) Rebuild(); };

        // No scroll box of its own: the window grows to fit every mod, and only scrolls when the screen is too small.
        s_list = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        s_win.Body.AddChild(s_list);

        s_menuKey = KeyButton(() => Hotkeys.MenuKey.ToString(), k => { if (!k.IsNone) Hotkeys.SetMenuKey(k); });
        s_win.Body.AddChild(Kit.Row(
            Kit.Label("本菜单：", null, 0, "Dim"), s_menuKey, Kit.Spacer(),
            Kit.Btn("打开日志", () => OS.ShellOpen(Log.FilePath)),
            Kit.Btn("打开模组文件夹", () => OS.ShellOpen(Startup.ModsFolder)),
            Kit.Btn("重置所有快捷键", Hotkeys.ResetAll)));

        // One quiet line for anyone who wants to give something back; nothing else in the mods asks.
        var tip = Kit.Btn("在 Ko-fi 上支持", () => OS.ShellOpen(SupportPage));
        tip.TooltipText = SupportPage;
        s_win.Body.AddChild(Kit.Row(Kit.Label("星盘由 Elocrypt 免费制作。如果它为你节省了时间，欢迎请作者喝杯咖啡。", null, 13, "Dim"), Kit.Spacer(), tip));

        // Mod window size, on top of the game's own UI Scale setting (which mod windows follow too).
        var scale = new OptionButton { CustomMinimumSize = new Vector2(120, 0) };
        float[] steps = { 0.7f, 0.8f, 0.9f, 1f, 1.1f, 1.2f, 1.3f, 1.4f, 1.5f };
        foreach (float f in steps) scale.AddItem($"{f * 100:0}%");
        scale.Select(Array.IndexOf(steps, steps.OrderBy(f => Math.Abs(f - WindowPrefs.Scale)).First()));
        scale.ItemSelected += i => WindowPrefs.SetScale(steps[i]);
        var reset = Kit.Btn("重置所有窗口布局", WindowPrefs.ResetSizes);
        reset.TooltipText = "清除你拖动过的窗口大小与位置，所有窗口及其标签页恢复为自适应内容并居中显示。";
        s_win.Body.AddChild(Kit.Row(Kit.Label("模组窗口大小：", null, 0, "Dim"), scale,
            Kit.Label("叠加在游戏的界面缩放之上。拖动窗口角落可调整大小。", null, 13, "Dim"), Kit.Spacer(), reset));

        s_win.SetTour(
            new TourStep("星盘", "本菜单列出所有模组、它们的窗口与快捷键。每个模组窗口的标题栏里都有自己的「帮助」与「导览」。"),

            new TourStep("更新", "加载器每天检查一次新版本。有更新时，[b]获取更新[/b] 会打开发布页。[b]报告问题[/b] 会收集排查问题所需的全部信息。", () => updateRow),
            new TourStep("你的模组", "每个模组占一行。点击名称打开窗口，点击右侧按键可更改快捷键（按下新按键，Esc 取消）；[b]清除快捷键[/b] 会移除按键（仍可从这里打开）。如果模组有问题，版本号旁会以红色或金色提示；悬停查看详情，点 [b]报告[/b] 提交以便修复。", () => s_list),
            new TourStep("本菜单的快捷键", "更改打开本菜单的快捷键，打开日志或模组文件夹。", () => s_menuKey.GetParent() as Control));

        s_win.Opened += Rebuild;
        s_win.Closed += StopListening;
        Hotkeys.ListChanged += () => { if (s_win.Visible) Rebuild(); };

        // The loader's own entry: a preview of the shared look, for checking the theme in game.
        Hotkeys.Register(Loader.Name, "Theme preview", ThemePreview.Toggle, KeyChord.None);
    }

    internal const string SupportPage = "https://ko-fi.com/elo";

    internal static void Toggle() => s_win.Toggle();

    static void RefreshUpdate()
    {
        s_update.Text = Updates.Status.Length > 0 ? Updates.Status : LoaderState.Get().CheckUpdates ? "尚未检查。" : "每日检查已关闭。";
        s_update.RemoveThemeColorOverride("font_color");
        if (Updates.Newer.Count > 0) s_update.AddThemeColorOverride("font_color", Kit.Link);
        s_release.Visible = Updates.Newer.Count > 0;
    }

    /// <summary>How a mod is doing: a short word, its colour, and the details for the tooltip. "" when all is well.</summary>
    static (string State, Color Color, string Detail) Health(ModInfo m) =>
        m.Failed.Length > 0 ? ("未加载", Kit.Bad, m.Failed)
        : m.Stopped ? ("多次出错已暂停", Kit.Bad, m.LastError)
        : m.Missing.Any(x => x.StartsWith("newer loader")) ? ("需要更新加载器", Kit.Gold, "未找到：" + string.Join("\n", m.Missing.Take(20)))
        : m.Missing.Count > 0 ? ($"本游戏版本移除了 {m.Missing.Count} 个游戏接口", Kit.Gold, "未找到：" + string.Join("\n", m.Missing.Take(20)))
        : m.Errors > 0 ? ($"本次会话出现 {m.Errors} 个错误", Kit.Gold, m.LastError)
        : ("", Kit.Good, "");

    /// <summary>What each Astrolabe window is for, in a few words, beside its name.</summary>
    static readonly System.Collections.Generic.Dictionary<string, string> s_about = new()
    {
        ["Anchor"] = "存档备份",
        ["Beacon"] = "有事需要你时发出提醒",
        ["Chart"] = "战斗模拟器：打怪、配装、最佳装备",
        ["Course"] = "动作队列",
        ["Deckhand"] = "畜牧、磨坊与农务",
        ["Hold"] = "你的仓库：估值、规则、商店",
        ["Logbook"] = "每小时经验与金币、掉落",
        ["Spyglass"] = "物品来源与用途查询",
    };

    // One card per mod: its window buttons with their keys, the version, and anything wrong with it.
    static void Rebuild()
    {
        s_win.Subtitle = $"{Loader.Name} {Loader.Version}   游戏 {GameWatch.Version}";
        RefreshUpdate();
        s_win.CloseText = Hotkeys.MenuKey.IsNone ? "关闭" : $"关闭 ({Hotkeys.MenuKey})";
        s_menuKey.Text = Hotkeys.MenuKey.ToString();
        s_loaded.Text = Loader.Mods.Count == 0
            ? "未找到模组。请将每个模组解压到 mods\\ 下各自的文件夹（见下方「打开模组文件夹」）。"
            : "点击模组名称可打开窗口；点击右侧按键可更改快捷键。每个模组窗口的标题栏都有「帮助」与「导览」。";

        foreach (Node n in s_status.GetChildren()) n.QueueFree();
        foreach (string line in Loader.Notices().Where(l => l.StartsWith("游戏已更新")))
        {
            Label l = Kit.Label(line + " 如有功能失效，点「报告问题」可查看是哪个模组引起的。", Kit.Gold, 13);
            l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            l.CustomMinimumSize = new Vector2(600, 0);
            s_status.AddChild(l);
        }
        s_status.Visible = s_status.GetChildCount() > 0;

        foreach (Node n in s_list.GetChildren()) n.QueueFree();

        var windows = Hotkeys.Windows.ToLookup(w => w.Mod);
        var names = Loader.Mods.Select(m => m.Name).Concat(windows.Select(g => g.Key)).Distinct()
            .OrderBy(n => n == Loader.Name ? 1 : 0).ThenBy(n => n).ToList();
        foreach (string name in names)
        {
            // The loader's own Theme preview is for mod makers: listed only with a file named "dev" in the mods folder.
            if (name == Loader.Name && !System.IO.File.Exists(System.IO.Path.Combine(Startup.ModsFolder, "dev"))) continue;
            ModInfo? info = Loader.Mods.FirstOrDefault(m => m.Name == name);
            var card = new PanelContainer { ThemeTypeVariation = "Card" };
            var col = new VBoxContainer();
            card.AddChild(col);

            // Version, update and health go on the first line.
            var about = new HBoxContainer();
            about.AddThemeConstantOverride("separation", 10);
            if (info != null) about.AddChild(Kit.Label(info.Version, null, 13, "Dim"));
            else if (name == Loader.Name) about.AddChild(Kit.Label(Loader.Version, null, 13, "Dim"));
            if (windows[name].FirstOrDefault() is ModWindow w0 && s_about.TryGetValue(w0.Title, out string? what)) about.AddChild(Kit.Label(what, null, 13));
            var newer = Updates.Newer.FirstOrDefault(n => n.Name == (name == Loader.Name ? "Loader" : name));
            if (newer.Name != null) about.AddChild(Kit.Label($"新版 {newer.Latest} 已发布", Kit.Link, 13));
            (string State, Color Color, string Detail) h = info != null ? Health(info) : ("", Kit.Good, "");
            if (h.State.Length > 0)
            {
                Label st = Kit.Label(h.State, h.Color, 13);
                if (h.Detail.Length > 0) { st.TooltipText = h.Detail; st.MouseFilter = Control.MouseFilterEnum.Pass; }
                about.AddChild(st);
                Button report = Kit.Btn("报告", () => BugReport.Open(name));
                report.TooltipText = "为此模组打开问题报告";
                about.AddChild(report);
            }

            bool first = true;
            foreach (ModWindow w in windows[name])
            {
                Button open = Kit.Btn(Kit.WindowTitle(w.Title), w.Press, action: true);
                open.CustomMinimumSize = new Vector2(220, 0);
                open.Alignment = HorizontalAlignment.Left;
                ModWindow win = w;
                Button key = KeyButton(() => win.KeyLabel.Length > 0 ? win.KeyLabel : "无快捷键", k => Hotkeys.Rebind(win, k));
                Button off = Kit.Btn("清除快捷键", () => Hotkeys.Rebind(win, KeyChord.None));
                off.Disabled = w.Key.IsNone;
                off.TooltipText = "移除该窗口的快捷键，仍可从这里打开。";

                var row = Kit.Row(open);
                if (first)
                {
                    row.AddChild(about);
                    first = false;
                }
                row.AddChild(Kit.Spacer());
                string clash = string.Join(", ", (Hotkeys.ClashesWithMenu(w) ? new[] { "模组菜单" } : Array.Empty<string>()).Concat(Hotkeys.Clashes(w).Select(o => o.Title)));
                if (clash.Length > 0) row.AddChild(Kit.Label("快捷键与以下冲突：" + clash, Kit.Gold, 13));
                row.AddChild(key);
                row.AddChild(off);
                col.AddChild(row);
            }
            // A mod with no window (or one that didn't load): its name, then the rest.
            if (first) col.AddChild(Kit.Row(Kit.Label(name, Kit.Parchment, 15), about));
            s_list.AddChild(card);
        }

        if (names.Count == 0)
            s_list.AddChild(Kit.Label("还没有模组。", null, 0, "Dim"));
    }

    // A button that, when clicked, waits for the next key press (with Ctrl/Shift/Alt/Cmd) and hands it over. Esc cancels.
    static Button KeyButton(Func<string> label, Action<KeyChord> set)
    {
        var b = new Button { Text = label(), CustomMinimumSize = new Vector2(110, 0), FocusMode = Control.FocusModeEnum.All };
        b.Pressed += () =>
        {
            StopListening();
            s_listening = b;
            s_onKey = set;
            Hotkeys.Capturing = true;
            b.Text = "请按快捷键…";
            b.GrabFocus();
        };
        b.GuiInput += e =>
        {
            if (s_listening != b || e is not InputEventKey { Pressed: true, Echo: false } k) return;
            b.AcceptEvent();
            Key code = k.Keycode != Key.None ? k.Keycode : k.PhysicalKeycode;
            if (code is Key.Ctrl or Key.Shift or Key.Alt or Key.Meta) return;   // wait for the real key
            Action<KeyChord>? apply = s_onKey;
            StopListening();
            if (code == Key.Escape) { b.Text = label(); return; }
            apply?.Invoke(new KeyChord(code, k.CtrlPressed, k.ShiftPressed, k.AltPressed, k.MetaPressed));
            b.Text = label();
        };
        b.FocusExited += () => { if (s_listening == b) { StopListening(); b.Text = label(); } };
        return b;
    }

    static void StopListening()
    {
        Button? was = s_listening;
        s_listening = null;
        s_onKey = null;
        // Release on the next frame so the key that was just pressed does not also trigger a window.
        Callable.From(() => Hotkeys.Capturing = false).CallDeferred();
        if (was != null && GodotObject.IsInstanceValid(was)) was.ReleaseFocus();
    }
}
