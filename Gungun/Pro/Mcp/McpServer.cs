using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.UI.Dispatching;
using Gungun.Data.Entities;
using Gungun.Services;
using Gungun.Services.Tasks;
using Gungun.ViewModels;

namespace Gungun.Pro.Mcp;

/// <summary>
/// A local MCP server so an AI client can read and change the task list without living inside
/// Gungun. Every tool reaches the same view model the window uses, so a task added by a model
/// appears on screen immediately. The socket and its gates belong to <see cref="McpHttpListener"/>.
/// </summary>
internal sealed class McpServer : IDisposable
{
    internal const int DefaultPort = 8765;

    private readonly WorkspaceViewModel _workspace;
    private readonly DispatcherQueue _dispatcher;
    private readonly McpHttpListener _socket;

    internal McpServer(
        WorkspaceViewModel workspace, DispatcherQueue dispatcher, string token, int port = DefaultPort)
    {
        _workspace = workspace;
        _dispatcher = dispatcher;

        // The socket lives in its own class, so the gates in front of these tools - route, host,
        // origin, token, method, body size - can be spoken to over a real connection in a test.
        _socket = new McpHttpListener(port, token, (body, cancellationToken) => HandleAsync(body, cancellationToken));
        _socket.StatusChanged += (_, message) => StatusChanged?.Invoke(this, message);
        _socket.Logged += (_, message) => Logged?.Invoke(this, message);
    }

    internal int Port => _socket.Port;

    internal string Endpoint => _socket.Endpoint;

    /// <summary>Status line for the AI &amp; MCP page: what is listening, and whether it has been used.</summary>
    internal event EventHandler<string>? StatusChanged;

    /// <summary>One line per request, for the execution log in the card.</summary>
    internal event EventHandler<string>? Logged;

    internal void Start() => _socket.Start();

    public void Dispose() => _socket.Dispose();

    /// <summary>One JSON-RPC message in, one JSON document out.</summary>
    internal async Task<string> HandleAsync(string body, CancellationToken token)
    {
        if (!McpProtocol.TryRead(body, out var method, out var id, out var parameters))
        {
            Logged?.Invoke(this, "Rejected a malformed JSON-RPC message");
            return McpProtocol.Error(null, McpProtocol.ParseErrorCode, "Parse error").ToJsonString();
        }

        switch (method)
        {
            case "initialize":
                Logged?.Invoke(this, "Handshake from a client");
                StatusChanged?.Invoke(this, "Client connected");
                return McpProtocol.Initialize(id).ToJsonString();

            case "notifications/initialized":
            case "ping":
                return "{}";

            case "tools/list":
                Logged?.Invoke(this, "Listed tools");
                return McpProtocol.ToolList(id).ToJsonString();

            case "tools/call":
                return await CallToolAsync(id, parameters, token).ConfigureAwait(false);

            default:
                Logged?.Invoke(this, $"Unknown method {method}");
                return McpProtocol.Error(id, McpProtocol.MethodNotFoundCode, $"Unknown method '{method}'").ToJsonString();
        }
    }

