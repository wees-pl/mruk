using System.Text.Json;

namespace Mruk.Core;

/// <summary>The parts of a Claude Code hook payload that MRUK uses. Everything else is dropped.</summary>
public sealed record HookEvent(
    string Name,
    string SessionId,
    string Project,
    string? ToolName = null,
    string? ToolKey = null,
    string? NotificationType = null,
    string? Message = null,
    string? Error = null,
    Spot? Spot = null)
{
    public static HookEvent? TryParse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            string? Text(string key) =>
                root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

            var name = Text("hook_event_name");
            var session = Text("session_id");
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(session)) return null;

            var tool = Text("tool_name");
            // PermissionRequest carries no tool_use_id, so requests are matched on tool + input.
            var key = tool is null ? null
                : tool + "|" + (root.TryGetProperty("tool_input", out var input) ? JsonSerializer.Serialize(input) : "");

            return new HookEvent(name, session, ProjectName(Text("cwd")), tool, key,
                Text("notification_type"), Text("message") ?? Text("last_assistant_message"), Text("error"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static string ProjectName(string? cwd)
    {
        var name = cwd?.TrimEnd('/', '\\').Split('/', '\\').LastOrDefault();
        return string.IsNullOrEmpty(name) ? "unknown" : name;
    }
}
