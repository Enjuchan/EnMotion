namespace EnMotion.Core;

/// <summary>Eine installierte Mod, gefuehrt ueber ihr Verzeichnis (eindeutig); der Name ist nur die Anzeige.</summary>
public sealed record ModRef(string Directory, string Name);

/// <summary>
/// Welche Mod welche Emotes und welche Posen aendert und in welcher Option, aus den Changed Items und den Dateien
/// der Mods gebaut. Der Aufbau kostet einen Penumbra-Aufruf und das Lesen der Dateien je Mod, deshalb wird der Index
/// nur bei Penumbra-Ereignissen neu gebaut und dann gelesen.
/// </summary>
public sealed class ModIndex
{
    private const string Prefix = "Emote: ";

    private readonly Dictionary<string, List<ModRef>> modsByEmote = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly Dictionary<string, List<string>> emotesByMod = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<VariantEntry>> variantsByEmote = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly Dictionary<Variant, List<string>> emotesByVariant = [];
    private readonly Dictionary<string, ModLayout> layouts = new(StringComparer.Ordinal);
    private readonly Dictionary<PoseRef, List<VariantEntry>> variantsByPose = [];
    private readonly Dictionary<Variant, List<PoseRef>> posesByVariant = [];
    private readonly List<VariantEntry> poseEntries = [];
    private readonly Dictionary<Stance, List<StanceVariant>> variantsByStance = [];

    public static ModIndex Empty { get; } = new();

    /// <summary>Baut den Index; Eintraege ohne den Praefix "Emote: " (Gegenstaende, Aktionen) zaehlen nicht.</summary>
    public static ModIndex Build(IEnumerable<(ModRef Mod, IEnumerable<string> ChangedItems)> mods) =>
        Build(mods, null, null);

    /// <param name="mods">Mods mit ihren Changed Items.</param>
    /// <param name="layoutOf">Dateien einer Mod; null heisst unbekannt, dann gilt die Mod als Ganzes als Variante.</param>
    /// <param name="emotesOfKey">Emote-Namen zu einem ActionTimeline-Schluessel (klein).</param>
    public static ModIndex Build(
        IEnumerable<(ModRef Mod, IEnumerable<string> ChangedItems)> mods,
        Func<ModRef, ModLayout?>? layoutOf,
        Func<string, IEnumerable<string>>? emotesOfKey)
    {
        var index = new ModIndex();
        var order = new List<ModRef>();
        var all = mods.Select(m => (m.Mod, Items: m.ChangedItems.ToList())).ToList();

        foreach (var (mod, items) in all)
        {
            foreach (var item in items)
            {
                if (!item.StartsWith(Prefix, StringComparison.Ordinal))
                    continue;

                var emote = item[Prefix.Length..].Trim();
                if (emote.Length == 0)
                    continue;

                if (!index.modsByEmote.TryGetValue(emote, out var forEmote))
                    index.modsByEmote[emote] = forEmote = [];

                if (!forEmote.Contains(mod))
                    forEmote.Add(mod);

                if (!index.emotesByMod.TryGetValue(mod.Directory, out var forMod))
                    index.emotesByMod[mod.Directory] = forMod = [];

                if (!forMod.Contains(emote, StringComparer.CurrentCultureIgnoreCase))
                    forMod.Add(emote);

                if (!order.Contains(mod))
                    order.Add(mod);
            }
        }

        index.BuildVariants(order, layoutOf, emotesOfKey);
        index.BuildPoses(all.Select(m => m.Mod).ToList(), layoutOf, emotesOfKey);
        return index;
    }