    private async Task<string> CallToolAsync(JsonNode? id, JsonElement parameters, CancellationToken token)
    {
        if (parameters.ValueKind != JsonValueKind.Object ||
            !parameters.TryGetProperty("name", out var nameElement) ||
            nameElement.GetString() is not { } tool)
        {
            return McpProtocol.Error(id, McpProtocol.InvalidParamsCode, "tools/call needs a name").ToJsonString();
        }

        if (!McpProtocol.IsKnownTool(tool))
        {
            Logged?.Invoke(this, $"Unknown tool {tool}");
            return McpProtocol.Error(id, McpProtocol.InvalidParamsCode, $"Unknown tool '{tool}'").ToJsonString();
        }

        var arguments = parameters.TryGetProperty("arguments", out var args) ? args : default;

        try
        {
            // Every advertised tool is listed above, so the guard makes this switch exhaustive.
            var result = tool switch
            {
                "get_tasks" => await OnUiAsync(() => Task.FromResult(GetTasks(arguments)), token).ConfigureAwait(false),
                "add_tasks" => await OnUiAsync(() => AddTasksAsync(arguments), token).ConfigureAwait(false),
                "complete_task" => await OnUiAsync(() => Task.FromResult(CompleteTask(arguments)), token).ConfigureAwait(false),
                "set_reminder" => await OnUiAsync(() => SetReminderAsync(arguments), token).ConfigureAwait(false),
                "delete_task" => await OnUiAsync(() => DeleteTaskAsync(arguments), token).ConfigureAwait(false),
                _ => throw new UnreachableException($"tools/call has no dispatch for '{tool}'"),
            };

            Logged?.Invoke(this, $"{tool} · {result.Log}");
            return McpProtocol.ToolResult(id, result.Payload, result.IsError).ToJsonString();
        }
        catch (Exception ex)
        {
            Logged?.Invoke(this, $"{tool} failed: {ex.Message}");
            return McpProtocol.ToolResult(id, $"Failed: {ex.Message}", isError: true).ToJsonString();
        }
    }

    // ---- tools ----------------------------------------------------------------------

    private const string WireDateFormat = "yyyy-MM-ddTHH:mm";

    private static string? WireDate(DateTime? value) => value?.ToString(WireDateFormat);

    private ToolOutcome GetTasks(JsonElement arguments)
    {
        var includeCompleted = arguments.ValueKind == JsonValueKind.Object &&
            arguments.TryGetProperty("includeCompleted", out var flag) &&
            flag.ValueKind == JsonValueKind.True;

        var rows = _workspace.Tasks
            .Where(row => includeCompleted || !row.IsCompleted)
            .Select(row => new JsonObject
            {
                ["id"] = row.Id.ToString(),
                ["title"] = row.Title,
                ["completed"] = row.IsCompleted,
                ["deadline"] = WireDate(row.Model.Deadline),
                ["priority"] = row.Model.Priority.ToString().ToLowerInvariant(),
                ["focusMinutes"] = row.Model.FocusMinutes,
                ["focusMinutesDone"] = row.Model.FocusMinutesDone,
                ["reminderAt"] = WireDate(row.Model.ReminderAt),
                ["repeat"] = row.Model.RRule,
            })
            .ToList();

        return ToolOutcome.Ok(
            new JsonArray(rows.ToArray<JsonNode?>().ToArray()).ToJsonString(),
            $"{rows.Count} task(s) returned");
    }

    private async Task<ToolOutcome> AddTasksAsync(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object ||
            !arguments.TryGetProperty("tasks", out var tasks) ||
            tasks.ValueKind != JsonValueKind.Array)
        {
            return ToolOutcome.Fail("add_tasks needs a tasks array", "add_tasks without a tasks array");
        }

        var added = new JsonArray();

        foreach (var item in tasks.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object ||
                !item.TryGetProperty("title", out var titleElement) ||
                titleElement.GetString() is not { Length: > 0 } title)
            {
                continue;
            }

            DateTime? deadline = null;
            if (item.TryGetProperty("deadline", out var deadlineElement) &&
                deadlineElement.GetString() is { Length: > 0 } deadlineText &&
                DateTime.TryParse(deadlineText, out var parsed))
            {
                deadline = parsed;
            }

            // The row the view model hands back, not a lookup by title: two tasks may share one.
            if (await _workspace.AddTaskAsync(title, deadline).ConfigureAwait(true) is not { } row)
            {
                continue;
            }

            if (item.TryGetProperty("priority", out var priorityElement) &&
                priorityElement.GetString() is { } priorityText &&
                Enum.TryParse<TaskPriority>(priorityText, ignoreCase: true, out var priority))
            {
                await _workspace.SetPriorityAsync(row, priority).ConfigureAwait(true);
            }

            if (item.TryGetProperty("focusMinutes", out var focusElement) &&
                focusElement.TryGetInt32(out var focusMinutes))
            {
                await _workspace.SetFocusMinutesAsync(row, focusMinutes).ConfigureAwait(true);
            }

