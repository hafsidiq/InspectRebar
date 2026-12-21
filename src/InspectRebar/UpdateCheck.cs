using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using InspectRebar.Core;

namespace InspectRebar;

/// <summary>Once a day, in the background: is there a newer GitHub release? Only when the user clicks Update is its
/// installer downloaded (from this repository's GitHub release), and it runs after Revit closes.</summary>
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

    /// <summary>False when the user turned update checks off (installer option, settings.ini [updates] check=0).</summary>
    public static bool Enabled
    {
        get
        {
            try
            {
                var ini = Path.Combine(Path.GetDirectoryName(StateFile)!, "settings.ini");
                return !File.Exists(ini) || !File.ReadAllText(ini).Replace(" ", "").Contains("check=0");
            }
            catch (Exception) { return true; }
        }
    }

    public static void Start() { if (Enabled) Run0(); }

    private static void Run0() => Task.Run(async () =>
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

    /// <summary>Downloaded installer waiting for Revit to close, or null.</summary>
    public static string? Pending { get; private set; }

    /// <summary>Download the installer of the latest release (the user clicked Update).</summary>
    public static async Task Download(string tag)
    {
        var url = $"https://github.com/{Repo}/releases/download/{tag}/InspectRebar-Setup-{tag}.exe";
        var dir = Path.Combine(Path.GetTempPath(), "InspectRebar");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"InspectRebar-Setup-{tag}.exe");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("InspectRebar/" + Current);
        var bytes = await http.GetByteArrayAsync(url);
        if (bytes.Length < 100_000 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z')
            throw new InvalidDataException("The download is not an installer.");
        await File.WriteAllBytesAsync(file, bytes);
        Pending = file;
    }

    /// <summary>Revit is closing: run the downloaded installer once this Revit process has ended.</summary>
    public static void RunPending()
    {
        if (Pending is null || !File.Exists(Pending)) return;
        var pid = Environment.ProcessId;
        // wait for every Revit (the add-in DLL is loaded by each), never close one
        var script = $"Wait-Process -Id {pid} -ErrorAction SilentlyContinue; while (Get-Process Revit -ErrorAction SilentlyContinue) {{ Start-Sleep 5 }}; Start-Process -FilePath '{Pending.Replace("'", "''")}' -ArgumentList '/SILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCLOSEAPPLICATIONS'";
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe",
            "-NoProfile -WindowStyle Hidden -Command \"" + script + "\"") { UseShellExecute = false, CreateNoWindow = true });
        Pending = null;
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
