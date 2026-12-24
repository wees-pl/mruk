using System.Text.Json;
using System.Text.Json.Nodes;

namespace Mruk.Core;

/// <summary>Who looks at screenshots.</summary>
public enum Eyes { Claude, Local }

public enum Interruptions { Silent, NeedsMe, Everything }

public sealed record Settings
{
    public Skin Skin { get; init; } = Skin.Kasztan;
    /// <summary>Only the character grows. His bubbles keep their size.</summary>
    public bool DoubleSize { get; init; }
    /// <summary>0 = plain statements, 100 = always dry.</summary>
    public int Sarcasm { get; init; } = 60;
    /// <summary>50 and above adds details such as the tool name or Claude's first line.</summary>
    public int Verbosity { get; init; } = 50;
    public Interruptions Interruptions { get; init; } = Interruptions.Everything;
    /// <summary>Snap to screen and window edges, and follow the window.</summary>
    public bool Sticky { get; init; } = true;
    public SoundLevel Sounds { get; init; } = SoundLevel.All;
    /// <summary>His voice. He only uses it when all sounds are on.</summary>
    public Speech Speech { get; init; } = Speech.Voice1;
    public int Port { get; init; } = 47816;
    public Eyes Eyes { get; init; } = Eyes.Claude;
    /// <summary>A model name or alias for Claude Code. Empty uses its own default.</summary>
    public string? ClaudeModel { get; init; } = "sonnet";
    /// <summary>Only needed when Claude Code is not found by itself.</summary>
    public string? ClaudePath { get; init; }
    /// <summary>Must be an address on this computer.</summary>
    public string OllamaUrl { get; init; } = "http://127.0.0.1:11434";
    /// <summary>For example "molmo3:8b". Empty picks an installed local model that can see.</summary>
    public string? VisionModel { get; init; }
    /// <summary>For the weather. Set by asking for it.</summary>
    public Place? City { get; init; }
    /// <summary>The only folders where he may start Claude Code. Added from the menu.</summary>
    public IReadOnlyList<string> TaskFolders { get; init; } = [];
    public int? X { get; init; }
    public int? Y { get; init; }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".mruk", "settings.json");

    public static Settings Load(string? path = null)
    {
        try
        {
            var node = JsonNode.Parse(File.ReadAllText(path ?? DefaultPath));
            // The ghosts replaced the old MRUK skin.
            if (node is JsonObject old && old["Skin"]?.ToString() == "Mruk") old["Skin"] = nameof(Skin.Ognik);
            // Sounds used to be on or off.
            if (node is JsonObject had && had["Sounds"] is JsonValue sounds && sounds.TryGetValue<bool>(out var on)) had["Sounds"] = $"{(on ? SoundLevel.All : SoundLevel.Off)}";
            // A skin that no longer exists must not reset the other settings.
            if (node is JsonObject o && !Enum.TryParse<Skin>(o["Skin"]?.ToString(), out _)) o.Remove("Skin");
            return node.Deserialize<Settings>(Json) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    public bool ShouldSpeak(Mood mood) => Interruptions switch
    {
        Interruptions.Silent => false,
        Interruptions.NeedsMe => mood is Mood.Waiting or Mood.Failed,
        _ => true,
    };
}
