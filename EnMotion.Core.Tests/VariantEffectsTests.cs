using EnMotion.Core;
using Xunit;

namespace EnMotion.Core.Tests;

public class VariantEffectsTests
{
    private static readonly ModRef Pack = new("pack", "Pack");
    private static readonly ModRef Rival = new("rival", "Rival");
    private static readonly ModRef Idler = new("idler", "Idler");
    private static readonly ModRef Earlier = new("earlier", "Earlier");

    private const string Dir = "chara/human/c0101/animation/a0001/bt_common/emote/";

    private static string Files(params string[] names) =>
        string.Join(",", names.Select(n => $"\"{Dir}{n}.pap\": \"x.pap\""));

    private static string Group(string type, params (string Name, string[] Files)[] options) =>
        "{ \"Name\": \"G\", \"Priority\": 1, \"Type\": \"" + type + "\", \"Options\": [" +
        string.Join(",", options.Select(o => $"{{ \"Name\": \"{o.Name}\", \"Priority\": 0, \"Files\": {{ {Files(o.Files)} }} }}")) +
        "] }";

    private static ModLayout Options(string type, params (string Name, string[] Files)[] options) =>
        ModLayoutReader.Parse(null, [Group(type, options)]);

    private static ModLayout Default(params string[] names) =>
        ModLayoutReader.Parse("{ \"Files\": { " + Files(names) + " } }", []);

    private static IEnumerable<string> EmotesOfKey(string key) => key switch
    {
        "emote/goodbye_st" => ["Wave"],
        "emote/bow" => ["Bow"],
        _ => [],
    };

    private static ModIndex Build(params (ModRef Mod, string[] Items, ModLayout Layout)[] mods) =>
        ModIndex.Build(
            mods.Select(m => (m.Mod, (IEnumerable<string>)m.Items)).ToList(),
            mod => mods.First(m => m.Mod == mod).Layout,
            EmotesOfKey);

    private static ModState State(bool enabled, int priority, params string[] selectedInG) =>
        new(enabled, priority, new Dictionary<string, IReadOnlyList<string>> { ["G"] = selectedInG });

    private static readonly ChoiceTarget Wave = ChoiceTarget.ForEmote("Wave", 1);

    private static VariantEffect Compute(
        ModIndex index, Variant variant, Dictionary<ModRef, ModState> states,
        IReadOnlyList<Choice>? book = null, Dictionary<ModRef, ModState>? saved = null,
        params ChoiceTarget[] targets) =>
        VariantEffects.Compute(index, variant, targets.Length == 0 ? [Wave] : targets, book ?? [],
            m => states.GetValueOrDefault(m), m => (saved ?? states).GetValueOrDefault(m));

    [Fact]
    public void Ohne_Nebenwirkung_ist_der_Effekt_leer()
    {
        var plain = new Variant(Rival);
        var index = Build((Rival, ["Emote: Wave"], Default("goodbye_st")));

        var effect = Compute(index, plain, new() { [Rival] = State(true, 0) });

        Assert.True(effect.IsEmpty);
    }

    [Fact]
    public void Einzelauswahl_ersetzt_Option_mit_Idle_Pose()
    {
        var index = Build((Pack, ["Emote: Wave"], Options("Single",
            ("Plain", ["goodbye_st"]), ("WithIdle", ["goodbye_st", "pose02_loop"]))));
        var states = new Dictionary<ModRef, ModState> { [Pack] = State(true, 0, "WithIdle") };

        var effect = Compute(index, new Variant(Pack, "G", "Plain"), states);

        Assert.Equal([new Variant(Pack, "G", "WithIdle")], effect.TurnedOff);
        Assert.Empty(effect.LostEmotes);
        Assert.Equal([new PoseRef(Stance.Idle, 2)], effect.LostPoses);
        Assert.Empty(effect.Overtaken);
    }

