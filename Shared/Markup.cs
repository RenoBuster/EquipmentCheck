using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

namespace PluginShared;

public readonly record struct Piece(string Text, Vector4? Colour);

/// <summary>Splits the notes of the game (&lt;gold&gt;{...}, &lt;rgb(1,2,3)&gt;{...}, nested) into coloured lines.</summary>
public static partial class Markup
{
    [GeneratedRegex(@"\G<([^<>{}]+)>\{")]
    private static partial Regex TagRegex();

    public static List<List<Piece>> Lines(string text)
    {
        var lines = new List<List<Piece>> { new() };
        if (string.IsNullOrEmpty(text)) return lines;
        text = Clean(text);

        var colours = new Stack<Vector4?>();
        Vector4? colour = null;
        var buffer = new StringBuilder();

        void Clear()
        {
            if (buffer.Length == 0) return;
            lines[^1].Add(new Piece(buffer.ToString(), colour));
            buffer.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '<' && TagRegex().Match(text, i) is { Success: true } m)
            {
                Clear();
                colours.Push(colour);
                colour = ColourOf(m.Groups[1].Value) ?? colour;
                i += m.Length - 1;
            }
            else if (c == '}' && colours.Count > 0)
            {
                Clear();
                colour = colours.Pop();
            }
            else if (c == '\n')
            {
                Clear();
                lines.Add([]);
            }
            else buffer.Append(c);
        }

        Clear();
        while (lines.Count > 1 && lines[^1].Count == 0) lines.RemoveAt(lines.Count - 1);
        return lines;
    }

    public static string PlainText(string text) =>
        string.Join("\n", Lines(text).Select(z => string.Concat(z.Select(s => s.Text))));

    /// <summary>First meaningful line, without "Step 3, level 4" and plain level information.</summary>
    public static string Short(string text, int max = 90)
    {
        foreach (var line in PlainText(text).Split('\n').Select(x => x.Trim()))
        {
            if (line.Length == 0 || Header().IsMatch(line)) continue;
            return line.Length <= max ? line : line[..(max - 3)] + "...";
        }

        return "";
    }

    [GeneratedRegex(@"^(Step \d+|Allocation Step|Ascendancy point \d+|Level \d+-\d+(, then take it out)?$|From level \d+$|-*$)", RegexOptions.IgnoreCase)]
    private static partial Regex Header();

    // The overlay font only contains Latin-1 and Cyrillic
    private static string Clean(string t) => t.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\t", "  ")
        .Replace('\u2013', '-').Replace('\u2014', '-').Replace('\u2212', '-').Replace('\u2018', '\'').Replace('\u2019', '\'')
        .Replace('\u201C', '"').Replace('\u201D', '"').Replace("\u2026", "...").Replace('\u2022', '-').Replace("\u2192", "->").Replace("\u2265", ">=").Replace("\u2264", "<=");

    private static Vector4? ColourOf(string tagName)
    {
        tagName = tagName.Trim().ToLowerInvariant();
        if (tagName.StartsWith("rgb(") && tagName.EndsWith(')'))
        {
            var parts = tagName[4..^1].Split(',');
            if (parts.Length >= 3 && parts.Take(3).All(x => float.TryParse(x, NumberStyles.Float, CultureInfo.InvariantCulture, out _)))
            {
                var v = parts.Take(3).Select(x => Math.Clamp(float.Parse(x, CultureInfo.InvariantCulture) / 255f, 0, 1)).ToArray();
                return new Vector4(v[0], v[1], v[2], 1);
            }

            return null;
        }

        return tagName switch
        {
            "gold" or "yellow" => new Vector4(1f, 0.84f, 0.4f, 1),
            "green" => new Vector4(0.5f, 0.9f, 0.5f, 1),
            "red" => new Vector4(1f, 0.45f, 0.4f, 1),
            "blue" => new Vector4(0.55f, 0.7f, 1f, 1),
            "orange" => new Vector4(1f, 0.65f, 0.3f, 1),
            "grey" or "gray" => new Vector4(0.62f, 0.62f, 0.62f, 1),
            "white" => new Vector4(1, 1, 1, 1),
            "indigo" or "violet" => new Vector4(0.75f, 0.6f, 1f, 1),
            "bronze" or "unique" => new Vector4(0.85f, 0.6f, 0.35f, 1),
            "silver" => new Vector4(0.8f, 0.83f, 0.87f, 1),
            "black" => new Vector4(0.5f, 0.5f, 0.5f, 1), // real black would be invisible on the dark window
            "b" => null, // the overlay font knows no bold, italic or sizes
            _ => null
        };
    }
}
