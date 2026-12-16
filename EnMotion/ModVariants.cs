using EnMotion.Core;

namespace EnMotion;

/// <summary>
/// Waehlt je Emote eine Variante (Option einer Mod oder Mod als Ganzes) ueber Penumbras vorlaeufige
/// Einstellungen, ohne die gespeicherte Konfiguration zu aendern. Was je Emote gewaehlt ist, steht nur im
/// Speicher; je Mod werden die Wahlen aller Emotes zusammen gesetzt.
/// </summary>
public static class ModVariants
{
    // Namen von PenumbraApiEc, Index = Wert (Penumbra.Api 1.7.2.1).
    private static readonly string[] ErrorNames =
    [
        "Success", "NothingChanged", "CollectionMissing", "ModMissing", "OptionGroupMissing", "OptionMissing",
        "CharacterCollectionExists", "LowerPriority", "InvalidGamePath", "FileMissing", "InvalidManipulation",
        "InvalidArgument", "PathRenameFailed", "CollectionExists", "AssignmentCreationDisallowed",
        "AssignmentDeletionDisallowed", "InvalidIdentifier", "SystemDisposed", "AssignmentDeletionFailed",
        "TemporarySettingDisallowed", "TemporarySettingImpossible", "InvalidCredentials", "CollectionInactive",
    ];

    private static readonly VariantBook book = new();

    /// <summary>Ob EnMotion fuer dieses Emote eine Variante gesetzt hat.</summary>
    public static bool HasChoice(uint emoteId) => book.ChosenFor(emoteId) is not null;

    /// <summary>
    /// Die Variante, die fuer das Emote wirkt: nach Mod-Prioritaet, in der Mod nach Gruppen- und Optionspriorität,
    /// in der Sammlung des eigenen Charakters einschliesslich vorlaeufiger Einstellungen. Null, wenn keine wirkt.
    /// </summary>
    public static Variant? Effective(ModdedEmote emote)
    {
        if (PenumbraBridge.GetOwnCollection() is not { } collection)
            return null;

        var states = new Dictionary<ModRef, ModState?>();
        foreach (var mod in ModdedEmotes.Index.ModsOf(emote.Emote.Name))
            states[mod] = StateOf(collection, mod, ignoreTemporary: false);

        return VariantSettings.Effective(ModdedEmotes.Index.VariantsOf(emote.Emote.Name), mod => states.GetValueOrDefault(mod));
    }

    public static void Choose(ModdedEmote emote, Variant variant) =>
        Choose([ChoiceTarget.ForEmote(emote.Emote.Name, emote.Emote.Id)], variant);

    public static void Reset(ModdedEmote emote) => Reset(ChoiceTarget.ForEmote(emote.Emote.Name, emote.Emote.Id));

    // ------------------------------------------------------------------ Posen

    /// <summary>Ob EnMotion fuer diese Pose eine Variante gesetzt hat.</summary>
    public static bool HasChoice(PoseRef pose) => book.ChosenFor(ChoiceTarget.ForPose(pose)) is not null;

    /// <summary>Ob EnMotion fuer irgendeine Pose der Haltung eine Variante gesetzt hat.</summary>
    public static bool HasPoseChoices(Stance stance) => book.HasChoiceIn(stance);

    /// <summary>Die Variante, die fuer diese Pose wirkt, wie bei <see cref="Effective(ModdedEmote)"/> fuer Emotes.</summary>
    public static Variant? Effective(PoseRef pose)
    {
        if (PenumbraBridge.GetOwnCollection() is not { } collection)
            return null;

        var states = StatesOf(collection, ModdedEmotes.Index.ModsOf(pose));
        return VariantSettings.Effective(ModdedEmotes.Index.VariantsOf(pose), mod => states.GetValueOrDefault(mod));
    }

    /// <summary>Die wirkende Variante jeder Pose der Haltung ab Index 1; ein Penumbra-Aufruf je Mod.</summary>
    public static Dictionary<PoseRef, Variant?> EffectiveInStance(Stance stance)
    {
        var result = new Dictionary<PoseRef, Variant?>();

        if (PenumbraBridge.GetOwnCollection() is not { } collection)
            return result;

        var index = ModdedEmotes.Index;
        var states = StatesOf(collection, index.ModsOfStance(stance));

        foreach (var pose in index.StanceVariantsOf(stance).SelectMany(v => v.Poses).Distinct())
            result[pose] = VariantSettings.Effective(index.VariantsOf(pose), mod => states.GetValueOrDefault(mod));

        return result;
    }

    public static void Choose(PoseRef pose, Variant variant) => Choose([ChoiceTarget.ForPose(pose)], variant);

    /// <summary>Waehlt die Variante fuer jede Pose der Haltung ab Index 1, die sie aendert.</summary>
    public static void ChooseStance(Stance stance, Variant variant) =>
        Choose(ModdedEmotes.Index.PosesOf(variant)
            .Where(p => p.Stance == stance && p.Index >= 1)
            .Select(ChoiceTarget.ForPose)
            .ToList(), variant);

