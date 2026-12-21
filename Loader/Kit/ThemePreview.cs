using Godot;

namespace Astrolabe.UI;

/// <summary>Every kit control in one window, for checking the look in game (Mods menu > Theme preview).</summary>
static class ThemePreview
{
    static KitWindow? s_win;

    public static void Toggle()
    {
        s_win ??= Build();
        s_win.Toggle();
    }

    static KitWindow Build()
    {
        var w = new KitWindow("Theme preview", "模组窗口的外观", new Vector2(720, 0));
        w.HeaderExtras.AddChild(Kit.Btn("标题栏按钮", () => { }));

        w.Body.AddChild(Kit.Heading("标题使用游戏自带的粗体字"));
        w.Body.AddChild(Kit.Label("正文使用游戏自带的字体，模组窗口与游戏其余界面风格一致。"));
        w.Body.AddChild(Kit.Label("暗色文字用于提示与次要信息。", variation: "Dim"));
        w.Body.AddChild(Kit.Row(
            Kit.Label("良好", Kit.Good), Kit.Label("警告", Kit.Bad), Kit.Label("金色", Kit.Gold), Kit.Label("链接", Kit.Link)));

        w.Body.AddChild(new HSeparator());
        var disabled = Kit.Btn("已禁用", () => { });
        disabled.Disabled = true;
        w.Body.AddChild(Kit.Row(Kit.Btn("按钮", () => { }), Kit.Btn("操作按钮", () => { }, action: true), disabled));

        var field = new LineEdit { PlaceholderText = "搜索仓库…", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var pick = new OptionButton();
        pick.AddItem("伐木");
        pick.AddItem("钓鱼");
        pick.AddItem("采矿");
        w.Body.AddChild(Kit.Row(field, pick, new CheckBox { Text = "复选框" }));

        var card = new PanelContainer { ThemeTypeVariation = "Card" };
        var inner = new VBoxContainer();
        inner.AddChild(Kit.Label("卡片", Kit.Parchment, 16, "Heading"));
        inner.AddChild(Kit.Label("卡片用于给行分组，类似游戏里的提示面板。", variation: "Dim"));
        card.AddChild(inner);
        w.Body.AddChild(card);
        return w;
    }
}