    [Fact]
    public void Mehrfachauswahl_waehlt_Option_mit_Pose_und_weiterem_Emote_ab()
    {
        var index = Build((Pack, ["Emote: Wave", "Emote: Bow"], Options("Multi",
            ("Plain", ["goodbye_st"]), ("Both", ["goodbye_st", "bow", "pose02_loop"]), ("Bow", ["bow"]))));
        var states = new Dictionary<ModRef, ModState> { [Pack] = State(true, 0, "Both", "Bow") };

        var effect = Compute(index, new Variant(Pack, "G", "Plain"), states);

        Assert.Equal([new Variant(Pack, "G", "Both")], effect.TurnedOff);
        // Bow bleibt ueber die Option "Bow" erhalten.
        Assert.Empty(effect.LostEmotes);
        Assert.Equal([new PoseRef(Stance.Idle, 2)], effect.LostPoses);

        var alone = Compute(index, new Variant(Pack, "G", "Plain"),
            new() { [Pack] = State(true, 0, "Both") });

        Assert.Equal(["Bow"], alone.LostEmotes);
    }

    [Fact]
    public void Prioritaet_ueberholt_Mod_mit_gemeinsamer_Idle_Pose()
    {
        var index = Build(
            (Pack, ["Emote: Wave"], Options("Multi", ("Plain", ["goodbye_st", "pose02_loop"]))),
            (Rival, ["Emote: Wave"], Default("goodbye_st")),
            (Idler, [], Default("pose02_loop")));
        var states = new Dictionary<ModRef, ModState>
        {
            [Pack] = State(true, 0),
            [Rival] = State(true, 3),
            [Idler] = State(true, 2),
        };

        var effect = Compute(index, new Variant(Pack, "G", "Plain"), states);

        var over = Assert.Single(effect.Overtaken);
        Assert.Equal(Idler, over.Mod);
        Assert.Equal([new PoseRef(Stance.Idle, 2)], over.Poses);
        Assert.Empty(over.Emotes);
    }

    [Fact]
    public void Abgeschaltete_Mods_zaehlen_nicht()
    {
        var index = Build(
            (Pack, ["Emote: Wave"], Options("Multi", ("Plain", ["goodbye_st", "pose02_loop"]))),
            (Rival, ["Emote: Wave"], Default("goodbye_st")),
            (Idler, [], Default("pose02_loop")));

        var idlerOff = Compute(index, new Variant(Pack, "G", "Plain"), new()
        {
            [Pack] = State(true, 0), [Rival] = State(true, 3), [Idler] = State(false, 2),
        });
        var rivalOff = Compute(index, new Variant(Pack, "G", "Plain"), new()
        {
            [Pack] = State(true, 0), [Rival] = State(false, 3), [Idler] = State(true, 2),
        });

        Assert.Empty(idlerOff.Overtaken);
        // Ohne eingeschaltete Mod fuer das Emote bleibt die Prioritaet, und die Idle-Pose gewinnt weiter.
        Assert.Empty(rivalOff.Overtaken);
    }

    [Fact]
    public void Mod_die_vorher_schon_verlor_wird_nicht_genannt()
    {
        var index = Build(
            (Pack, ["Emote: Wave"], Options("Multi", ("Plain", ["goodbye_st", "pose02_loop"]))),
            (Rival, ["Emote: Wave"], Default("goodbye_st")),
            (Idler, [], Default("pose02_loop")));

        var effect = Compute(index, new Variant(Pack, "G", "Plain"), new()
        {
            [Pack] = State(true, 5), [Rival] = State(true, 3), [Idler] = State(true, 2),
        });

        Assert.Empty(effect.Overtaken);
    }