    private void BuildVariants(List<ModRef> mods, Func<ModRef, ModLayout?>? layoutOf, Func<string, IEnumerable<string>>? emotesOfKey)
    {
        // Je Mod: welche Emotes die Standarddateien und jede Option aendern (nur Emotes, die Penumbra fuer die Mod meldet).
        var maps = new Dictionary<string, (HashSet<string> Default, List<(OptionGroup Group, ModOption Option, HashSet<string> Emotes)> Options)>();

        foreach (var mod in mods)
        {
            var layout = layoutOf?.Invoke(mod);
            if (layout is null || emotesOfKey is null)
                continue;

            layouts[mod.Directory] = layout;
            var own = new HashSet<string>(emotesByMod[mod.Directory], StringComparer.CurrentCultureIgnoreCase);

            HashSet<string> Names(IEnumerable<string> paths) => EmoteNamesOf(paths, own, emotesOfKey);

            var options = new List<(OptionGroup, ModOption, HashSet<string>)>();
            foreach (var group in layout.Groups)
                foreach (var option in group.Options)
                    options.Add((group, option, Names(option.Paths)));

            maps[mod.Directory] = (Names(layout.DefaultPaths), options);
        }

        foreach (var (emote, emoteMods) in modsByEmote)
        {
            var entries = new List<VariantEntry>();

            void Add(Variant variant, int groupPriority = 0, int optionPriority = 0)
            {
                entries.Add(new VariantEntry(variant, entries.Count, groupPriority, optionPriority));

                if (!emotesByVariant.ContainsKey(variant))
                    emotesByVariant[variant] = [];
            }

            foreach (var mod in emoteMods)
            {
                if (!maps.TryGetValue(mod.Directory, out var map))
                {
                    Add(new Variant(mod));
                    continue;
                }

                var found = map.Options.Where(o => o.Emotes.Contains(emote)).ToList();
                var inDefault = map.Default.Contains(emote);

                // Greift die Zuordnung nicht, bleibt die Mod als Ganzes waehlbar.
                if (found.Count == 0 && !inDefault)
                {
                    Add(new Variant(mod));
                    continue;
                }

                if (inDefault)
                    Add(new Variant(mod));

                foreach (var (group, option, _) in found)
                    Add(new Variant(mod, group.Name, option.Name), group.Priority, option.Priority);
            }

            variantsByEmote[emote] = entries;
        }

        // Weitere Emotes je Variante: bei Optionen und bei Standarddateien die, die sie aendern; sonst alle der Mod.
        foreach (var variant in emotesByVariant.Keys.ToList())
        {
            var all = emotesByMod[variant.Mod.Directory];
            var list = all;

            if (maps.TryGetValue(variant.Mod.Directory, out var map))
            {
                var set = variant.IsOption
                    ? map.Options.FirstOrDefault(o => o.Group.Name == variant.Group && o.Option.Name == variant.Option).Emotes
                    : map.Default;

                if (set is { Count: > 0 })
                    list = all.Where(set.Contains).ToList();
            }

            emotesByVariant[variant] = list;
        }
    }

    private static HashSet<string> EmoteNamesOf(IEnumerable<string> paths, HashSet<string> own, Func<string, IEnumerable<string>> emotesOfKey)
    {
        var set = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (var path in paths)
        {
            if (EmotePaths.KeyOf(path) is { } key)
                set.UnionWith(emotesOfKey(key).Where(own.Contains));
        }

        return set;
    }

