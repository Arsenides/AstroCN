using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Astrolabe.Course;

/// <summary>Reads a queue file, also one a newer Course wrote.</summary>
static class QueueFile
{
    /// <summary>
    /// The queue in <paramref name="json"/>. A goal or choice this version doesn't know makes its step unreadable, and
    /// an option with such a value too: only those are left out (<paramref name="lost"/> names them, "" when nothing
    /// was), instead of the whole queue and every option. Throws when the text isn't a queue at all.
    /// </summary>
    public static QueueState? Read(string json, JsonSerializerOptions options, out string lost)
    {
        lost = "";
        try { return JsonSerializer.Deserialize<QueueState>(json, options); }
        catch (JsonException) { }

        if (JsonNode.Parse(json) is not JsonObject root) throw new JsonException("not a queue");
        var clean = new JsonObject();
        var left = new List<string>();
        int steps = 0;
        foreach (var (name, value) in root)
        {
            if (name == nameof(QueueState.Steps) && value is JsonArray list)
            {
                var kept = new JsonArray();
                foreach (JsonNode? step in list)
                    if (step != null && Fits<Step>(step, options)) kept.Add(step.DeepClone());
                    else steps++;
                clean[name] = kept;
            }
            else if (Fits<QueueState>(new JsonObject { [name] = value?.DeepClone() }, options)) clean[name] = value?.DeepClone();
            else left.Add($"the setting {name}");
        }
        if (steps > 0) left.Insert(0, steps == 1 ? "1 step" : $"{steps} steps");
        lost = string.Join(", ", left);
        return clean.Deserialize<QueueState>(options);
    }

    static bool Fits<T>(JsonNode node, JsonSerializerOptions options)
    {
        try { node.Deserialize<T>(options); return true; }
        catch (JsonException) { return false; }
    }
}
