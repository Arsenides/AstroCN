using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Astrolabe.Spyglass;

/// <summary>One line of an item's sources, uses or unlocks: what it is, its name, the skill it belongs to.</summary>
public sealed record Ref(string Type, string Id, string Name, string Skill, double? Min = null, double? Max = null, double? Chance = null);

public sealed record Entry(string Name, List<Ref> Sources, List<Ref> Uses, List<Ref> Unlocks);

/// <summary>
/// Item sources, uses and unlocks, from Astrolabe Tools when it runs on this PC, else the wiki's spyglass.json
/// (kept in mods\Spyglass for offline use, refreshed once a day).
/// </summary>
public sealed class Lookup
{
    public const string ToolsUrl = "http://127.0.0.1:5320/api/spyglass";
    public const string WikiUrl = "https://astrolabe-melvor.github.io/spyglass.json";

    public Dictionary<string, Entry> Items { get; } = new();
    /// <summary>What each recipe takes ("SmithingRecipe:X" to its items and amounts), worked out from every item's uses.</summary>
    public Dictionary<string, List<(string Item, string Name, double Qty)>> Ingredients { get; } = new();
    public string GameVersion { get; private set; } = "";

    static Lookup? s_data;
    static Task? s_loading;
    static bool s_force;

    /// <summary>Downloads the data again even if the copy here is recent (after a game update, say).</summary>
    public static void Refresh(string folder, Action<string> log)
    {
        s_force = true;
        Get(folder, log);
    }
    public static string State { get; private set; } = "未加载";

    /// <summary>The data if it is here already, without starting a download (for every item tooltip).</summary>
    public static Lookup? Loaded => s_data;

    /// <summary>The data if ready; starts loading it otherwise.</summary>
    public static Lookup? Get(string folder, Action<string> log)
    {
        if ((s_data != null && !s_force) || (s_loading != null && !s_loading.IsCompleted)) return s_data;
        string file = Path.Combine(folder, "spyglass.json");
        if (s_data == null && File.Exists(file)) s_data = Parse(File.ReadAllText(file), log);
        bool stale = s_force || s_data == null || DateTime.UtcNow - File.GetLastWriteTimeUtc(file) > TimeSpan.FromDays(1);
        s_force = false;
        if (!stale) { State = "就绪"; return s_data; }
        s_loading = Task.Run(async () =>
        {
            using var http = new HttpClient();
            foreach (string url in new[] { ToolsUrl, WikiUrl })
            {
                try
                {
                    State = url == ToolsUrl ? "正在询问星盘工具" : "正在从 Wiki 下载";
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(url == ToolsUrl ? 2 : 30));
                    string json = await http.GetStringAsync(url, cts.Token);
                    Lookup? got = Parse(json, log);
                    if (got == null) continue;
                    s_data = got;
                    Directory.CreateDirectory(folder);
                    File.WriteAllText(file, json);
                    State = "就绪";
                    return;
                }
                catch { }
            }
            State = s_data != null ? "就绪（离线副本）" : "无法下载物品数据";
        });
        return s_data;
    }

    static Lookup? Parse(string json, Action<string> log)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            var d = new Lookup { GameVersion = doc.RootElement.TryGetProperty("gameVersion", out var v) ? v.GetString() ?? "" : "" };
            foreach (JsonProperty item in doc.RootElement.GetProperty("items").EnumerateObject())
            {
                JsonElement o = item.Value;
                d.Items[item.Name] = new Entry(o.GetProperty("n").GetString() ?? item.Name, Rows(o, "s"), Rows(o, "u"), Rows(o, "r"));
            }
            foreach (var (id, e) in d.Items)
                foreach (Ref u in e.Uses)
                {
                    string key = $"{u.Type}:{u.Id}";
                    if (!d.Ingredients.TryGetValue(key, out var list)) d.Ingredients[key] = list = new();
                    list.Add((id, e.Name, u.Min ?? 1));
                }
            return d;
        }
        catch (Exception e) { log("物品数据无法解析：" + e.Message); return null; }
    }

    static double? Num(JsonElement row, int i) =>
        row.GetArrayLength() > i && row[i].ValueKind == JsonValueKind.Number ? row[i].GetDouble() : null;

    static List<Ref> Rows(JsonElement o, string key)
    {
        var list = new List<Ref>();
        if (!o.TryGetProperty(key, out JsonElement arr)) return list;
        foreach (JsonElement r in arr.EnumerateArray())
        {
            string S(int i) => r.GetArrayLength() > i && r[i].ValueKind == JsonValueKind.String ? r[i].GetString() ?? "" : "";
            // Sources: type, id, name, skill, min, max, chance. Uses: type, id, name, skill, qty.
            list.Add(key == "s" ? new Ref(S(0), S(1), S(2), S(3), Num(r, 4), Num(r, 5), Num(r, 6))
                : key == "u" ? new Ref(S(0), S(1), S(2), S(3), Num(r, 4))
                : new Ref(S(0), S(1), S(2), S(3)));
        }
        return list;
    }

    /// <summary>Whether a line is a recipe in one of the making skills.</summary>
    public static bool IsMade(Ref r) => r.Type is "ArtisanRecipe" or "SmithingRecipe" or "CookingRecipe" or "FletchingRecipe"
        or "CraftingRecipe" or "HerbloreRecipe" or "RunecraftingRecipe";

    static readonly Dictionary<string, string> s_skills = new()
    {
        ["Agility"] = "灵巧", ["Astrology"] = "星象学", ["Attack"] = "攻击", ["Beastcrafting"] = "猎物加工",
        ["Combat"] = "战斗", ["CompletionLog"] = "完成日志", ["Cooking"] = "烹饪", ["Crafting"] = "制造",
        ["Defence"] = "防御", ["Farming"] = "农务", ["Firemaking"] = "生火", ["Fishing"] = "钓鱼",
        ["Fletching"] = "弓匠", ["Herblore"] = "草药学", ["Hitpoints"] = "生命值", ["Hunting"] = "狩猎",
        ["Magic"] = "魔法", ["Mining"] = "采矿", ["Prayer"] = "祝祭", ["Quests"] = "任务", ["Ranching"] = "畜牧",
        ["Ranged"] = "远程", ["Runecrafting"] = "符文锻造", ["Shop"] = "商店", ["Slayer"] = "屠杀者",
        ["Smithing"] = "锻造", ["Strength"] = "力量", ["Summoning"] = "召唤", ["Thieving"] = "扒窃",
        ["Woodcutting"] = "伐木",
    };

    /// <summary>The Chinese name of a skill from the item data (the data keeps English skill names).</summary>
    public static string SkillZh(string skill) => s_skills.TryGetValue(skill, out string? zh) ? zh : skill;

    /// <summary>A plain word for the kind of thing a line is.</summary>
    public static string Kind(Ref r) => r.Type switch
    {
        "Enemy" => "怪物掉落",
        "Dungeon" => "地牢",
        "Item" => "开启自",
        "ShopPurchase" => "商店",
        "Quest" => "任务奖励",
        _ when IsMade(r) => "用" + (r.Skill.Length > 0 ? SkillZh(r.Skill) : "技能") + "制作",
        _ when r.Type.EndsWith("Recipe") || r.Type.EndsWith("Enclosure") || r.Type.EndsWith("Distraction") => r.Skill.Length > 0 ? SkillZh(r.Skill) : r.Type,
        _ => r.Skill.Length > 0 ? SkillZh(r.Skill) : r.Type,
    };
}