    /// <summary>
    /// Posen-Varianten: Penumbra meldet Posen nicht als Changed Items, deshalb zaehlen hier die Dateien aller
    /// uebergebenen Mods, unabhaengig davon, ob sie Emotes aendern.
    /// </summary>
    private void BuildPoses(List<ModRef> mods, Func<ModRef, ModLayout?>? layoutOf, Func<string, IEnumerable<string>>? emotesOfKey)
    {
        if (layoutOf is null)
            return;

        foreach (var mod in mods)
        {
            if (!layouts.TryGetValue(mod.Directory, out var layout))
            {
                layout = layoutOf(mod);
                if (layout is null)
                    continue;

                layouts[mod.Directory] = layout;
            }

            var own = emotesByMod.TryGetValue(mod.Directory, out var emotes)
                ? new HashSet<string>(emotes, StringComparer.CurrentCultureIgnoreCase)
                : null;

            void Add(Variant variant, IReadOnlyList<string> paths, int groupPriority, int optionPriority)
            {
                var poses = paths
                    .Select(PosePaths.Of)
                    .Where(p => p.HasValue)
                    .Select(p => p!.Value)
                    .Distinct()
                    .OrderBy(p => p.Stance)
                    .ThenBy(p => p.Index)
                    .ToList();

                if (poses.Count == 0 || posesByVariant.ContainsKey(variant))
                    return;

                var entry = new VariantEntry(variant, poseEntries.Count, groupPriority, optionPriority);
                poseEntries.Add(entry);
                posesByVariant[variant] = poses;

                foreach (var pose in poses)
                {
                    if (!variantsByPose.TryGetValue(pose, out var list))
                        variantsByPose[pose] = list = [];

                    list.Add(entry);
                }

                if (own is not null && emotesOfKey is not null && !emotesByVariant.ContainsKey(variant))
                    emotesByVariant[variant] = EmoteNamesOf(paths, own, emotesOfKey).ToList();
            }

            Add(new Variant(mod), layout.DefaultPaths, 0, 0);

            foreach (var group in layout.Groups)
                foreach (var option in group.Options)
                    Add(new Variant(mod, group.Name, option.Name), option.Paths, group.Priority, option.Priority);
        }

        foreach (var stance in Enum.GetValues<Stance>())
        {
            var list = poseEntries
                .Select(e => new StanceVariant(e, posesByVariant[e.Variant].Where(p => p.Stance == stance && p.Index >= 1).ToList()))
                .Where(v => v.Poses.Count > 0)
                .ToList();

            if (list.Count > 0)
                variantsByStance[stance] = list;
        }
    }

    /// <summary>Alle Emote-Namen, die mindestens eine installierte Mod aendert.</summary>
    public IEnumerable<string> EmoteNames => modsByEmote.Keys;

    /// <summary>Die Mods, die das Emote aendern, in der Reihenfolge der Eingabe.</summary>
    public IReadOnlyList<ModRef> ModsOf(string emote) =>
        modsByEmote.TryGetValue(emote, out var list) ? list : [];

    /// <summary>Die Emotes, die die Mod aendert.</summary>
    public IReadOnlyList<string> EmotesOf(string directory) =>
        emotesByMod.TryGetValue(directory, out var list) ? list : [];

    /// <summary>Die waehlbaren Varianten eines Emotes, nach Mods geordnet.</summary>
    public IReadOnlyList<VariantEntry> VariantsOf(string emote) =>
        variantsByEmote.TryGetValue(emote, out var list) ? list : [];

    /// <summary>Die Emotes, die diese Variante aendert (einschliesslich des gewaehlten).</summary>
    public IReadOnlyList<string> EmotesOf(Variant variant) =>
        emotesByVariant.TryGetValue(variant, out var list) ? list : [];

    /// <summary>Die Optionen der Mod, die das Emote aendern (Gruppe, Option).</summary>
    public IEnumerable<(string Group, string Option)> OptionsOf(string directory, string emote) =>
        VariantsOf(emote)
            .Where(e => e.Variant.IsOption && e.Variant.Mod.Directory == directory)
            .Select(e => (e.Variant.Group!, e.Variant.Option!));

    /// <summary>Die gelesenen Dateien der Mod oder null.</summary>
    public ModLayout? LayoutOf(string directory) => layouts.GetValueOrDefault(directory);

    /// <summary>Die Varianten genau dieser Pose, nach Mods in der Reihenfolge der Eingabe.</summary>
    public IReadOnlyList<VariantEntry> VariantsOf(PoseRef pose) =>
        variantsByPose.TryGetValue(pose, out var list) ? list : [];

    /// <summary>Die Posen, die diese Variante aendert, nach Haltung und Index.</summary>
    public IReadOnlyList<PoseRef> PosesOf(Variant variant) =>
        posesByVariant.TryGetValue(variant, out var list) ? list : [];

    /// <summary>Die Mods, die diese Pose aendern.</summary>
    public IReadOnlyList<ModRef> ModsOf(PoseRef pose) =>
        VariantsOf(pose).Select(e => e.Variant.Mod).Distinct().ToList();

