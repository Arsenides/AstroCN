using System;
using Godot;
using MelvorModLoader;
using Astrolabe.UI;

namespace Astrolabe.Chart;

/// <summary>
/// Astrolabe Chart: a combat simulator that runs the game's own combat on hidden copies of your character, to rank
/// fights, compare setups and find the best gear for a fight. Other mods ask it questions through messages:
///   "chart.upgrade" ("item id", "target key" or "", Action&lt;bool, string, string&gt; reply): is wearing the item
///                   better? Replies (yes, slot id it is best in, words).
///   "chart.rates"   ("target key" or "", Action&lt;double, double, double, string&gt; reply): kills, style XP, deaths an hour.
///   "chart.prayers" ("target key" or "", Action&lt;string, string&gt; reply): the best prayers for the fight with the gear
///                   worn now. Replies ("slot id=prayer id;..." or "", words).
///   "chart.food"    ("target key" or "", bool choose, Action&lt;string, double, string&gt; reply): food eaten an hour with
///                   the food selected now; with choose, also the best food you have for the fight. Replies (food id
///                   or "" for as it is, eaten an hour, words).
///   "chart.open"    ("target key" or null): opens the window on that fight.
/// </summary>
public sealed class ChartMod : IMod
{
    ChartService? _s;
    ChartWindow? _window;
    ModWindow? _entry;

    public void OnLoad(ModContext ctx)
    {
        _s = new ChartService(ctx.Directory, ctx.Log);
        _entry = ctx.AddWindow("Chart", Toggle, Key.F2);
        _entry.Changed += () => _window?.SetKeyLabel(_entry.KeyLabel);
        Messages.Subscribe("chart.upgrade", d =>
        {
            if (d is ValueTuple<string, string, Action<bool, string, string>> (string item, string target, var reply)) _s.AskUpgrade(item, target, reply);
        });
        Messages.Subscribe("chart.rates", d =>
        {
            if (d is ValueTuple<string, Action<double, double, double, string>> (string target, var reply)) _s.AskRates(target, reply);
        });
        Messages.Subscribe("chart.prayers", d =>
        {
            if (d is ValueTuple<string, Action<string, string>> (string target, var reply)) _s.AskPrayers(target, reply);
        });
        Messages.Subscribe("chart.food", d =>
        {
            if (d is ValueTuple<string, bool, Action<string, double, string>> (string target, bool choose, var reply)) _s.AskFood(target, choose, reply);
        });
        Messages.Subscribe("chart.open", _ => { Ensure(); _window!.Open(); });
        ctx.Frame += () =>
        {
            try { _s.Tick(KitGame.Current); }
            catch (Exception e) { ctx.Log("Tick failed: " + e.Message); }
        };
        ctx.Log("Ready. F2 opens Chart.");
    }

    void Ensure()
    {
        if (_window != null) return;
        _window = new ChartWindow(_s!);
        _window.SetKeyLabel(_entry!.KeyLabel);
    }

    void Toggle()
    {
        Ensure();
        _window!.Toggle();
    }
}
