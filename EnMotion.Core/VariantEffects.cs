namespace EnMotion.Core;

/// <summary>Eine andere Mod, gegen die die gewaehlte durch die angehobene Prioritaet neu gewinnt, und bei welchen Emotes und Posen.</summary>
public sealed record Overtaken(ModRef Mod, IReadOnlyList<string> Emotes, IReadOnlyList<PoseRef> Poses);

/// <summary>Was eine Wahl ausser ihrem Ziel aendert: abgewaehlte Optionen, dadurch wegfallende Emotes und Posen, ueberholte Mods.</summary>
public sealed record VariantEffect(
    IReadOnlyList<Variant> TurnedOff,
    IReadOnlyList<string> LostEmotes,
    IReadOnlyList<PoseRef> LostPoses,
    IReadOnlyList<Overtaken> Overtaken)
{
    public static VariantEffect None { get; } = new([], [], [], []);

    public bool IsEmpty => TurnedOff.Count == 0 && LostEmotes.Count == 0 && LostPoses.Count == 0 && Overtaken.Count == 0;
}

/// <summary>
/// Sagt voraus, was eine Wahl in Penumbra bewirkt, mit derselben Rechnung wie beim Waehlen: Die Wahlen der Mod
/// werden mit <see cref="VariantSettings.Apply"/> auf die gespeicherten Einstellungen gelegt, die Prioritaet
/// kommt aus <see cref="ModPriority.Target"/>.
/// </summary>
public static class VariantEffects
{
    /// <param name="index">Die Zuordnung der Mods zu Emotes und Posen.</param>
    /// <param name="variant">Die Variante, die gewaehlt wuerde.</param>
    /// <param name="targets">Die Ziele der Wahl: ein Emote, eine Pose oder alle Posen einer Haltung, die die Variante aendert.</param>
    /// <param name="book">Die bisherigen Wahlen von EnMotion.</param>
    /// <param name="current">Einstellung einer Mod in der Sammlung einschliesslich vorlaeufiger Einstellungen; null, wenn unbekannt.</param>
    /// <param name="saved">Gespeicherte Einstellung ohne vorlaeufige; null, wenn unbekannt.</param>
    public static VariantEffect Compute(
        ModIndex index,
        Variant variant,
        IReadOnlyList<ChoiceTarget> targets,
        IReadOnlyList<Choice> book,
        Func<ModRef, ModState?> current,
        Func<ModRef, ModState?> saved)
    {
        var mod = variant.Mod;

        if (targets.Count == 0 || current(mod) is not { } now || saved(mod) is not { } stored)
            return VariantEffect.None;

        var after = book.Where(c => !targets.Any(t => t.Matches(c.Target)))
            .Concat(targets.Select(t => new Choice(t, variant)))
            .ToList();
        var inMod = after.Where(c => c.Variant.Mod == mod).ToList();

        // Mods, deren Wahl entfaellt und die keine weitere haben, verlieren ihre vorlaeufige Einstellung, bevor die Prioritaet rechnet.
        var released = book
            .Where(c => targets.Any(t => t.Matches(c.Target)))
            .Select(c => c.Variant.Mod)
            .Where(m => m != mod && after.All(c => c.Variant.Mod != m))
            .ToHashSet();

        ModState? Afterwards(ModRef m) => released.Contains(m) ? saved(m) : current(m);

        var options = VariantSettings.Apply(
            index.LayoutOf(mod.Directory),
            stored.Options,
            inMod.Select(c => (c.Target, c.Variant)),
            target => index.OptionsOf(mod.Directory, target));

        var (turnedOff, lostEmotes, lostPoses) = Lost(index, mod, now.Options, options);

        var priority = inMod.Max(c => ModPriority.Target(mod.Directory, SettingsOf(index, c.Target, Afterwards)));
        var overtaken = OvertakenBy(index, mod, now.Priority, priority, options, targets, current, Afterwards);

        return new VariantEffect(turnedOff, lostEmotes, lostPoses, overtaken);
    }

    private static (List<Variant>, List<string>, List<PoseRef>) Lost(
        ModIndex index, ModRef mod,
        IReadOnlyDictionary<string, IReadOnlyList<string>> before,
        Dictionary<string, List<string>> after)
    {
        var turnedOff = new List<Variant>();

        foreach (var (group, selected) in before)
        {
            after.TryGetValue(group, out var still);

            foreach (var option in selected)
            {
                var v = new Variant(mod, group, option);
                if (still?.Contains(option) != true && (index.EmotesOf(v).Count > 0 || index.PosesOf(v).Count > 0))
                    turnedOff.Add(v);
            }
        }

        var kept = index.ChangedBy(mod, ToReadOnly(after));

        var emotes = turnedOff.SelectMany(index.EmotesOf)
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Where(e => !kept.Emotes.Contains(e))
            .ToList();
        var poses = turnedOff.SelectMany(index.PosesOf)
            .Distinct()
            .Where(p => !kept.Poses.Contains(p))
            .OrderBy(p => p.Stance).ThenBy(p => p.Index)
            .ToList();

        return (turnedOff, emotes, poses);
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> ToReadOnly(Dictionary<string, List<string>> options) =>
        options.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value);

    /// <summary>Die Mods des Ziels mit Eingeschaltet-Zustand und Prioritaet, wie <c>ModVariants.Settings</c> sie Penumbra entnimmt.</summary>
    private static IEnumerable<ModSetting> SettingsOf(ModIndex index, ChoiceTarget target, Func<ModRef, ModState?> state)
    {
        var mods = target.Pose is { } pose ? index.ModsOf(pose) : index.ModsOf(target.EmoteName);

        foreach (var m in mods)
        {
            if (state(m) is { } s)
                yield return new ModSetting(m.Directory, s.Enabled, s.Priority);
        }
    }

    private static List<Overtaken> OvertakenBy(
        ModIndex index, ModRef mod, int before, int after,
        Dictionary<string, List<string>> options, IReadOnlyList<ChoiceTarget> targets,
        Func<ModRef, ModState?> current, Func<ModRef, ModState?> afterwards)
    {
        var result = new List<Overtaken>();
        if (after <= before)
            return result;

        var mine = index.ChangedBy(mod, ToReadOnly(options));
        var targetEmotes = targets.Where(t => !t.IsPose).Select(t => t.EmoteName).ToList();
        var targetPoses = targets.Where(t => t.IsPose).Select(t => t.Pose!.Value).ToHashSet();

        foreach (var other in index.AllMods)
        {
            if (other == mod || afterwards(other) is not { Enabled: true } state)
                continue;

            // Neu gewonnen: jetzt hoeher, vorher nicht.
            if (after <= state.Priority || (current(other) is { } was && before > was.Priority))
                continue;

            var theirs = index.ChangedBy(other, state.Options);

            var emotes = mine.Emotes.Where(theirs.Emotes.Contains)
                .Where(e => !targetEmotes.Contains(e, StringComparer.CurrentCultureIgnoreCase))
                .Order(StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            var poses = mine.Poses.Where(theirs.Poses.Contains)
                .Where(p => !targetPoses.Contains(p))
                .OrderBy(p => p.Stance).ThenBy(p => p.Index)
                .ToList();

            if (emotes.Count > 0 || poses.Count > 0)
                result.Add(new Overtaken(other, emotes, poses));
        }

        return result;
    }
}
