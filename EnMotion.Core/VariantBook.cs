namespace EnMotion.Core;

/// <summary>Worauf sich eine Wahl bezieht: ein Emote (Id und Name) oder eine Pose.</summary>
public readonly record struct ChoiceTarget(uint EmoteId, string EmoteName, PoseRef? Pose)
{
    public static ChoiceTarget ForEmote(string name, uint id = 0) => new(id, name, null);

    public static ChoiceTarget ForPose(PoseRef pose) => new(0, string.Empty, pose);

    public bool IsPose => Pose is not null;

    /// <summary>Gleiches Ziel: Posen nach Haltung und Index, Emotes nach der Id.</summary>
    public bool Matches(ChoiceTarget other) =>
        Pose is { } pose ? other.Pose == pose : other.Pose is null && other.EmoteId == EmoteId;
}

/// <summary>Die Wahl eines Emotes oder einer Pose.</summary>
public sealed record Choice(ChoiceTarget Target, Variant Variant)
{
    public uint EmoteId => Target.EmoteId;

    public string EmoteName => Target.EmoteName;
}

/// <summary>
/// Merkt, welche Variante EnMotion je Emote und je Pose gesetzt hat. Penumbra speichert vorlaeufige Einstellungen
/// je Mod, nicht je Ziel: Die Wahlen aller Emotes und Posen einer Mod werden zusammengefuehrt und die Mod mit dem
/// Ergebnis neu gesetzt; eine Mod ohne Wahl wird entfernt. Die Rueckgaben nennen die Mods, die danach neu zu
/// setzen sind.
/// </summary>
public sealed class VariantBook
{
    private readonly List<Choice> choices = [];

    public Variant? ChosenFor(uint emoteId) => ChosenFor(ChoiceTarget.ForEmote(string.Empty, emoteId));

    public Variant? ChosenFor(ChoiceTarget target) => choices.FirstOrDefault(c => c.Target.Matches(target))?.Variant;

    /// <summary>Haelt die Wahl fest; liefert die Mods, die neu zu setzen sind: erst die bisherige des Emotes, dann die neue.</summary>
    public IReadOnlyList<ModRef> Choose(uint emoteId, string emoteName, Variant variant) =>
        Choose(ChoiceTarget.ForEmote(emoteName, emoteId), variant);

    /// <summary>Haelt die Wahl fest; liefert die Mods, die neu zu setzen sind: erst die bisherige des Ziels, dann die neue.</summary>
    public IReadOnlyList<ModRef> Choose(ChoiceTarget target, Variant variant)
    {
        var affected = new List<ModRef>();

        if (Release(target) is { } previous)
            affected.Add(previous);

        choices.Add(new Choice(target, variant));

        if (!affected.Contains(variant.Mod))
            affected.Add(variant.Mod);

        return affected;
    }

    /// <summary>Nimmt die Wahl des Emotes heraus; liefert die Mod, die neu zu setzen oder zu entfernen ist.</summary>
    public ModRef? Release(uint emoteId) => Release(ChoiceTarget.ForEmote(string.Empty, emoteId));

    /// <summary>Nimmt die Wahl des Ziels heraus; liefert die Mod, die neu zu setzen oder zu entfernen ist.</summary>
    public ModRef? Release(ChoiceTarget target)
    {
        var index = choices.FindIndex(c => c.Target.Matches(target));
        if (index < 0)
            return null;

        var mod = choices[index].Variant.Mod;
        choices.RemoveAt(index);
        return mod;
    }

    /// <summary>Nimmt alle Pose-Wahlen der Haltung heraus; liefert die Mods, die neu zu setzen oder zu entfernen sind.</summary>
    public IReadOnlyList<ModRef> ReleaseStance(Stance stance)
    {
        var mods = choices
            .Where(c => c.Target.Pose?.Stance == stance)
            .Select(c => c.Variant.Mod)
            .Distinct()
            .ToList();

        choices.RemoveAll(c => c.Target.Pose?.Stance == stance);
        return mods;
    }

    /// <summary>Ob fuer irgendeine Pose der Haltung eine Wahl gilt.</summary>
    public bool HasChoiceIn(Stance stance) => choices.Any(c => c.Target.Pose?.Stance == stance);

    /// <summary>Die Wahlen aller Emotes und Posen in dieser Mod, in der Reihenfolge, in der sie getroffen wurden.</summary>
    public IReadOnlyList<Choice> ChoicesIn(ModRef mod) => choices.Where(c => c.Variant.Mod == mod).ToList();

    public int Count => choices.Count;

    /// <summary>Alle Wahlen, in der Reihenfolge, in der sie getroffen wurden.</summary>
    public IReadOnlyList<Choice> Choices => choices.ToList();

    public void Clear() => choices.Clear();
}
