using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Mruk.Core;

/// <summary>Receives hook payloads on the loopback interface only.</summary>
public sealed class HookServer(int port, Action<HookEvent> onEvent, Approvals? approvals = null, Action<UsageReading>? onUsage = null) : IDisposable
{
    /// <summary>Browsers cannot send a custom header cross-origin without a preflight, which is never granted.</summary>
    public const string Header = "X-Mruk";
    /// <summary>Where the session can be seen, and how it was started. All of it comes from the hook's environment.</summary>
    public const string AppHeader = "X-Mruk-App", ProgramHeader = "X-Mruk-Program", TtyHeader = "X-Mruk-Tty", FromHeader = "X-Mruk-From";
    private const int MaxBytes = 16 * 1024 * 1024;
    private readonly HttpListener _listener = new();

    public void Start()
    {
        _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        _listener.Start();
        _ = Task.Run(LoopAsync);
    }

    private async Task LoopAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }

            // Handled one at a time, so events are applied in arrival order.
            try
            {
                if (await HandleAsync(context) is not { } status) continue; // Answered later.
                context.Response.StatusCode = status;
                context.Response.Close();
            }
            catch (Exception e) when (e is IOException or HttpListenerException or ObjectDisposedException or OperationCanceledException) { }
        }
    }

    private async Task<int?> HandleAsync(HttpListenerContext context)
    {
        var request = context.Request;
        if (request.HttpMethod != "POST" || request.Url?.AbsolutePath is not ("/hook" or "/ask" or "/usage")) return 404;
        if (request.Headers[Header] is null) return 403;
        if (request.ContentLength64 is < 0 or > MaxBytes) return 413;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        using var reader = new StreamReader(request.InputStream, Encoding.UTF8);
        var json = await reader.ReadToEndAsync(timeout.Token);

        if (request.Url.AbsolutePath == "/usage")
        {
            if (UsageReading.TryParse(json) is not { } reading) return 400;
            onUsage?.Invoke(reading);
            return 204;
        }

        if (HookEvent.TryParse(json) is not { } e) return 400;
        e = e with { Spot = Spot.Read(request.Headers[AppHeader], request.Headers[ProgramHeader], request.Headers[TtyHeader]) };
        var approval = request.Url.AbsolutePath == "/ask" && approvals is not null
            ? Approval.TryParse(json, request.Headers[FromHeader]) : null;
        // Open before the event is passed on, so that whoever hears about it can show it. The queue does not wait for it.
        var answer = approval is null ? null : approvals!.AskAsync(approval);
        approvals?.Apply(e);
        onEvent(e);
        if (answer is null) return 204;
        _ = ReplyAsync(context.Response, answer);
        return null;
    }

    private static async Task ReplyAsync(HttpListenerResponse response, Task<Answer> answer)
    {
        try
        {
            var body = Decision(await answer);
            if (body is null) response.StatusCode = 204;
            else await response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
            response.Close();
        }
        // The session ended, or MRUK is quitting. The terminal still has its own prompt.
        catch (Exception e) when (e is IOException or HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
    }

    /// <summary>What Claude Code reads. Nothing at all leaves the decision to its own prompt.</summary>
    public static string? Decision(Answer answer)
    {
        if (answer == Answer.Terminal) return null;
        var decision = new JsonObject { ["behavior"] = answer == Answer.Allow ? "allow" : "deny" };
        if (answer == Answer.Deny) decision["message"] = "The user said no.";
        return new JsonObject
        {
            ["hookSpecificOutput"] = new JsonObject { ["hookEventName"] = "PermissionRequest", ["decision"] = decision },
        }.ToJsonString();
    }

    public void Dispose() => _listener.Close();
}
