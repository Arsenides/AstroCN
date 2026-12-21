using System;
using System.IO;
using System.Linq;
using System.Text;
using Godot;
using Astrolabe.UI;

namespace MelvorModLoader;

/// <summary>
/// Mods menu > Report a bug. Puts together what a bug report needs (versions, which mods loaded, errors, the end of
/// the log) with the player's own words, then copies it, saves it, or opens a GitHub issue to paste it into.
/// Nothing is sent anywhere by itself.
/// </summary>
static class BugReport
{
    // What pastes in the browser: Cmd+V on a Mac.
    static string PasteKey => OS.GetName() == "macOS" ? "Cmd+V" : "Ctrl+V";

    const int LogLines = 300;
    static KitWindow? s_win;
    static OptionButton s_mod = null!;
    static TextEdit s_what = null!;
    static CheckBox s_log = null!;
    static Label s_note = null!;
    static TextEdit s_preview = null!;
    static Button s_previewBtn = null!;

    public static void Open(string mod = "")
    {
        if (s_win == null) Build();
        s_mod.Clear();
        s_mod.AddItem("不确定 / 加载器");
        foreach (ModInfo m in Loader.Mods.OrderBy(m => m.Name)) s_mod.AddItem(m.Name);
        int pick = Enumerable.Range(0, s_mod.ItemCount).FirstOrDefault(i => s_mod.GetItemText(i) == mod);
        // Default to a mod that hit errors this session, if there is one.
        if (pick == 0 && Loader.Mods.FirstOrDefault(m => m.Errors > 0 || m.Failed.Length > 0) is { } bad)
            pick = Enumerable.Range(0, s_mod.ItemCount).FirstOrDefault(i => s_mod.GetItemText(i) == bad.Name);
        s_mod.Select(pick);
        s_note.Text = "";
        if (s_preview.Visible) ShowPreview();
        s_win!.Open();
    }

    static void Build()
    {
        s_win = new KitWindow("Report a bug", "在你粘贴之前不会发送任何内容", new Vector2(620, 0), 72);
        s_win.Body.AddChild(Kit.Row(Kit.Label("哪个模组：", null, 0, "Dim"), s_mod = new OptionButton { CustomMinimumSize = new Vector2(220, 0) }));

        s_win.Body.AddChild(Kit.Label("发生了什么，你期望的结果是什么。能复现问题的步骤最有帮助。", null, 13, "Dim"));
        s_what = new TextEdit
        {
            CustomMinimumSize = new Vector2(580, 160),
            WrapMode = TextEdit.LineWrappingMode.Boundary,
            PlaceholderText = "示例：我在航线里排了「跳跃3：高级路径」，结果它跑的是「简单路径」。",
        };
        s_win.Body.AddChild(s_what);

        s_log = new CheckBox { Text = $"附带日志末尾（{LogLines} 行）。用户名与主目录会被隐去。", ButtonPressed = true };
        s_win.Body.AddChild(s_log);

        Button issue = Kit.Btn("复制并打开 GitHub Issue", OpenIssue, action: true);
        issue.TooltipText = "复制报告，并在 GitHub 上打开新 Issue。将其粘贴到描述中（" + PasteKey + "）。需要免费的 GitHub 账号。";
        Button copy = Kit.Btn("复制报告", () => { DisplayServer.ClipboardSet(Build(true)); s_note.Text = "已复制。粘贴到你要反馈的地方（Discord、GitHub）。"; });
        Button save = Kit.Btn("保存为文件", Save);
        save.TooltipText = "写入 mods 目录下的 bug-reports 文件夹并打开它。";
        s_previewBtn = Kit.Btn("预览", TogglePreview);
        s_previewBtn.TooltipText = "显示将要复制的完整报告，包括日志。";
        s_win.Body.AddChild(Kit.Row(issue, copy, save, Kit.Spacer(), s_previewBtn));

        // The report exactly as Copy gives it; follows the mod, the log box and your text (once you click out of it) while shown.
        s_preview = new TextEdit
        {
            Editable = false,
            Visible = false,
            CustomMinimumSize = new Vector2(580, 240),
            WrapMode = TextEdit.LineWrappingMode.Boundary,
        };
        s_win.Body.AddChild(s_preview);
        s_what.FocusExited += () => { if (s_preview.Visible) ShowPreview(); };
        s_log.Toggled += _ => { if (s_preview.Visible) ShowPreview(); };
        s_mod.ItemSelected += _ => { if (s_preview.Visible) ShowPreview(); };

        s_note = Kit.Label("", Kit.Good, 13);
        s_note.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        s_note.CustomMinimumSize = new Vector2(580, 0);
        s_win.Body.AddChild(s_note);
        s_win.CloseText = "关闭";
    }

    static void TogglePreview()
    {
        if (s_preview.Visible)
        {
            s_preview.Visible = false;
            s_previewBtn.Text = "预览";
            s_win!.SetPage("");   // back to the size without it (or the size you dragged it to)
            return;
        }
        s_preview.Visible = true;
        s_previewBtn.Text = "收起预览";
        ShowPreview();
        s_win!.SetPage("preview");   // its own size while the preview shows
    }

