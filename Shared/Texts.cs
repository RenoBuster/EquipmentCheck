using System;
using System.Collections.Generic;
using System.Linq;

namespace PluginShared;

/// <summary>
/// Texts in two languages. English is the primary language and the fallback for every client that is not German.
/// Usage: L("English", "Deutsch"), with "using static" on this class.
/// </summary>
public static class Texts
{
    public const string Auto = "Auto (game client)";
    public const string English = "English";
    public const string GermanName = "Deutsch";

    /// <summary>Items whose name differs in every client. They reveal the language of the game data.</summary>
    public static readonly (string FilePath, string English)[] Samples =
    [
        ("Metadata/Items/Currency/CurrencyRerollRare", "Chaos Orb"),
        ("Metadata/Items/Currency/CurrencyAddModToRare", "Exalted Orb"),
        ("Metadata/Items/Currency/CurrencyCorrupt", "Vaal Orb"),
    ];

    public static bool German { get; set; }

    public static string L(string en, string de) => German ? de : en;

    /// <summary>"en", "de", "other", or null if no names are readable yet.</summary>
    public static string DetectClient(Func<string, string> nameOf)
    {
        var names = new List<(string Name, string English)>();
        foreach (var (path, english) in Samples)
            if (nameOf(path) is { Length: > 0 } name)
                names.Add((name, english));
        if (names.Count == 0) return null;
        if (names.Any(x => x.Name.Equals(x.English, StringComparison.OrdinalIgnoreCase))) return "en";
        return names.Any(x => x.Name.Contains("sphäre", StringComparison.OrdinalIgnoreCase)) ? "de" : "other";
    }

    public static bool ChooseGerman(string setting, string client) => setting switch
    {
        GermanName => true,
        English => false,
        _ => client == "de"
    };
}