            if (item.TryGetProperty("focusMinutesDone", out var doneElement) &&
                doneElement.TryGetInt32(out var focusMinutesDone))
            {
                await _workspace.SetFocusDoneAsync(row, focusMinutesDone).ConfigureAwait(true);
            }

            added.Add(new JsonObject
            {
                ["id"] = row.Id.ToString(),
                ["title"] = row.Title,
                ["deadline"] = WireDate(row.Model.Deadline),
            });
        }

        return ToolOutcome.Ok(added.ToJsonString(), $"added {added.Count} task(s)");
    }

    private ToolOutcome CompleteTask(JsonElement arguments)
    {
        if (Find(arguments) is not { } row)
        {
            return ToolOutcome.Fail("No task with that id", "complete_task: unknown id");
        }

        row.IsCompleted = true;
        return ToolOutcome.Ok(
            new JsonObject { ["id"] = row.Id.ToString(), ["completed"] = true }.ToJsonString(),
            $"completed '{row.Title}'");
    }

    private async Task<ToolOutcome> DeleteTaskAsync(JsonElement arguments)
    {
        if (Find(arguments) is not { } row)
        {
            return ToolOutcome.Fail("No task with that id", "delete_task: unknown id");
        }

        var title = row.Title;
        await _workspace.DeleteTaskAsync(row).ConfigureAwait(true);
        return ToolOutcome.Ok(
            new JsonObject { ["id"] = row.Id.ToString(), ["deleted"] = true }.ToJsonString(),
            $"deleted '{title}'");
    }

    private async Task<ToolOutcome> SetReminderAsync(JsonElement arguments)
    {
        if (Find(arguments) is not { } row)
        {
            return ToolOutcome.Fail("No task with that id", "set_reminder: unknown id");
        }

        DateTime? at = null;

        if (arguments.TryGetProperty("at", out var atElement) &&
            atElement.GetString() is { Length: > 0 } atText &&
            DateTime.TryParse(atText, out var parsedAt))
        {
            at = parsedAt;
        }
        else if (arguments.TryGetProperty("minutes", out var minutesElement) &&
                 minutesElement.TryGetInt32(out var minutes))
        {
            at = ReminderTiming.SnoozeUntil(DateTime.Now, minutes);
        }

        await _workspace.SetReminderAsync(row, at).ConfigureAwait(true);

        return ToolOutcome.Ok(
            new JsonObject
            {
                ["id"] = row.Id.ToString(),
                ["reminderAt"] = WireDate(row.Model.ReminderAt),
            }.ToJsonString(),
            at is null ? $"cleared reminder on '{row.Title}'" : $"reminder on '{row.Title}' at {at:h:mm tt}");
    }

    private TaskRow? Find(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object ||
            !arguments.TryGetProperty("id", out var idElement) ||
            !Guid.TryParse(idElement.GetString(), out var id))
        {
            return null;
        }

        return _workspace.FindTask(id);
    }

    /// <summary>What a tool hands back: the payload for the client, one log line, and whether it failed.</summary>
    private sealed record ToolOutcome(string Payload, string Log, bool IsError)
    {
        internal static ToolOutcome Ok(string payload, string log) => new(payload, log, false);

        internal static ToolOutcome Fail(string message, string log) => new(message, log, true);
    }

    /// <summary>Everything that touches the list runs on the window's thread, one call at a time.</summary>
    private async Task<T> OnUiAsync<T>(Func<Task<T>> work, CancellationToken token)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

        if (!_dispatcher.TryEnqueue(async () =>
            {
                try
                {
                    completion.SetResult(await work().ConfigureAwait(true));
                }
                catch (Exception ex)
                {
                    completion.SetException(ex);
                }
            }))
        {
            completion.SetException(new InvalidOperationException("The window is closing"));
        }

        // A dispatcher that is busy or closing must not hold the request open until the client gives
        // up: the socket's per-request deadline turns this into an error response.
        return await completion.Task.WaitAsync(McpHttpListener.RequestTimeout, token).ConfigureAwait(false);
    }
}
