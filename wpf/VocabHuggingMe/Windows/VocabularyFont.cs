using System.Windows.Media;
using FontFamily = System.Windows.Media.FontFamily;

namespace VocabHuggingMe.Windows;

internal static class VocabularyFont
{
    public static FontFamily Family { get; } = CreateFamily();

    private static FontFamily CreateFamily()
    {
        const string body = "Microsoft YaHei UI";
        var original = new FontFamily(body);
        var family = new FontFamily
        {
            Baseline = original.Baseline,
            LineSpacing = original.LineSpacing
        };
        // YaHei lacks ⓪. Map it and ①–⑳ together so fallback cannot mix their metrics.
        family.FamilyMaps.Add(new FontFamilyMap
        {
            Unicode = "24EA,2460-2473",
            Target = "Segoe UI Symbol"
        });
        family.FamilyMaps.Add(new FontFamilyMap { Target = body });
        return family;
    }
}
