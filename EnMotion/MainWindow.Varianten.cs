using System.Numerics;
using Dalamud.Bindings.ImGui;
using EnMotion.Core;
using EnMotion.Ui;
using FFXIVClientStructs.FFXIV.Client.Game.Control;

namespace EnMotion;

public sealed partial class MainWindow
{
    // Die Mod-Listen der Rechtsklick-Menues: eine Liste fuer Emote, Pose und "Posen dieser Haltung",
    // alle mit demselben Suchfeld darueber.

    /// <summary>Eine Zeile der Liste: die Variante und, wo sie Posen aendert, der Zusatz mit den Posen.</summary>
    private sealed record VarZeile(Variant Variant, string? Zusatz = null);

    private string variantSuche = string.Empty;

    // Was die Menues zuletzt von Penumbra gelesen haben; erst beim Oeffnen und nach einer Wahl neu.
    private uint variantEmote;
    private Variant? wirkend;
    private Dictionary<PoseRef, Variant?> wirkendPosen = [];
    private PoseRef? variantPose;

    private static string Bezeichnung(Variant v, bool alleine) =>
        v.Option ?? (alleine ? v.Mod.Name : Loc.T("Default", "Standard"));

    private static string ZeilenText(VarZeile z, bool alleine) =>
        Bezeichnung(z.Variant, alleine) + (z.Zusatz is null ? string.Empty : "  " + z.Zusatz);

    private static bool Alleine(IReadOnlyList<VarZeile> g) => g.Count == 1 && !g[0].Variant.IsOption;

    /// <summary>Breite der Liste ohne Filter, damit das Menue beim Tippen nicht in der Breite springt.</summary>
    private static float VariantenBreite(IReadOnlyList<VarZeile> zeilen)
    {
        var breite = 0f;

        foreach (var g in zeilen.GroupBy(z => z.Variant.Mod).Select(g => g.ToList()))
        {
            var alleine = Alleine(g);
            breite = Math.Max(breite, ImGui.CalcTextSize(g[0].Variant.Mod.Name).X);
            foreach (var z in g)
                breite = Math.Max(breite, ImGui.CalcTextSize(ZeilenText(z, alleine)).X + Widgets.S(16f));
        }

        return breite + Widgets.S(40f);
    }

