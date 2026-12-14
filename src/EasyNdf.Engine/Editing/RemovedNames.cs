namespace EasyNdf.Engine.Editing;

/// <summary>A name in an exported file the game no longer has: a value name of a class, or a class.</summary>
/// <param name="Descriptor">The declaration it is in; the class itself for an unnamed one.</param>
/// <param name="Name">The value name, or the class.</param>
public sealed record RemovedName(string Descriptor, string Name);

/// <summary>The names a game's files no longer have: value names by their class, and classes.</summary>
public sealed record RemovedSet(IReadOnlyDictionary<string, IReadOnlySet<string>> Fields, IReadOnlySet<string> Classes)
{
    /// <summary>Nothing removed, as for a game before the update that took the names out.</summary>
    public static RemovedSet None { get; } = new(new Dictionary<string, IReadOnlySet<string>>(), new HashSet<string>());

    public bool IsEmpty => Fields.Count == 0 && Classes.Count == 0;
}

/// <summary>
/// Value names and classes WARNO took out, which stop mod generation when an exported file still writes them
/// ("Unknown property for 'TAmmunitionDescriptor': 'AffecteParNombre'", "Unknown class '…'"). The names come from a
/// list kept here, as the editor guide drops them once it follows the update; each is reported only when the game's own
/// files (base.zip) show it gone: the class is there but none of its objects writes the name, or the class is not
/// there at all. So a game before the update reports nothing.
/// </summary>
public static class RemovedNames
{
    /// <summary>The value names WARNO v217301 took out, by class.</summary>
    public static IReadOnlyDictionary<string, string[]> Fields { get; } = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["TAmmunitionDescriptor"] = ["AffecteParNombre", "MaxAccelerationGRU"],
        ["TUIMouseWidgetSelector_Attack"] = ["BlinkingInterval"],
        ["TUISpecificInGameReplayResource"] = ["HideRenderLayers", "HideUIKeyInterceptor", "VideoModeValue"],
        ["TUISpecificInGameResources"] = ["OptionManager"],
        ["TUISpecificOutGameResources"] = ["OptionManager"],
        ["TUISpecificStrategicResources"] = ["OptionManager"],
        ["TWorldInterfaceDescriptor"] = ["World3D"],
    };

    /// <summary>The classes WARNO v217301 took out.</summary>
    public static IReadOnlyList<string> Classes { get; } = ["TGDOperatorInteger", "TUnitEffectIncreaseSpecializedDetectionDescriptor"];

    /// <summary>
    /// Of <see cref="Fields"/> and <see cref="Classes"/>, those the game's files show gone. Only the texts holding one of
    /// the listed classes are read for their value names.
    /// </summary>
    /// <param name="gameTexts">The game's .ndf texts.</param>
    /// <param name="gameClasses">Every class the game's files use.</param>
    public static RemovedSet From(IEnumerable<string> gameTexts, IReadOnlySet<string> gameClasses)
    {
        var wanted = new HashSet<string>(Fields.Keys.Where(gameClasses.Contains), StringComparer.Ordinal);
        var used = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        if (wanted.Count > 0)
            foreach (string text in gameTexts)
                if (wanted.Any(type => text.Contains(type, StringComparison.Ordinal)))
                    Scan(text, (_, type, name, _) =>
                    {
                        if (!wanted.Contains(type)) return;
                        if (!used.TryGetValue(type, out HashSet<string>? names)) used[type] = names = new HashSet<string>(StringComparer.Ordinal);
                        names.Add(name);
                    }, null);
        var fields = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (string type in wanted)
        {
            HashSet<string> gone = [.. Fields[type].Where(name => !(used.TryGetValue(type, out HashSet<string>? names) && names.Contains(name)))];
            if (gone.Count > 0) fields[type] = gone;
        }
        // a class the game's files still use, or that is an older form of one of theirs (the renamed-class check's), is not reported here
        HashSet<string> classes = [.. Classes.Where(type => !gameClasses.Contains(type) && ExportValueCheck.RenamedAs(type, gameClasses) is null)];
        return new RemovedSet(fields, classes);
    }

    /// <summary>
    /// The removed names an exported text writes, in the order of the text, each once a declaration. A class the text
    /// declares itself is not reported. Tuned for speed: a text holding none of the names is not read further; keep it
    /// that way, as it runs on every exported file.
    /// </summary>
    public static List<RemovedName> Find(string text, RemovedSet removed)
    {
        var found = new List<RemovedName>();
        if (removed.IsEmpty) return found;
        bool holdsAny = removed.Classes.Any(type => text.Contains(type, StringComparison.Ordinal))
            || removed.Fields.Any(field => text.Contains(field.Key, StringComparison.Ordinal) && field.Value.Any(name => text.Contains(name, StringComparison.Ordinal)));
        if (!holdsAny) return found;
        var seen = new HashSet<(string, string)>();
        var declared = new HashSet<string>(StringComparer.Ordinal);
        Scan(text, (descriptor, type, name, _) =>
        {
            if (removed.Fields.TryGetValue(type, out IReadOnlySet<string>? names) && names.Contains(name) && seen.Add((descriptor, name)))
                found.Add(new RemovedName(descriptor, name));
        }, (descriptor, type) =>
        {
            if (removed.Classes.Contains(type) && seen.Add((descriptor, type))) found.Add(new RemovedName(descriptor, type));
        }, declared);
        found.RemoveAll(name => declared.Contains(name.Name));
        return found;
    }

    /// <summary>
    /// Reads a text's objects: each value name written in a class's brackets ("Name = …") with its declaration, class
    /// and place in the text, and each class an object is made of. Quoted texts and comments are passed over.
    /// </summary>
    internal static void Scan(string text, Action<string, string, string, int> onField, Action<string, string>? onClass, HashSet<string>? declared = null)
    {
        string blank = ExportValueCheck.Blanked(text);
        var stack = new List<string?>();
        string descriptor = "";
        string? lastWord = null;
        int length = blank.Length;
        for (int at = 0; at < length; at++)
        {
            char c = blank[at];
            if (char.IsLetter(c) || c == '_')
            {
                int start = at;
                while (at + 1 < length && (char.IsLetterOrDigit(blank[at + 1]) || blank[at + 1] == '_')) at++;
                // a name after a path (~/Name, $/A/Name) or a member (.Name) is a reference, not a word of its own
                char before = start > 0 ? blank[start - 1] : ' ';
                if (before is '/' or '.' or '$' or '~') { lastWord = null; continue; }
                string word = blank.Substring(start, at - start + 1);
                int next = at + 1;
                while (next < length && blank[next] is ' ' or '\t' or '\r' or '\n') next++;
                if (stack.Count == 0)
                {
                    // "Name is TClass", "template Name [", "unnamed TClass"
                    if (next + 2 <= length && blank.AsSpan(next).StartsWith("is") && (next + 2 == length || !char.IsLetterOrDigit(blank[next + 2])))
                    {
                        descriptor = word;
                        declared?.Add(word);
                    }
                    else if (lastWord == "template") declared?.Add(word);
                    else if (lastWord == "unnamed") descriptor = word;
                }
                else if (next < length && blank[next] == '=' && (next + 1 >= length || blank[next + 1] != '=') && stack[^1] is string type)
                    onField(descriptor, type, word, start);
                lastWord = word;
                continue;
            }
            switch (c)
            {
                case '(':
                    string? made = lastWord is { Length: > 1 } w && w[0] == 'T' && char.IsUpper(w[1]) && PrecededByWord(blank, at, w) ? w : null;
                    if (made is not null) onClass?.Invoke(descriptor == "" ? made : descriptor, made);
                    stack.Add(made);
                    break;
                case '[':
                case '{':
                    stack.Add(null);
                    break;
                case ')':
                case ']':
                case '}':
                    if (stack.Count > 0) stack.RemoveAt(stack.Count - 1);
                    if (stack.Count == 0 && c == ')') descriptor = "";
                    break;
            }
            if (!char.IsWhiteSpace(c)) lastWord = null;
        }
    }

    /// <summary>Whether only spaces stand between a word and the bracket at <paramref name="at"/>.</summary>
    private static bool PrecededByWord(string text, int at, string word)
    {
        int back = at - 1;
        while (back >= 0 && char.IsWhiteSpace(text[back])) back--;
        return back >= word.Length - 1 && string.CompareOrdinal(text, back - word.Length + 1, word, 0, word.Length) == 0;
    }
}
