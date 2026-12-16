using EnMotion.Core;
using Xunit;

namespace EnMotion.Core.Tests;

public class VariantSearchTests
{
    private static readonly ModRef Nightlife = new("n", "Eorzean Nightlife");
    private static readonly ModRef Cats = new("c", "Cat Poses");

    private static readonly List<Variant> All =
    [
        new(Nightlife, "Mittens", "Kitty Cuddles"),
        new(Nightlife, "Mittens", "Plain"),
        new(Nightlife, "Chairs", "Cosy"),
        new(Cats),
        new(Cats, "Group", "Sleepy"),
    ];

    private static IReadOnlyList<Variant> Filter(string text) => VariantSearch.Filter(All, text, v => v);

    [Fact]
    public void Leerer_Text_laesst_alles_stehen()
    {
        Assert.Equal(All, Filter(""));
        Assert.Equal(All, Filter("   "));
    }

    [Fact]
    public void Mod_Name_behaelt_die_ganze_Mod_ohne_Beachtung_der_Schreibweise()
    {
        Assert.Equal(All.Take(3), Filter("NIGHT"));
        Assert.Equal(All.Skip(3), Filter("cat poses"));
    }

    [Fact]
    public void Option_behaelt_die_Mod_mit_den_passenden_Optionen()
    {
        Assert.Equal([All[0]], Filter("kitty"));
        Assert.Equal([All[4]], Filter("sleep"));
    }

    [Fact]
    public void Gruppenname_trifft_alle_Optionen_der_Gruppe()
    {
        Assert.Equal([All[0], All[1]], Filter("mitten"));
    }

    [Fact]
    public void Text_ohne_Treffer_ergibt_eine_leere_Liste()
    {
        Assert.Empty(Filter("zzz"));
    }

    [Fact]
    public void Umgebende_Leerzeichen_zaehlen_nicht()
    {
        Assert.Equal([All[2]], Filter("  cosy "));
    }
}
