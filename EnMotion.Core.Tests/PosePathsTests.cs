using EnMotion.Core;
using Xunit;

namespace EnMotion.Core.Tests;

public class PosePathsTests
{
    private const string Base = "chara/human/c0101/animation/a0001/bt_common/";

    [Theory]
    [InlineData("resident/idle.pap", Stance.Idle, 0)]
    [InlineData("emote/pose01_loop.pap", Stance.Idle, 1)]
    [InlineData("emote/pose01_start.pap", Stance.Idle, 1)]
    [InlineData("emote/pose06_loop.pap", Stance.Idle, 6)]
    [InlineData("emote/sit.pap", Stance.Sit, 0)]
    [InlineData("emote/s_pose01_loop.pap", Stance.Sit, 1)]
    [InlineData("emote/s_pose04_start.pap", Stance.Sit, 4)]
    [InlineData("emote/jmn.pap", Stance.GroundSit, 0)]
    [InlineData("emote/j_pose01_loop.pap", Stance.GroundSit, 1)]
    [InlineData("emote/j_pose03_start.pap", Stance.GroundSit, 3)]
    [InlineData("emote/bed_liedown_loop.pap", Stance.Doze, 0)]
    [InlineData("emote/l_pose01_loop.pap", Stance.Doze, 1)]
    [InlineData("emote/l_pose02_start.pap", Stance.Doze, 2)]
    public void Jede_Zeile_der_Tabelle(string file, Stance stance, int index)
    {
        Assert.Equal(new PoseRef(stance, index), PosePaths.Of(Base + file));
    }

    [Fact]
    public void Rueckstriche_Grossbuchstaben_und_andere_Skelette()
    {
        Assert.Equal(new PoseRef(Stance.GroundSit, 2),
            PosePaths.Of("CHARA\\human\\c1801\\animation\\a0001\\bt_common\\emote\\J_Pose02_Loop.pap"));
        Assert.Equal(new PoseRef(Stance.Idle, 1), PosePaths.Of("chara/human/c0101/animation/a0002/bt_common/emote/pose01_loop.pap"));
    }

    [Theory]
    [InlineData("chara/human/c0101/animation/a0001/bt_2km_emp/emote/b_pose01_loop.pap")]
    [InlineData("chara/human/c0101/animation/a0001/bt_stf_sld/resident/idle.pap")]
    [InlineData("chara/human/c0101/animation/a0001/bt_common/emote/pose01_center_loop.pap")]
    [InlineData("chara/human/c0101/animation/a0001/bt_common/emote/dance_female_loop.pap")]
    [InlineData("chara/human/c0101/animation/a0001/bt_common/emote/stroke_top.pap")]
    [InlineData("chara/human/c0101/animation/a0001/bt_common/emote/pose01_loop.tmb")]
    [InlineData("chara/human/c0101/animation/a0001/bt_common/emote/pose1_loop.pap")]
    [InlineData("chara/human/c0101/animation/a0001/bt_common/emote_sp/pose01_loop.pap")]
    [InlineData("vfx/ocn/clickphone.avfx")]
    // Ziffern anderer Schriften passen in .NET auf \d; aus einer fremden Mod duerfen sie keine Ausnahme ausloesen.
    [InlineData("chara/human/c0101/animation/a0001/bt_common/emote/j_pose\u0661\u0662_loop.pap")]
    public void Anderes_ergibt_nichts(string path)
    {
        Assert.Null(PosePaths.Of(path));
    }

    [Theory]
    [InlineData("emote/sit", Stance.Sit)]
    [InlineData("emote/jmn", Stance.GroundSit)]
    [InlineData("emote/bed_liedown_loop", Stance.Doze)]
    public void Nullpose_Schluessel(string key, Stance stance)
    {
        Assert.Equal(stance, PosePaths.StanceOfZeroKey(key));
        Assert.Equal(new PoseRef(stance, 0), PosePaths.OfKey(key));
    }

    [Fact]
    public void Zahlen_der_Haltungen_stimmen_mit_PoseType_ueberein()
    {
        Assert.Equal([0, 2, 3, 4], Enum.GetValues<Stance>().Select(s => (int)s));
    }
}