    static void ShowPreview()
    {
        string report = Build(true);
        s_preview.Text = report;
        s_note.Text = $"共 {report.Length:N0} 个字符。";
    }

    static string Mod => s_mod.Selected <= 0 ? "Loader" : s_mod.GetItemText(s_mod.Selected);

    // Proton passes its own variables through to the game; Steam sets SteamDeck=1 on the Deck.
    static string Where()
    {
        static bool Has(string v) => !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable(v));
        string s = "";
        if (System.OperatingSystem.IsWindows() && (Has("STEAM_COMPAT_DATA_PATH") || Has("WINEPREFIX"))) s += " (Proton)";
        if (System.Environment.GetEnvironmentVariable("SteamDeck") == "1") s += " (Steam Deck)";
        return s;
    }

    static string Build(bool withLog)
    {
        var b = new StringBuilder();
        string what = s_what.Text.Trim();
        b.AppendLine("### What happened").AppendLine(what.Length > 0 ? what : "(not filled in)").AppendLine();
        b.AppendLine("### Versions");
        b.AppendLine($"- Mod: {Mod}");
        b.AppendLine($"- {Loader.Name} {Loader.Version}");
        b.AppendLine($"- Game {GameWatch.Version}{(GameWatch.UpdatedFrom.Length > 0 ? $" (updated from {GameWatch.UpdatedFrom} this session)" : "")}");
        b.AppendLine($"- {OS.GetName()} {OS.GetVersion()}{Where()}, .NET {System.Environment.Version}");
        b.AppendLine().AppendLine("### Mods");
        foreach (ModInfo m in Loader.Mods.OrderBy(m => m.Name))
        {
            string state = m.Failed.Length > 0 ? "did not load: " + m.Failed
                : m.Stopped ? $"paused after errors ({m.Errors}): {m.LastError}"
                : m.Errors > 0 ? $"{m.Errors} error(s), last: {m.LastError}"
                : "ok";
            b.AppendLine($"- {m.Name} {m.Version}: {state}");
            if (m.Missing.Count > 0) b.AppendLine($"  - missing in this game version: {string.Join("; ", m.Missing.Take(12))}");
        }
        if (withLog && s_log.ButtonPressed)
        {
            b.AppendLine().AppendLine("### Log (end)").AppendLine("```");
            try
            {
                string[] lines = File.ReadAllLines(Log.FilePath);
                foreach (string l in lines.Skip(Math.Max(0, lines.Length - LogLines))) b.AppendLine(Private(l));
            }
            catch (Exception e) { b.AppendLine("(could not read the log: " + e.Message + ")"); }
            b.AppendLine("```");
        }
        return b.ToString();
    }

    // C:\Users\Ian\... -> %USERPROFILE%\...; on Linux /home/ian/... -> ~/... (Proton logs show it as Z:\home\ian\...).
    static string Private(string line)
    {
        string home = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        bool windows = System.OperatingSystem.IsWindows();
        if (home.Length > 3)
        {
            line = line.Replace(home, windows ? "%USERPROFILE%" : "~", windows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            if (!windows) line = line.Replace("Z:" + home.Replace('/', '\\'), "~", StringComparison.OrdinalIgnoreCase);
        }
        string user = System.Environment.UserName;
        if (user.Length > 2)
        {
            line = line.Replace("\\" + user + "\\", "\\%USERNAME%\\", StringComparison.OrdinalIgnoreCase);
            line = line.Replace("/" + user + "/", "/%USERNAME%/", StringComparison.OrdinalIgnoreCase);
        }
        return line;
    }

    static void OpenIssue()
    {
        DisplayServer.ClipboardSet(Build(true));
        string first = s_what.Text.Trim().Split('\n')[0];
        string title = $"[{Mod}] " + (first.Length > 0 ? (first.Length > 70 ? first[..67] + "..." : first) : "Bug report");
        // The report goes on the clipboard: logs are too long for a link.
        string body = $"Paste the report from Astrolabe here ({PasteKey}). Screenshots help too.\n\n";
        OS.ShellOpen($"https://github.com/Astrolabe-Melvor/loader/issues/new?title={Uri.EscapeDataString(title)}&body={Uri.EscapeDataString(body)}");
        s_note.Text = "报告已复制。在打开的 GitHub 页面中，点击描述框并按 " + PasteKey + " 粘贴。";
    }

    static void Save()
    {
        try
        {
            string dir = Path.Combine(Startup.ModsFolder, "bug-reports");
            Directory.CreateDirectory(dir);
            string file = Path.Combine(dir, $"{DateTime.Now:yyyy-MM-dd_HHmmss}_{Mod}.md");
            File.WriteAllText(file, Build(true));
            OS.ShellOpen(dir);
            s_note.Text = "已保存 " + Path.GetFileName(file) + "。";
        }
        catch (Exception e) { s_note.Text = "无法保存：" + e.Message; }
    }
}
