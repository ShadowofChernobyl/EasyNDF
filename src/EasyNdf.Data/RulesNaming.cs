using System.Buffers;
using System.Text.Json.Nodes;

namespace EasyNdf.Data;

/// <summary>Finds the rules that write certain names.</summary>
public static class RulesNaming
{
    /// <summary>
    /// For each of these names, the last rule of a mod that is on (no group heading) and has the name anywhere in its text;
    /// names no rule has are left out. Tuned for speed: all the names are looked for at once, first in each rule set's whole
    /// text, which one put away has at hand, and only a rule set that has one is gone through rule by rule. Going through
    /// every rule for each name held the window for 7 seconds with a large mod. Keep it that way when tidying.
    /// </summary>
    public static Dictionary<string, JsonNode> LastWith(Mod mod, IEnumerable<string> names)
    {
        var last = new Dictionary<string, JsonNode>(StringComparer.Ordinal);
        string[] wanted = [.. names.Where(name => name != "").Distinct(StringComparer.Ordinal)];
        if (wanted.Length == 0) return last;
        SearchValues<string> any = SearchValues.Create(wanted, StringComparison.Ordinal);
        foreach (ModPreset ruleSet in mod.Presets)
        {
            if (!ruleSet.RulesText().AsSpan().ContainsAny(any)) continue;
            foreach (JsonNode? rule in ruleSet.Rules)
            {
                if (rule is null || (string?)rule["Kind"] == "Group" || rule["Enabled"]?.GetValue<bool>() == false) continue;
                string text = rule.ToJsonString();
                for (int at = 0; text.AsSpan(at).IndexOfAny(any) is >= 0 and int hit; at += hit + 1)
                {
                    ReadOnlySpan<char> from = text.AsSpan(at + hit);
                    // more than one can start here: Ammo_X, and Ammo_X_HE
                    foreach (string name in wanted)
                        if (from.StartsWith(name, StringComparison.Ordinal)) last[name] = rule;
                }
            }
        }
        return last;
    }

    /// <summary>Whether a rule has a name in one of its texts, as a word of its own and not as a part of a longer name.</summary>
    public static bool Names(JsonNode? rule, string name) => rule switch
    {
        JsonObject its => its.Any(property => Names(property.Value, name)),
        JsonArray list => list.Any(item => Names(item, name)),
        JsonValue value when value.TryGetValue(out string? text) => IsWordIn(text, name),
        _ => false,
    };

    private static bool IsWordIn(string text, string name)
    {
        static bool IsPart(char letter) => char.IsAsciiLetterOrDigit(letter) || letter == '_';
        for (int at = text.IndexOf(name, StringComparison.Ordinal); at >= 0; at = text.IndexOf(name, at + 1, StringComparison.Ordinal))
            if ((at == 0 || !IsPart(text[at - 1])) && (at + name.Length == text.Length || !IsPart(text[at + name.Length]))) return true;
        return false;
    }
}