    public static void Reset(PoseRef pose) => Reset(ChoiceTarget.ForPose(pose));

    /// <summary>Nimmt alle Pose-Wahlen der Haltung heraus; Emote-Wahlen und andere Haltungen bleiben.</summary>
    public static void ResetStance(Stance stance)
    {
        var mods = book.ReleaseStance(stance);
        if (mods.Count == 0)
            return;

        if (PenumbraBridge.GetOwnCollection() is not { } collection)
        {
            ReportFailure(PenumbraBridge.Failed);
            return;
        }

        foreach (var mod in mods)
        {
            var code = Apply(collection, mod);
            if (code != 0)
                ReportFailure(code);
        }
    }

    private static void Choose(IReadOnlyList<ChoiceTarget> targets, Variant variant)
    {
        if (targets.Count == 0)
            return;

        if (PenumbraBridge.GetOwnCollection() is not { } collection)
        {
            ReportFailure(PenumbraBridge.Failed);
            return;
        }

        // Erst die Mods der bisherigen Wahlen, dann die neue: So rechnet die neue Prioritaet ohne die alten Einstellungen.
        var affected = new List<ModRef>();
        foreach (var target in targets)
        {
            foreach (var mod in book.Choose(target, variant))
            {
                if (mod != variant.Mod && !affected.Contains(mod))
                    affected.Add(mod);
            }
        }

        affected.Add(variant.Mod);

        foreach (var mod in affected)
        {
            var code = Apply(collection, mod);
            if (code != 0)
            {
                foreach (var target in targets)
                    book.Release(target);

                ReportFailure(code);
                return;
            }
        }
    }

    private static void Reset(ChoiceTarget target)
    {
        if (book.Release(target) is not { } mod)
            return;

        if (PenumbraBridge.GetOwnCollection() is not { } collection)
        {
            ReportFailure(PenumbraBridge.Failed);
            return;
        }

        var code = Apply(collection, mod);
        if (code != 0)
            ReportFailure(code);
    }

    /// <summary>Beim Entladen: entfernt alles, was EnMotion in Penumbra gesetzt hat.</summary>
    public static void ResetAll()
    {
        book.Clear();
        PenumbraBridge.RemoveAllTemporary();
    }

    /// <summary>Setzt die Mod mit den Wahlen aller ihrer Emotes zusammen oder entfernt die Einstellung, wenn keine Wahl bleibt.</summary>
    private static int Apply(Guid collection, ModRef mod)
    {
        var choices = book.ChoicesIn(mod);
        if (choices.Count == 0)
            return PenumbraBridge.RemoveTemporary(mod.Directory, mod.Name);

        // Grundlage sind die gespeicherten Einstellungen: Eine fruehere vorlaeufige Einstellung wird neu aus allen Wahlen gebaut.
        var saved = PenumbraBridge.GetModSetting(collection, mod.Directory, mod.Name, ignoreTemporary: true);
        if (saved.Code != 0)
            return saved.Code;

        var index = ModdedEmotes.Index;
        var options = VariantSettings.Apply(
            index.LayoutOf(mod.Directory),
            saved.Options,
            choices.Select(c => (c.Target, c.Variant)),
            target => index.OptionsOf(mod.Directory, target));

        // Die Prioritaet muss fuer jedes gewaehlte Emote reichen.
        var priority = choices.Max(c => ModPriority.Target(mod.Directory, Settings(collection, c.Target)));

        return PenumbraBridge.SetTemporary(
            mod.Directory,
            mod.Name,
            priority,
            options.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value));
    }

    private static IEnumerable<ModSetting> Settings(Guid collection, ChoiceTarget target)
    {
        var mods = target.Pose is { } pose ? ModdedEmotes.Index.ModsOf(pose) : ModdedEmotes.Index.ModsOf(target.EmoteName);

        foreach (var mod in mods)
        {
            var s = PenumbraBridge.GetModSetting(collection, mod.Directory, mod.Name);
            if (s.Code == 0)
                yield return new ModSetting(mod.Directory, s.Enabled, s.Priority);
        }
    }

    private static Dictionary<ModRef, ModState?> StatesOf(Guid collection, IEnumerable<ModRef> mods)
    {
        var states = new Dictionary<ModRef, ModState?>();
        foreach (var mod in mods)
            states[mod] = StateOf(collection, mod, ignoreTemporary: false);

        return states;
    }

    private static ModState? StateOf(Guid collection, ModRef mod, bool ignoreTemporary)
    {
        var s = PenumbraBridge.GetModSetting(collection, mod.Directory, mod.Name, ignoreTemporary);
        return s.Code == 0 ? new ModState(s.Enabled, s.Priority, s.Options) : null;
    }

    private static void ReportFailure(int code)
    {
        var detail = code == PenumbraBridge.Failed
            ? PenumbraBridge.LastError ?? "?"
            : $"{code} ({(code >= 0 && code < ErrorNames.Length ? ErrorNames[code] : "Unknown")})";

        Plugin.Chat.PrintError("[EnMotion] " + Loc.T($"Penumbra error: {detail}", $"Penumbra-Fehler: {detail}"));
    }
}
