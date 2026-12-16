using System.Text.RegularExpressions;

namespace EnMotion.Core;

/// <summary>Die erfassten Haltungen mit denselben Zahlen wie <c>EmoteController.PoseType</c> in FFXIVClientStructs.</summary>
public enum Stance : byte
{
    Idle = 0,
    Sit = 2,
    GroundSit = 3,
    Doze = 4,
}

/// <summary>Eine Pose: Haltung und Index (der Wert von CPoseState; die Oberflaeche zaehlt ab 1).</summary>
public readonly record struct PoseRef(Stance Stance, int Index);

/// <summary>Ordnet Spielpfade von Animationsdateien einer Haltung und Pose zu.</summary>
public static partial class PosePaths
{
    // Nur bt_common: Dateien in Waffenordnern (bt_<waffe>) gehoeren zur gezogenen Waffe.
    [GeneratedRegex(@"/animation/[^/]+/bt_common/(?<key>[^/]+/[^/]+)\.pap$", RegexOptions.CultureInvariant)]
    private static partial Regex PathPattern();

    [GeneratedRegex(@"^emote/(?<prefix>|s_|j_|l_)pose(?<n>[0-9]{2})_(loop|start)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedPattern();

    /// <summary>Haltung und Index zum Spielpfad oder null, wenn der Pfad keine erfasste Pose ist.</summary>
    public static PoseRef? Of(string gamePath)
    {
        var match = PathPattern().Match(ModLayoutReader.Normalize(gamePath));
        return match.Success ? OfKey(match.Groups["key"].Value) : null;
    }

    /// <summary>Haltung und Index zum ActionTimeline-Schluessel (klein, etwa <c>emote/j_pose01_loop</c>).</summary>
    public static PoseRef? OfKey(string key)
    {
        if (StanceOfZeroKey(key) is { } stance)
            return new PoseRef(stance, 0);

        var match = NumberedPattern().Match(key);
        if (!match.Success)
            return null;

        var number = int.Parse(match.Groups["n"].Value, System.Globalization.CultureInfo.InvariantCulture);
        return match.Groups["prefix"].Value switch
        {
            "" => new PoseRef(Stance.Idle, number),
            "s_" => new PoseRef(Stance.Sit, number),
            "j_" => new PoseRef(Stance.GroundSit, number),
            _ => new PoseRef(Stance.Doze, number),
        };
    }

    /// <summary>Die Haltung, deren Nullpose dieser Schluessel ist (<c>emote/sit</c>, <c>emote/jmn</c>, <c>emote/bed_liedown_loop</c>), sonst null.</summary>
    public static Stance? StanceOfZeroKey(string key) => key switch
    {
        "resident/idle" => Stance.Idle,
        "emote/sit" => Stance.Sit,
        "emote/jmn" => Stance.GroundSit,
        "emote/bed_liedown_loop" => Stance.Doze,
        _ => null,
    };
}
