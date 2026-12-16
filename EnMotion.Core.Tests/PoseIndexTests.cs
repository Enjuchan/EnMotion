using EnMotion.Core;
using Xunit;

namespace EnMotion.Core.Tests;

public class PoseIndexTests
{
    private static readonly ModRef Pack = new("pack", "Eorzean Nightlife");
    private static readonly ModRef Solo = new("solo", "Solo Pose");
    private static readonly ModRef Plain = new("plain", "Plain Wave");

    private const string Dir = "chara/human/c0101/animation/a0001/bt_common/emote/";

    private static string Files(params string[] names) =>
        string.Join(",", names.Select(n => $"\"{Dir}{n}.pap\": \"x.pap\""));

    private static ModLayout Layout(string? defaults, string groupJson) =>
        ModLayoutReader.Parse(defaults, [groupJson]);

    private static string Group(string type, params (string Name, int Priority, string[] Files)[] options) =>
        "{ \"Name\": \"Poses\", \"Priority\": 3, \"Type\": \"" + type + "\", \"Options\": [" +
        string.Join(",", options.Select(o => $"{{ \"Name\": \"{o.Name}\", \"Priority\": {o.Priority}, \"Files\": {{ {Files(o.Files)} }} }}")) +
        "] }";

    private static IEnumerable<string> EmotesOfKey(string key) => key switch
    {
        "emote/jmn" => ["Sit on Ground"],
        "emote/goodbye_st" => ["Wave"],
        _ => [],
    };

    private static ModLayout? PackLayout() => Layout(null, Group("Multi",
        ("072 Kitty Cuddles", 0, ["j_pose01_loop", "j_pose02_loop", "j_pose03_loop", "j_pose03_start"]),
        ("Chair Four", 2, ["s_pose04_loop"]),
        ("Ground and Idle", 1, ["jmn", "j_pose01_loop", "pose02_loop"]),
        ("Sound", 0, [])));

    private static ModIndex Build(params (ModRef Mod, string[] Items, ModLayout? Layout)[] mods) =>
        ModIndex.Build(
            mods.Select(m => (m.Mod, (IEnumerable<string>)m.Items)).ToList(),
            mod => mods.First(m => m.Mod == mod).Layout,
            EmotesOfKey);

    [Fact]
    public void Kitty_Cuddles_wird_Variante_dreier_Posen_ohne_Changed_Items()
    {
        var index = Build((Pack, [], PackLayout()));
        var kitty = new Variant(Pack, "Poses", "072 Kitty Cuddles");

        Assert.Equal(
            [new PoseRef(Stance.GroundSit, 1), new PoseRef(Stance.GroundSit, 2), new PoseRef(Stance.GroundSit, 3)],
            index.PosesOf(kitty));

        var second = index.VariantsOf(new PoseRef(Stance.GroundSit, 2));
        Assert.Equal(kitty, second.First().Variant);
        Assert.Equal(3, second.First().GroupPriority);
        Assert.Empty(index.EmoteNames);
        Assert.Empty(index.VariantsOf(new PoseRef(Stance.GroundSit, 4)));
        Assert.Equal([Pack], index.ModsOf(new PoseRef(Stance.GroundSit, 3)));
    }

    [Fact]
    public void Zwei_Mods_auf_derselben_Pose_stehen_in_der_Reihenfolge_der_Eingabe()
    {
        var other = Layout(null, Group("Single", ("Alone", 0, ["j_pose02_loop"])));
        var index = Build((Pack, [], PackLayout()), (Solo, [], other));

        var mods = index.VariantsOf(new PoseRef(Stance.GroundSit, 2)).Select(e => e.Variant.Mod).ToList();

        Assert.Equal([Pack, Solo], mods);
        Assert.Equal([Pack, Solo], index.ModsOf(new PoseRef(Stance.GroundSit, 2)));
        Assert.Equal(Solo, mods[^1]);
    }