    /// <summary>
    /// Das Suchfeld ueber den Listen. Es ist immer da, auch wenn die Liste nicht scrollt; beim Erscheinen des
    /// Menues ist es leer und hat den Fokus, danach nicht mehr, damit es nicht jedem Klick den Fokus nimmt.
    /// </summary>
    private void DrawVariantenSuche(float breite)
    {
        if (ImGui.IsWindowAppearing())
        {
            variantSuche = string.Empty;
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(Math.Max(breite, Widgets.S(160f)));
        ImGui.InputTextWithHint("##variantsuche", Suchhinweis, ref variantSuche, 64);
    }

    /// <summary>
    /// Die Varianten nach Mod gruppiert: der Mod-Name als Ueberschrift, darunter die Optionen. Eine Mod, deren
    /// Aenderung nur in den Standarddateien liegt, ist ein einzelner Eintrag. Bei hoher Liste scrollt sie; passt
    /// nichts zur Suche, sagt das eine gedaempfte Zeile.
    /// </summary>
    private void DrawVariantenListe(string id, IReadOnlyList<VarZeile> zeilen, float breite,
        Func<Variant, bool> haken, Action<Variant> waehlen, Func<Variant, string> hinweis)
    {
        var treffer = VariantSearch.Filter(zeilen, variantSuche, z => z.Variant);

        if (treffer.Count == 0)
        {
            ImGui.TextColored(Theme.Muted, Loc.T("No match", "Kein Treffer"));
            return;
        }

        var gruppen = treffer.GroupBy(z => z.Variant.Mod).Select(g => g.ToList()).ToList();
        var anzahl = gruppen.Sum(g => Alleine(g) ? 1 : g.Count + 1);
        var inhalt = anzahl * ImGui.GetTextLineHeightWithSpacing();
        var hoehe = Math.Min(inhalt + Widgets.S(4f), Widgets.S(320f));
        var scroll = inhalt > Widgets.S(320f) ? Widgets.S(18f) : 0f;

        if (!ImGui.BeginChild($"##{id}", new Vector2(breite + scroll, hoehe)))
        {
            ImGui.EndChild();
            return;
        }

        foreach (var g in gruppen)
        {
            var alleine = Alleine(g);

            if (!alleine)
                ImGui.TextColored(Theme.AccentLight, g[0].Variant.Mod.Name);

            foreach (var zeile in g)
            {
                var v = zeile.Variant;
                var schluessel = $"{v.Mod.Directory}/{v.Group}/{v.Option}";

                if (!alleine)
                    ImGui.Indent(Widgets.S(8f));

                if (ImGui.MenuItem($"{ZeilenText(zeile, alleine)}##{schluessel}", string.Empty, haken(v), true))
                    waehlen(v);

                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip(hinweis(v));

                if (!alleine)
                    ImGui.Unindent(Widgets.S(8f));
            }
        }

        ImGui.EndChild();
    }

    private static string StanceName(Stance stance) => PoseController.Describe((EmoteController.PoseType)(byte)stance);

    /// <summary>Posen als Text, in der Oberflaeche ab 1 gezaehlt, je Haltung eine Gruppe: "Pose 2, 3, 4".</summary>
    private static string PosenText(IEnumerable<PoseRef> posen, bool mitHaltung) =>
        string.Join("; ", posen
            .GroupBy(p => p.Stance)
            .Select(g => (mitHaltung ? StanceName(g.Key) + ": " : string.Empty)
                + "Pose " + string.Join(", ", g.Select(p => p.Index + 1).Order())));

    /// <summary>
    /// Tooltip einer Variante: die Gruppe und was sie ausser dem Gewaehlten sonst aendert. Welche Emotes und Posen
    /// schon ueber den Ort der Wahl erkennbar sind, bestimmen die beiden Filter.
    /// </summary>
    private static string VariantenHinweis(Variant variant, Func<string, bool> andereEmote, Func<PoseRef, bool> anderePosen,
        string nichtsWeiter)
    {
        const int Grenze = 8;

        var emotes = ModdedEmotes.Index.EmotesOf(variant).Where(andereEmote).ToList();
        var posen = ModdedEmotes.Index.PosesOf(variant).Where(anderePosen).ToList();

        var zeilen = new List<string>();

        if (variant.Group is not null)
            zeilen.Add($"{Loc.T("Group", "Gruppe")}: {variant.Group}");

        if (emotes.Count > 0)
        {
            var liste = string.Join(", ", emotes.Take(Grenze));
            if (emotes.Count > Grenze)
                liste += Loc.T($" and {emotes.Count - Grenze} more", $" und {emotes.Count - Grenze} weitere");

            zeilen.Add(Loc.T($"Also changes: {liste}", $"Ändert auch: {liste}"));
        }

        if (posen.Count > 0)
        {
            var liste = PosenText(posen, true);
            zeilen.Add(Loc.T($"Also changes poses: {liste}", $"Ändert auch Posen: {liste}"));
        }

        if (emotes.Count == 0 && posen.Count == 0)
            zeilen.Add(nichtsWeiter);

        return string.Join("\n", zeilen);
    }

    /// <summary>
    /// Die Variantenabschnitte im Menue eines Emotes: das Emote selbst und, bei einem Sitz-Emote, "Posen dieser
    /// Haltung". Beide teilen ein Suchfeld, das unter der ersten Ueberschrift steht.
    /// </summary>
    private void DrawEmoteVarianten(ModdedEmote m)
    {
        var id = m.Emote.Id;
        var name = m.Emote.Name;
        var index = ModdedEmotes.Index;
        var stance = ModdedEmotes.StanceOf(id);

        var emoteZeilen = index.VariantsOf(name).Select(e => new VarZeile(e.Variant)).ToList();
        var haltungVarianten = stance is { } s ? index.StanceVariantsOf(s) : [];

        if (emoteZeilen.Count == 0 && haltungVarianten.Count == 0)
            return;

        ImGui.Separator();

        // Penumbra wird beim Oeffnen des Menues und nach einer Wahl gefragt, nicht in jedem Frame.
        if (ImGui.IsWindowAppearing() || variantEmote != id)
        {
            wirkend = emoteZeilen.Count > 0 ? ModVariants.Effective(m) : null;
            wirkendPosen = stance is { } st && haltungVarianten.Count > 0 ? ModVariants.EffectiveInStance(st) : [];
            variantEmote = id;
        }

        var haltungZeilen = haltungVarianten
            .Select(v => new VarZeile(v.Entry.Variant, PosenText(v.Poses, false)))
            .ToList();
        var breite = Math.Max(VariantenBreite(emoteZeilen), VariantenBreite(haltungZeilen));
        var suche = false;

        void Suchfeld()
        {
            if (suche)
                return;

            DrawVariantenSuche(breite);
            suche = true;
        }

        if (emoteZeilen.Count > 0)
        {
            ImGui.TextColored(Theme.Muted, Loc.T("Variant", "Variante"));
            Suchfeld();

            // Der Pfad des Emotes selbst ist Index 0 der Haltung und steht schon in diesem Abschnitt.
            DrawVariantenListe("varianten", emoteZeilen, breite,
                v => v == wirkend,
                v =>
                {
                    ModVariants.Choose(m, v);
                    variantEmote = 0;
                },
                v => VariantenHinweis(v,
                    e => !string.Equals(e, name, StringComparison.CurrentCultureIgnoreCase),
                    p => !(p.Stance == stance && p.Index == 0),
                    Loc.T("Changes no other emote.", "Ändert kein weiteres Emote.")));

            if (ModVariants.HasChoice(id)
                && ImGui.Selectable(Loc.T("Back to Penumbra setting", "Zurück zur Penumbra-Einstellung")))
            {
                ModVariants.Reset(m);
                variantEmote = 0;
            }
        }

        if (stance is { } haltung && haltungVarianten.Count > 0)
        {
            ImGui.TextColored(Theme.Muted, Loc.T("Poses of this stance", "Posen dieser Haltung"));
            Suchfeld();

            DrawVariantenListe("haltungsvarianten", haltungZeilen, breite,
                v => HatAllePosen(v, haltung),
                v =>
                {
                    ModVariants.ChooseStance(haltung, v);
                    variantEmote = 0;
                },
                v => VariantenHinweis(v, _ => true,
                    p => !(p.Stance == haltung && p.Index >= 1),
                    Loc.T("Changes nothing else.", "Ändert nichts weiter.")));

            if (ModVariants.HasPoseChoices(haltung)
                && ImGui.Selectable(Loc.T("Reset poses", "Posen zurücksetzen")))
            {
                ModVariants.ResetStance(haltung);
                variantEmote = 0;
            }
        }
    }

    /// <summary>Ob die Variante fuer jede ihrer Posen ab Index 1 in der Haltung wirkt.</summary>
    private bool HatAllePosen(Variant v, Stance haltung)
    {
        var posen = ModdedEmotes.Index.PosesOf(v).Where(p => p.Stance == haltung && p.Index >= 1).ToList();
        return posen.Count > 0 && posen.All(p => wirkendPosen.TryGetValue(p, out var w) && w == v);
    }

    /// <summary>Der Abschnitt "Variante" im Menue einer Pose, falls Mods sie aendern.</summary>
    private void DrawPoseVarianten(EmoteController.PoseType typ, byte index)
    {
        if (!Enum.IsDefined((Stance)(byte)typ))
            return;

        var pose = new PoseRef((Stance)(byte)typ, index);
        var zeilen = ModdedEmotes.Index.VariantsOf(pose).Select(e => new VarZeile(e.Variant)).ToList();

        if (zeilen.Count == 0)
            return;

        ImGui.Separator();
        ImGui.TextColored(Theme.Muted, Loc.T("Variant", "Variante"));

        if (ImGui.IsWindowAppearing() || variantPose != pose)
        {
            wirkend = ModVariants.Effective(pose);
            variantPose = pose;
        }

        var breite = VariantenBreite(zeilen);
        DrawVariantenSuche(breite);

        DrawVariantenListe("posenvarianten", zeilen, breite,
            v => v == wirkend,
            v =>
            {
                ModVariants.Choose(pose, v);
                variantPose = null;
            },
            v => VariantenHinweis(v, _ => true, p => p != pose,
                Loc.T("Changes no other pose.", "Ändert keine weitere Pose.")));

        if (ModVariants.HasChoice(pose)
            && ImGui.Selectable(Loc.T("Back to Penumbra setting", "Zurück zur Penumbra-Einstellung")))
        {
            ModVariants.Reset(pose);
            variantPose = null;
        }
    }
}