    [Fact]
    public void Entfallende_Wahl_einer_anderen_Mod_senkt_deren_Prioritaet_vor_der_Rechnung()
    {
        var index = Build(
            (Pack, ["Emote: Wave"], Options("Multi", ("Plain", ["goodbye_st", "pose02_loop"]))),
            (Earlier, ["Emote: Wave"], Default("goodbye_st")),
            (Idler, [], Default("pose02_loop")));
        var states = new Dictionary<ModRef, ModState>
        {
            [Pack] = State(true, 0), [Earlier] = State(true, 9), [Idler] = State(true, 2),
        };
        var saved = new Dictionary<ModRef, ModState>
        {
            [Pack] = State(true, 0), [Earlier] = State(true, 1), [Idler] = State(true, 2),
        };
        IReadOnlyList<Choice> book = [new Choice(Wave, new Variant(Earlier))];

        var effect = Compute(index, new Variant(Pack, "G", "Plain"), states, book, saved);

        // Earlier steht nach dem Entfernen wieder auf 1, die neue Prioritaet ist 2 und reicht nicht gegen Idler (2).
        Assert.Empty(effect.Overtaken);
    }

    [Fact]
    public void Wahl_fuer_mehrere_Posen_nimmt_die_Ziele_aus_der_Aufzaehlung()
    {
        var index = Build(
            (Pack, [], Options("Multi", ("Kitty", ["j_pose01_loop", "j_pose02_loop", "pose02_loop"]))),
            (Idler, [], Default("pose02_loop", "j_pose02_loop")),
            (Rival, [], Default("j_pose01_loop")));
        var targets = new[]
        {
            ChoiceTarget.ForPose(new PoseRef(Stance.GroundSit, 1)),
            ChoiceTarget.ForPose(new PoseRef(Stance.GroundSit, 2)),
        };
        var states = new Dictionary<ModRef, ModState>
        {
            [Pack] = State(true, 0), [Idler] = State(true, 1), [Rival] = State(true, 1),
        };

        var effect = Compute(index, new Variant(Pack, "G", "Kitty"), states, null, null, targets);

        // Beide Bodenposen sind Ziel; nur die Idle-Pose ist ein weiterer Gewinn, und nur gegen Idler.
        var over = Assert.Single(effect.Overtaken, o => o.Mod == Idler);
        Assert.Equal([new PoseRef(Stance.Idle, 2)], over.Poses);
        Assert.DoesNotContain(effect.Overtaken, o => o.Mod == Rival);
    }

    [Fact]
    public void Nur_verwandte_Mods_zu_lesen_aendert_die_Vorschau_nicht()
    {
        var far = new ModRef("far", "Far");
        var index = Build(
            (Pack, ["Emote: Wave"], Options("Multi", ("Plain", ["goodbye_st", "pose02_loop"]))),
            (Rival, ["Emote: Wave"], Default("goodbye_st")),
            (Idler, [], Default("pose02_loop")),
            (far, ["Emote: Bow"], Default("bow")));
        var states = new Dictionary<ModRef, ModState>
        {
            [Pack] = State(true, 0), [Rival] = State(true, 3), [Idler] = State(true, 2), [far] = State(true, 99),
        };
        var variant = new Variant(Pack, "G", "Plain");

        var related = index.RelatedMods([Pack]).ToHashSet();
        var limited = states.Where(kv => related.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);

        Assert.DoesNotContain(far, related);
        Assert.Contains(Idler, related);

        var all = Compute(index, variant, states);
        var some = Compute(index, variant, limited);

        Assert.Equal(all.TurnedOff, some.TurnedOff);
        Assert.Equal(all.LostPoses, some.LostPoses);
        Assert.Equal(all.Overtaken.Select(o => o.Mod), some.Overtaken.Select(o => o.Mod));
        Assert.Single(some.Overtaken);
    }

    [Fact]
    public void Ohne_bekannte_Einstellung_gibt_es_keinen_Effekt()
    {
        var index = Build((Pack, ["Emote: Wave"], Options("Multi", ("Plain", ["goodbye_st"]))));

        Assert.Same(VariantEffect.None, Compute(index, new Variant(Pack, "G", "Plain"), []));
    }
}
