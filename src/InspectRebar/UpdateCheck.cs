using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using InspectRebar.Core;

namespace InspectRebar;

/// <summary>Once a day, in the background: is there a newer GitHub release? Never downloads or installs anything.</summary>
public static class UpdateCheck
{
    public const string Repo = "hafsidiq/InspectRebar";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";
    private const string Api = "https://api.github.com/repos/" + Repo + "/releases/latest";

    /// <summary>Tag of a newer release, once known (else null).</summary>
    public static string? Latest { get; private set; }

    public static Version Current => typeof(UpdateCheck).Assembly.GetName().Version ?? new Version(0, 0);

    private static string StateFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "InspectRebar", "update.json");

    public static void Start() => Task.Run(async () =>
    {
        try { await Run(); }
        catch (Exception) { /* offline or rate-limited: try again tomorrow */ }
    });

    private static async Task Run()
    {
        var state = Read();
        string? tag = state.tag;
        if (state.checkedUtc is null || DateTime.UtcNow - state.checkedUtc.Value > TimeSpan.FromDays(1))
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("InspectRebar/" + Current);
            using var doc = JsonDocument.Parse(await http.GetStringAsync(Api));
            tag = doc.RootElement.GetProperty("tag_name").GetString();
            Write(tag);
        }
        if (Versions.IsNewer(tag, Current)) Latest = tag;
    }

    private static (DateTime? checkedUtc, string? tag) Read()
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(StateFile));
            return (doc.RootElement.GetProperty("checked").GetDateTime(), doc.RootElement.GetProperty("tag").GetString());
        }
        catch (Exception) { return (null, null); }
    }

    private static void Write(string? tag)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
        File.WriteAllText(StateFile, JsonSerializer.Serialize(new { @checked = DateTime.UtcNow, tag }));
    }
}