    /// <summary>Alle Posen-Varianten der Haltung ab Index 1, je mit ihren Posen in dieser Haltung.</summary>
    public IReadOnlyList<StanceVariant> StanceVariantsOf(Stance stance) =>
        variantsByStance.TryGetValue(stance, out var list) ? list : [];

    /// <summary>Die Mods hinter <see cref="StanceVariantsOf"/>.</summary>
    public IReadOnlyList<ModRef> ModsOfStance(Stance stance) =>
        StanceVariantsOf(stance).Select(v => v.Entry.Variant.Mod).Distinct().ToList();

    /// <summary>Alle Mods, die ein Emote oder eine Pose aendern.</summary>
    public IReadOnlyList<ModRef> AllMods =>
        modsByEmote.Values.SelectMany(l => l)
            .Concat(poseEntries.Select(e => e.Variant.Mod))
            .Distinct()
            .ToList();

    /// <summary>
    /// Die uebergebenen Mods und alle, die mit einer von ihnen mindestens ein Emote oder eine Pose gemeinsam
    /// aendern. Nur gegen diese kann eine von ihnen per Prioritaet gewinnen; der Index genuegt, Penumbra wird nicht gefragt.
    /// </summary>
    public IReadOnlyList<ModRef> RelatedMods(IEnumerable<ModRef> mods)
    {
        var start = mods.ToHashSet();
        var emotes = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var poses = new HashSet<PoseRef>();

        foreach (var (variant, list) in emotesByVariant)
        {
            if (start.Contains(variant.Mod))
                emotes.UnionWith(list);
        }

        foreach (var (variant, list) in posesByVariant)
        {
            if (start.Contains(variant.Mod))
                poses.UnionWith(list);
        }

        var related = new HashSet<ModRef>(start);
        foreach (var e in emotes)
            related.UnionWith(ModsOf(e));
        foreach (var p in poses)
            related.UnionWith(ModsOf(p));

        return related.ToList();
    }

    /// <summary>
    /// Welche Emotes und Posen die Mod mit diesen gewaehlten Optionen aendert: die Standarddateien und jede
    /// gewaehlte Option, soweit sie dem Index bekannt sind.
    /// </summary>
    public (IReadOnlySet<string> Emotes, IReadOnlySet<PoseRef> Poses) ChangedBy(
        ModRef mod, IReadOnlyDictionary<string, IReadOnlyList<string>> options)
    {
        var emotes = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        var poses = new HashSet<PoseRef>();

        void Add(Variant variant)
        {
            emotes.UnionWith(EmotesOf(variant));
            poses.UnionWith(PosesOf(variant));
        }

        Add(new Variant(mod));

        foreach (var (group, selected) in options)
        {
            foreach (var option in selected)
                Add(new Variant(mod, group, option));
        }

        return (emotes, poses);
    }

    /// <summary>Anzahl der Varianten mit mindestens einer Pose; fuer die Logzeile.</summary>
    public int PoseVariantCount => poseEntries.Count;

    /// <summary>Anzahl der Posen, die mindestens eine Variante aendert; fuer die Logzeile.</summary>
    public int PoseCount => variantsByPose.Count;

    /// <summary>Anzahl der Mods mit mindestens einer Posen-Variante; fuer die Logzeile.</summary>
    public int PoseModCount => poseEntries.Select(e => e.Variant.Mod).Distinct().Count();

    /// <summary>Die Optionen der Mod, die das Ziel einer Wahl aendern (Gruppe, Option).</summary>
    public IEnumerable<(string Group, string Option)> OptionsOf(string directory, ChoiceTarget target) =>
        target.Pose is { } pose
            ? VariantsOf(pose)
                .Where(e => e.Variant.IsOption && e.Variant.Mod.Directory == directory)
                .Select(e => (e.Variant.Group!, e.Variant.Option!))
            : OptionsOf(directory, target.EmoteName);
}

/// <summary>Eine Posen-Variante mit den Posen einer Haltung ab Index 1, die sie aendert.</summary>
public sealed record StanceVariant(VariantEntry Entry, IReadOnlyList<PoseRef> Poses);
