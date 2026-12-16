using EnMotion.Core;
using Xunit;

namespace EnMotion.Core.Tests;

public class PoseChoiceTests
{
    private static readonly ModRef Pack = new("pack", "Pack");
    private static readonly ModRef Other = new("other", "Other");

    private const string Dir = "chara/human/c0101/animation/a0001/bt_common/emote/";

    private static readonly PoseRef Ground1 = new(Stance.GroundSit, 1);
    private static readonly PoseRef Ground2 = new(Stance.GroundSit, 2);
    private static readonly PoseRef Chair1 = new(Stance.Sit, 1);

    private static string Option(string name, params string[] files) =>
        $"{{ \"Name\": \"{name}\", \"Files\": {{ {string.Join(",", files.Select(f => $"\"{Dir}{f}.pap\": \"x\""))} }} }}";

    // Multi: Kitty (Boden 1+2), Floor (Boden 2), Wave (Emote). Single: Chair (Stuhl 1), Chair B (Stuhl 1).
    private static ModLayout PackLayout() => ModLayoutReader.Parse(null,
    [
        "{ \"Name\": \"Multi\", \"Priority\": 1, \"Type\": \"Multi\", \"Options\": [" +
            Option("Kitty", "j_pose01_loop", "j_pose02_loop") + "," + Option("Floor", "j_pose02_loop") + "," +
            Option("Wave", "goodbye_st") + "] }",
        "{ \"Name\": \"Single\", \"Priority\": 0, \"Type\": \"Single\", \"Options\": [" +
            Option("Chair", "s_pose01_loop") + "," + Option("Chair B", "s_pose01_loop") + "] }",
    ]);

    private static ModIndex Index() => ModIndex.Build(
        [(Pack, ["Emote: Wave"])],
        _ => PackLayout(),
        key => key == "emote/goodbye_st" ? ["Wave"] : []);

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> Options(params (string Group, string[] Selected)[] groups) =>
        groups.ToDictionary(g => g.Group, g => (IReadOnlyList<string>)g.Selected);

    private static Dictionary<string, List<string>> Apply(ModIndex index, IReadOnlyDictionary<string, IReadOnlyList<string>> current,
        params (ChoiceTarget Target, Variant Variant)[] choices) =>
        VariantSettings.Apply(index.LayoutOf("pack"), current, choices, target => index.OptionsOf("pack", target));

    private static Variant Var(string group, string option) => new(Pack, group, option);

    [Fact]
    public void Wahl_fuer_eine_Pose_schaltet_die_Option_ein_und_konkurrierende_derselben_Pose_aus()
    {
        var index = Index();
        var current = Options(("Multi", ["Floor", "Wave"]), ("Single", ["Chair"]));

        var result = Apply(index, current, (ChoiceTarget.ForPose(Ground1), Var("Multi", "Kitty")));

        // Floor aendert Boden 2, nicht Boden 1: bleibt. Wave ist ein Emote: bleibt.
        Assert.Equal(["Floor", "Wave", "Kitty"], result["Multi"]);

        var result2 = Apply(index, Options(("Multi", ["Kitty"]), ("Single", ["Chair"])), (ChoiceTarget.ForPose(Ground2), Var("Multi", "Floor")));
        Assert.Equal(["Floor"], result2["Multi"]);
    }

    [Fact]
    public void Wahl_fuer_Emote_und_Pose_derselben_Mod_wird_zusammengefuehrt()
    {
        var index = Index();
        var current = Options(("Multi", []), ("Single", ["Chair B"]));

        var result = Apply(index, current,
            (ChoiceTarget.ForEmote("Wave"), Var("Multi", "Wave")),
            (ChoiceTarget.ForPose(Ground1), Var("Multi", "Kitty")),
            (ChoiceTarget.ForPose(Chair1), Var("Single", "Chair")));

        Assert.Equal(["Wave", "Kitty"], result["Multi"]);
        Assert.Equal(["Chair"], result["Single"]);
    }

    [Fact]
    public void Wirkende_Variante_einer_Pose()
    {
        var index = Index();
        var states = new Dictionary<ModRef, ModState> { [Pack] = new ModState(true, 0, Options(("Multi", ["Kitty", "Floor"]), ("Single", ["Chair"]))) };

        Assert.Equal(Var("Multi", "Kitty"), VariantSettings.Effective(index.VariantsOf(Ground1), m => states.GetValueOrDefault(m)));
        // Boden 2: beide Optionen derselben Gruppe, gleiche Prioritaet, die zuerst genannte gewinnt.
        Assert.Equal(Var("Multi", "Kitty"), VariantSettings.Effective(index.VariantsOf(Ground2), m => states.GetValueOrDefault(m)));
        Assert.Equal(Var("Single", "Chair"), VariantSettings.Effective(index.VariantsOf(Chair1), m => states.GetValueOrDefault(m)));

        states[Pack] = new ModState(false, 0, states[Pack].Options);
        Assert.Null(VariantSettings.Effective(index.VariantsOf(Ground1), m => states.GetValueOrDefault(m)));
    }

    [Fact]
    public void Merkbuch_haelt_Emote_und_Pose_getrennt()
    {
        var book = new VariantBook();
        var target = ChoiceTarget.ForPose(Ground1);

        Assert.Equal([Pack], book.Choose(target, Var("Multi", "Kitty")));
        book.Choose(7, "Wave", Var("Multi", "Wave"));

        Assert.Equal(Var("Multi", "Kitty"), book.ChosenFor(target));
        Assert.Null(book.ChosenFor(ChoiceTarget.ForPose(Ground2)));
        Assert.Equal(Var("Multi", "Wave"), book.ChosenFor(7));
        Assert.Equal(2, book.ChoicesIn(Pack).Count);
    }

    [Fact]
    public void Zuruecksetzen_einer_Pose_laesst_die_anderen_Wahlen_der_Mod_stehen()
    {
        var book = new VariantBook();
        book.Choose(ChoiceTarget.ForPose(Ground1), Var("Multi", "Kitty"));
        book.Choose(ChoiceTarget.ForPose(Chair1), Var("Single", "Chair"));
        book.Choose(7, "Wave", Var("Multi", "Wave"));

        Assert.Equal(Pack, book.Release(ChoiceTarget.ForPose(Ground1)));

        Assert.Equal(2, book.ChoicesIn(Pack).Count);
        Assert.Null(book.ChosenFor(ChoiceTarget.ForPose(Ground1)));
        Assert.NotNull(book.ChosenFor(ChoiceTarget.ForPose(Chair1)));
        Assert.NotNull(book.ChosenFor(7));
        Assert.Null(book.Release(ChoiceTarget.ForPose(Ground1)));
    }

    [Fact]
    public void Posen_zuruecksetzen_nimmt_nur_die_Haltung_heraus()
    {
        var book = new VariantBook();
        book.Choose(ChoiceTarget.ForPose(Ground1), Var("Multi", "Kitty"));
        book.Choose(ChoiceTarget.ForPose(Ground2), Var("Multi", "Kitty"));
        book.Choose(ChoiceTarget.ForPose(new PoseRef(Stance.GroundSit, 3)), new Variant(Other));
        book.Choose(ChoiceTarget.ForPose(Chair1), Var("Single", "Chair"));
        book.Choose(7, "Wave", Var("Multi", "Wave"));

        Assert.True(book.HasChoiceIn(Stance.GroundSit));
        Assert.Equal([Pack, Other], book.ReleaseStance(Stance.GroundSit));

        Assert.False(book.HasChoiceIn(Stance.GroundSit));
        Assert.True(book.HasChoiceIn(Stance.Sit));
        Assert.NotNull(book.ChosenFor(7));
        Assert.Equal(2, book.ChoicesIn(Pack).Count);
        Assert.Empty(book.ChoicesIn(Other));
        Assert.Empty(book.ReleaseStance(Stance.Doze));
    }

    [Fact]
    public void Wahl_einer_Pose_ersetzt_die_bisherige_derselben_Pose()
    {
        var book = new VariantBook();
        book.Choose(ChoiceTarget.ForPose(Ground1), Var("Multi", "Kitty"));

        Assert.Equal([Pack, Other], book.Choose(ChoiceTarget.ForPose(Ground1), new Variant(Other)));
        Assert.Empty(book.ChoicesIn(Pack));
    }
}
