using System;
using System.Text.RegularExpressions;
using static PluginShared.Texts;

namespace PluginShared;

/// <summary>Readable names for passive points. Internal ids like "sorcerer_start2" are never shown.</summary>
public static partial class PassiveNames
{
    /// <summary>Substitute if the game provides no name: kind of point and where it leads.</summary>
    public static string Substitute(string id, string note)
    {
        id ??= "";
        var text = Markup.PlainText(note);
        var ascendancy = id.StartsWith("Ascendancy", StringComparison.OrdinalIgnoreCase);
        var kind = AttributeRegex().IsMatch(id) ? L("Attribute", "Attribut")
            : id.Contains("jewel", StringComparison.OrdinalIgnoreCase) ? L("Jewel socket", "Juwelenfassung")
            : id.Contains("keystone", StringComparison.OrdinalIgnoreCase) ? "Keystone"
            : id.Contains("notable", StringComparison.OrdinalIgnoreCase) ? ascendancy ? L("Ascendancy notable", "Aszendenz-Notable") : "Notable"
            : ascendancy ? L("Ascendancy passive", "Aszendenzpunkt")
            : L("Small passive", "Kleiner Passivpunkt");

        if (Choice(text) is { } choice) return $"{kind}: {choice}";
        return RemoveRegex().Match(text) is { Success: true } m ? kind + L(" toward ", " Richtung ") + m.Groups[1].Value.Trim() : kind;
    }

    /// <summary>"Choose Intelligence" in the note: belongs to the name, otherwise it would only say "Attribute".</summary>
    public static string Choice(string plainText) =>
        ChoiceRegex().Match(plainText ?? "") is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Some builds give the name of the next point in the note.</summary>
    public static string NextFromNote(string note) =>
        NextRegex().Match(Markup.PlainText(note)) is { Success: true } m ? m.Groups[1].Value.Trim() : null;

    /// <summary>Level from the header of the note ("Step 9, level 10", "trial of area level 22"), otherwise 0.</summary>
    public static int LevelFromNote(string note) =>
        LevelRegex().Match(Markup.PlainText(note)) is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;

    [GeneratedRegex(@"^[^\n]*\blevel (\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex LevelRegex();

    [GeneratedRegex(@"^(intelligence|strength|dexterity|attribute)_?\d", RegexOptions.IgnoreCase)]
    private static partial Regex AttributeRegex();

    [GeneratedRegex(@"On the way to ([^\n]+)", RegexOptions.IgnoreCase)]
    private static partial Regex RemoveRegex();

    [GeneratedRegex(@"\bChoose (Intelligence|Strength|Dexterity)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ChoiceRegex();

    [GeneratedRegex(@"Next node: ([^\n]+)", RegexOptions.IgnoreCase)]
    private static partial Regex NextRegex();
}
