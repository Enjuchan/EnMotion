namespace EnMotion.Core;

/// <summary>Filtert Varianten nach einem Suchtext fuer die Mod-Listen der Menues.</summary>
public static class VariantSearch
{
    /// <summary>
    /// Behaelt die Eintraege, bei denen der Text (ohne Gross-/Kleinschreibung) im Namen der Mod, der Gruppe oder
    /// der Option steht. Passt der Mod-Name, bleiben alle ihre Eintraege; leerer Text laesst alles stehen.
    /// </summary>
    public static IReadOnlyList<T> Filter<T>(IEnumerable<T> entries, string text, Func<T, Variant> variantOf)
    {
        var term = text.Trim();
        if (term.Length == 0)
            return entries.ToList();

        bool Hit(string? name) => name?.Contains(term, StringComparison.CurrentCultureIgnoreCase) ?? false;

        return entries
            .Where(e =>
            {
                var v = variantOf(e);
                return Hit(v.Mod.Name) || Hit(v.Group) || Hit(v.Option);
            })
            .ToList();
    }
}
