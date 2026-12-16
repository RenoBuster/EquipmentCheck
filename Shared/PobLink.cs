using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using static PluginShared.Texts;

namespace PluginShared;

/// <summary>Something the player can read and act on, not a failure of the plugin.</summary>
public class ImportException(string message) : Exception(message);

/// <summary>
/// Gets a Path of Building build from a link or a code. The only place where the plugins use the network: only when the player
/// presses the button, only for this one link, and only from the sites Path of Building itself knows.
/// </summary>
public static partial class PobLink
{
    private const int MaxDownload = 8_000_000, MaxBuild = 40_000_000;

    // The same sites and addresses as in Path of Building (src/Modules/BuildSiteTools.lua). Group 1 is the id of the build
    private static readonly (Regex Link, string Download)[] Sites =
    [
        (new Regex(@"^pobb\.in/(?:u/[\w-]+/)?([\w-]+)", RegexOptions.IgnoreCase), "https://pobb.in/pob/{0}"),
        (new Regex(@"^(?:www\.)?poe2?\.ninja/(?:poe2/)?pob/(?:raw/)?([\w-]+)", RegexOptions.IgnoreCase), "https://poe.ninja/poe2/pob/raw/{0}"),
        (new Regex(@"^(?:www\.)?maxroll\.gg/poe2/pob/([\w-]+)", RegexOptions.IgnoreCase), "https://maxroll.gg/poe2/api/pob/{0}"),
        (new Regex(@"^pob\.codes/b/([\w-]+)", RegexOptions.IgnoreCase), "https://api.pob.codes/{0}/raw"),
        (new Regex(@"^(?:www\.)?poe2db\.tw/(?:\w+/)?pob/([\w-]+)", RegexOptions.IgnoreCase), "https://poe2db.tw/pob/{0}/raw"),
        (new Regex(@"^(?:www\.)?pastebin\.com/(?:raw/)?(\w+)", RegexOptions.IgnoreCase), "https://pastebin.com/raw/{0}"),
        (new Regex(@"^(?:www\.)?rentry\.co/(?:paste/)?(\w+)", RegexOptions.IgnoreCase), "https://rentry.co/paste/{0}/raw")
    ];

    public const string SiteNames = "pobb.in, poe.ninja, maxroll.gg, pob.codes, poe2db.tw, pastebin.com, rentry.co";

    private static readonly Lazy<HttpClient> Http = new(() =>
    {
        var client = new HttpClient(new HttpClientHandler { MaxAutomaticRedirections = 3, AutomaticDecompression = DecompressionMethods.All })
            { Timeout = TimeSpan.FromSeconds(25), MaxResponseContentBufferSize = MaxDownload };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; PoB2-Import)");
        return client;
    });

    /// <summary>Address of the raw build. Null: not a link of a known site.</summary>
    public static string DownloadAddress(string text)
    {
        text = SchemeRegex().Replace(text?.Trim() ?? "", "");
        foreach (var (link, download) in Sites)
            if (link.Match(text) is { Success: true } m) return string.Format(download, m.Groups[1].Value);
        return null;
    }

    /// <summary>The build as XML, from a link or a pasted code.</summary>
    public static async Task<string> Fetch(string text, CancellationToken cancel = default)
    {
        text = text?.Trim() ?? "";
        if (text.Length == 0) throw new ImportException(L("Copy a Path of Building link first.", "Kopiere zuerst einen Path-of-Building-Link."));
        if (DownloadAddress(text) is not { } address)
        {
            if (SchemeRegex().IsMatch(text) || text.Length < 100) throw new ImportException(L("This is not a Path of Building link.", "Das ist kein Path-of-Building-Link."));
            return Decode(text);
        }

        string answer;
        try
        {
            using var response = await Http.Value.GetAsync(address, cancel).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new ImportException(response.StatusCode == HttpStatusCode.NotFound
                    ? L("This build does not exist (any more).", "Diesen Build gibt es nicht (mehr).")
                    : L($"The site refused ({(int)response.StatusCode}). Copy the code instead of the link, that works without the site.", $"Die Seite lehnt ab ({(int)response.StatusCode}). Kopiere statt des Links den Code, das geht ohne die Seite."));
            answer = await response.Content.ReadAsStringAsync(cancel).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            throw new ImportException(L("The site does not answer: ", "Die Seite antwortet nicht: ") + ex.Message);
        }

        return Decode(answer);
    }

    /// <summary>A Path of Building code is XML, compressed with zlib and written as Base64 for addresses.</summary>
    public static string Decode(string code)
    {
        code = code?.Trim() ?? "";
        if (code.StartsWith("<?xml", StringComparison.Ordinal) || code.StartsWith("<PathOfBuilding", StringComparison.Ordinal)) return code;
        ImportException NoCode() => new(L("There is no Path of Building code behind this.", "Dahinter steckt kein Path-of-Building-Code."));
        code = WhitespaceRegex().Replace(code, "");
        if (code.Length < 40 || !CodeRegex().IsMatch(code)) throw NoCode();
        try
        {
            code = code.Replace('-', '+').Replace('_', '/').TrimEnd('=');
            using var zip = new ZLibStream(new MemoryStream(Convert.FromBase64String(code.PadRight((code.Length + 3) / 4 * 4, '='))), CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            for (int n; (n = zip.Read(buffer)) > 0;)
            {
                output.Write(buffer, 0, n);
                if (output.Length > MaxBuild) throw NoCode(); // a few kilobytes can be made to unpack to gigabytes
            }

            return Encoding.UTF8.GetString(output.GetBuffer(), 0, (int)output.Length);
        }
        catch (Exception ex) when (ex is FormatException or InvalidDataException)
        {
            throw NoCode();
        }
    }

    [GeneratedRegex(@"^https?://", RegexOptions.IgnoreCase)] private static partial Regex SchemeRegex();
    [GeneratedRegex(@"\s+")] private static partial Regex WhitespaceRegex();
    [GeneratedRegex(@"^[A-Za-z0-9+/_=-]+$")] private static partial Regex CodeRegex();
}
