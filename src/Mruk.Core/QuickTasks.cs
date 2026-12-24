using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mruk.Core;

public sealed record Place(string Name, double Latitude, double Longitude);

/// <summary>The tasks that need nothing from the user.</summary>
public enum Trick { Clock, Decision, Computer, Weather }

/// <summary>Small things he can answer without any AI.</summary>
public static partial class QuickTasks
{
    private static readonly CultureInfo Words = CultureInfo.GetCultureInfo("en-GB");
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };

    private static BubbleLine Headline(string text) => new(LineKind.Headline, text);
    private static BubbleLine Point(string text) => new(LineKind.Point, text);

    public static IReadOnlyList<BubbleLine> Clock(DateTime now)
    {
        var left = (new DateTime(now.Year, 12, 31) - now.Date).Days;
        return
        [
            Headline(now.ToString("HH:mm", Words)),
            Point(now.ToString("dddd, d MMMM yyyy", Words)),
            Point($"Week {ISOWeek.GetWeekOfYear(now)}, " + left switch { 0 => "last day of the year", 1 => "1 day left this year", _ => $"{left} days left this year" }),
        ];
    }

    // ---- This Mac

    [GeneratedRegex(@"([\d.]+)% idle")] private static partial Regex Idle();
    [GeneratedRegex(@"free percentage:\s*(\d+)%")] private static partial Regex Free();
    [GeneratedRegex(@"InternalBattery.*?(\d+)%;\s*([^;]+);", RegexOptions.Singleline)] private static partial Regex Battery();

    public static async Task<IReadOnlyList<BubbleLine>> ComputerAsync()
    {
        if (!OperatingSystem.IsMacOS()) return [Headline("I can only check a Mac.")];
        // The first sample of top covers the time since start-up, so the second one is used.
        var top = RunAsync("/usr/bin/top", "-l", "2", "-n", "0", "-s", "1");
        var memory = RunAsync("/usr/bin/memory_pressure", "-Q");
        var busy = RunAsync("/bin/ps", "-Aceo", "pcpu=,comm=", "-r");
        var battery = RunAsync("/usr/bin/pmset", "-g", "batt");
        var disk = new DriveInfo("/");
        return Computer(await top, await memory, await busy, await battery,
            GC.GetGCMemoryInfo().TotalAvailableMemoryBytes, disk.AvailableFreeSpace, disk.TotalSize, TimeSpan.FromMilliseconds(Environment.TickCount64));
    }

    public static IReadOnlyList<BubbleLine> Computer(string top, string memory, string busy, string battery,
        long memoryBytes, long diskFree, long diskSize, TimeSpan up)
    {
        var lines = new List<BubbleLine>();
        var cpu = Idle().Matches(top) is { Count: > 0 } m ? 100 - Number(m[^1].Groups[1].Value) : (double?)null;
        var used = Free().Match(memory) is { Success: true } f ? 100 - Number(f.Groups[1].Value) : (double?)null;

        lines.Add(Headline((cpu, used) switch
        {
            ( > 85, _) => "The processor is working hard.",
            (_, > 88) => "Memory is running low.",
            _ => "All calm in here.",
        }));
        if (cpu is { } c) lines.Add(Point($"CPU: {c:0}%{Busiest(busy)}"));
        if (used is { } u) lines.Add(Point(string.Create(Words, $"Memory: {u:0}% of {memoryBytes / 1073741824.0:0} GB in use")));
        lines.Add(Point(string.Create(Words, $"Disk: {diskFree / 1e9:0} GB free of {diskSize / 1e9:0} GB")));
        if (Battery().Match(battery) is { Success: true } b) lines.Add(Point($"Battery: {b.Groups[1].Value}%, {b.Groups[2].Value.Trim()}"));
        lines.Add(Point(up.TotalDays >= 1 ? $"Running for {(int)up.TotalDays} d {up.Hours} h" : $"Running for {(int)up.TotalHours} h {up.Minutes} min"));
        return lines;
    }

    private static string Busiest(string ps)
    {
        var first = ps.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault()?.Split(' ', 2);
        // ps counts one core as 100%.
        return first is [var share, var name] && Number(share) >= 10 ? $", most by {name.Trim()}" : "";
    }

    // ---- Weather, from Open-Meteo (no account needed)

    public static async Task<Place?> FindPlaceAsync(string name)
    {
        var found = await Http.GetFromJsonAsync<JsonObject>(
            $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(name.Trim())}&count=1&language=en");
        return ReadPlace(found);
    }

    public static Place? ReadPlace(JsonObject? found) => found?["results"] is JsonArray { Count: > 0 } results && results[0] is { } r
        ? new Place(string.Join(", ", new[] { (string?)r["name"], (string?)r["country"] }.OfType<string>()), (double)r["latitude"]!, (double)r["longitude"]!)
        : null;

    public static string WeatherUrl(Place place) => FormattableString.Invariant(
        $"https://api.open-meteo.com/v1/forecast?latitude={place.Latitude:0.###}&longitude={place.Longitude:0.###}")
        + "&current=temperature_2m,apparent_temperature,weather_code,wind_speed_10m"
        + "&daily=weather_code,temperature_2m_max,temperature_2m_min,precipitation_probability_max&timezone=auto&forecast_days=2";

    public static async Task<IReadOnlyList<BubbleLine>> WeatherAsync(Place place) =>
        Weather(place, await Http.GetFromJsonAsync<JsonObject>(WeatherUrl(place)) ?? []);

    public static IReadOnlyList<BubbleLine> Weather(Place place, JsonObject data)
    {
        var (now, days) = (data["current"]!, data["daily"]!);
        string Degrees(JsonNode? n) => n is null ? "?" : string.Create(Words, $"{Math.Round((double)n) + 0.0:0}°");
        string Day(int i) => $"{Degrees(days["temperature_2m_min"]![i])} to {Degrees(days["temperature_2m_max"]![i])}, {Sky((int?)days["weather_code"]![i])}, "
            + $"{(double?)days["precipitation_probability_max"]![i] ?? 0:0}% chance of rain or snow";
        return
        [
            Headline($"{Degrees(now["temperature_2m"])}C, {Sky((int?)now["weather_code"])}"),
            Point($"{place.Name}, feels like {Degrees(now["apparent_temperature"])}, wind {(double?)now["wind_speed_10m"] ?? 0:0} km/h"),
            Point("Today: " + Day(0)),
            Point("Tomorrow: " + Day(1)),
            new BubbleLine(LineKind.Hint, "Weather data by Open-Meteo.com"),
        ];
    }

    private static string Sky(int? code) => code switch
    {
        0 => "clear", 1 => "mostly clear", 2 => "partly cloudy", 3 => "overcast", 45 or 48 => "fog",
        >= 51 and <= 55 => "drizzle", 56 or 57 or 66 or 67 => "freezing rain", 61 => "light rain", 63 => "rain", 65 => "heavy rain",
        71 => "light snow", 73 => "snow", 75 => "heavy snow", 77 => "snow grains", >= 80 and <= 82 => "showers", 85 or 86 => "snow showers",
        >= 95 => "thunderstorm", _ => "unknown sky",
    };

    // ---- Deciding

    /// <summary>A trick for the arrow in his bubble, never the same one twice in a row.</summary>
    /// <param name="busy">He is already looking something up, so only instant ones will do.</param>
    public static Trick Surprise(Trick? last, bool busy, bool hasCity, Random random)
    {
        Trick[] all = busy ? [Trick.Clock, Trick.Decision]
            : hasCity ? [Trick.Clock, Trick.Decision, Trick.Computer, Trick.Weather]
            : [Trick.Clock, Trick.Decision, Trick.Computer];
        var fresh = all.Where(t => t != last).ToArray();
        return fresh[random.Next(fresh.Length)];
    }

    public static string Decide(Random random)
    {
        string[] answers = ["Yes.", "No.", "Yes. Do not look so surprised.", "No. You knew that already.", "Yes, but tomorrow.", "No. Go outside instead."];
        return answers[random.Next(answers.Length)];
    }

    private static double Number(string text) => double.TryParse(text.Replace(',', '.'), CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static async Task<string> RunAsync(string tool, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(tool, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
            start.Environment["LC_ALL"] = "C";
            using var process = Process.Start(start)!;
            _ = process.StandardError.ReadToEndAsync();
            return await process.StandardOutput.ReadToEndAsync();
        }
        catch (System.ComponentModel.Win32Exception) { return ""; }
    }
}