    [Fact]
    public void Pose_in_den_Standarddateien_macht_die_Mod_zur_Variante()
    {
        var layout = ModLayoutReader.Parse("{ \"Files\": { \"" + Dir + "l_pose01_start.pap\": \"x\" }, \"FileSwaps\": {} }", []);
        var index = Build((Solo, [], layout));

        var entry = Assert.Single(index.VariantsOf(new PoseRef(Stance.Doze, 1)));
        Assert.Equal(new Variant(Solo), entry.Variant);
        Assert.Equal([Solo], index.ModsOfStance(Stance.Doze));
    }

    [Fact]
    public void Option_die_Emote_und_Pose_zugleich_aendert_steht_in_beiden_Welten()
    {
        var index = Build((Pack, ["Emote: Sit on Ground"], PackLayout()));
        var both = new Variant(Pack, "Poses", "Ground and Idle");

        Assert.Contains(index.VariantsOf("Sit on Ground"), e => e.Variant == both);
        Assert.Equal([new PoseRef(Stance.Idle, 2), new PoseRef(Stance.GroundSit, 0), new PoseRef(Stance.GroundSit, 1)],
            index.PosesOf(both));
        Assert.Equal(["Sit on Ground"], index.EmotesOf(both));
        Assert.Equal(new Variant(Pack, "Poses", "Ground and Idle"), index.VariantsOf(new PoseRef(Stance.GroundSit, 0)).Single().Variant);
    }

    [Fact]
    public void Emote_Varianten_bleiben_im_Ergebnis_gleich()
    {
        var withoutPoses = ModIndex.Build([(Plain, ["Emote: Wave"])], _ => ModLayoutReader.Parse(
            "{ \"Files\": { \"" + Dir + "goodbye_st.pap\": \"x\" } }", []), EmotesOfKey);

        Assert.Equal(new Variant(Plain), Assert.Single(withoutPoses.VariantsOf("Wave")).Variant);
        Assert.Equal(0, withoutPoses.PoseVariantCount);
    }

    [Fact]
    public void Haltung_listet_Varianten_ab_Index_1_mit_ihren_Posen()
    {
        var index = Build((Pack, [], PackLayout()));

        var ground = index.StanceVariantsOf(Stance.GroundSit);
        Assert.Equal(["072 Kitty Cuddles", "Ground and Idle"], ground.Select(v => v.Entry.Variant.Option));
        Assert.Equal([1, 2, 3], ground[0].Poses.Select(p => p.Index));
        // Index 0 (die Datei des Emotes selbst) steht im Emote-Menue.
        Assert.Equal([1], ground[1].Poses.Select(p => p.Index));
        Assert.Equal(["Chair Four"], index.StanceVariantsOf(Stance.Sit).Select(v => v.Entry.Variant.Option));
        Assert.Empty(index.StanceVariantsOf(Stance.Doze));
        Assert.Equal(3, index.PoseVariantCount);
        Assert.Equal(1, index.PoseModCount);
    }

    [Fact]
    public void Ohne_Layout_gibt_es_keine_Posen()
    {
        var index = Build((Pack, ["Emote: Wave"], null));

        Assert.Equal(0, index.PoseVariantCount);
        Assert.Empty(index.StanceVariantsOf(Stance.GroundSit));
    }

    [Fact]
    public void Optionen_einer_Pose_fuer_das_Abwaehlen()
    {
        var index = Build((Pack, [], PackLayout()));

        var options = index.OptionsOf("pack", ChoiceTarget.ForPose(new PoseRef(Stance.GroundSit, 1))).ToList();

        Assert.Equal([("Poses", "072 Kitty Cuddles"), ("Poses", "Ground and Idle")], options);
    }

    [Fact]
    public void Waffenposen_zaehlen_nicht()
    {
        var layout = ModLayoutReader.Parse(null, ["{ \"Name\": \"G\", \"Type\": \"Single\", \"Options\": [ { \"Name\": \"W\", \"Files\": { \"chara/human/c0101/animation/a0001/bt_2km_emp/emote/b_pose01_loop.pap\": \"x\" } } ] }"]);

        Assert.Equal(0, Build((Solo, [], layout)).PoseVariantCount);
    }
}
