using System.Text.Json;
using System.Text.Json.Nodes;

namespace Gungun.Pro.Mcp;

/// <summary>
/// The MCP handshake and tool schemas, as strings and JSON only. Kept away from sockets so the
/// protocol surface can be tested without opening a port.
/// </summary>
internal static class McpProtocol
{
    /// <summary>The revision this server speaks; clients fall back gracefully if they know an older one.</summary>
    internal const string ProtocolVersion = "2024-11-05";

    internal const string ServerName = "gungun";

    /// <summary>JSON-RPC 2.0 reserved codes, plus the one code this server owns.</summary>
    internal const int ParseErrorCode = -32700;

    internal const int MethodNotFoundCode = -32601;

    internal const int InvalidParamsCode = -32602;

    internal const int InternalErrorCode = -32603;

    /// <summary>Not reserved by JSON-RPC; the -32000 range is left to the server.</summary>
    internal const int UnauthorizedCode = -32001;

    /// <summary>Asked for by something that is not this machine's user.</summary>
    internal const int ForbiddenCode = -32002;

    /// <summary>
    /// Whether a Host header names this machine. The listener matches the request against its
    /// 127.0.0.1 prefix, so this is the second gate rather than the first: a name that resolves here,
    /// or a proxy that rewrites Host, arrives with something else and is refused.
    /// </summary>
    internal static bool IsLocalHost(string? host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return false;
        }

        return IsLoopbackName(HostNameOf(host));
    }

    /// <summary>
    /// Whether the page that sent this request lives on this machine. No Origin at all is a native
    /// client, which is fine; an Origin from anywhere else is a browser on some other site, and a
    /// page can post to 127.0.0.1 without the user knowing.
    /// </summary>
    internal static bool IsAllowedOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin))
        {
            return true;
        }

        return Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri) &&
            uri.Scheme is "http" or "https" &&
            IsLoopbackName(uri.Host);
    }

    private static bool IsLoopbackName(string? name) =>
        string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(name, "127.0.0.1", StringComparison.Ordinal) ||
        string.Equals(name, "::1", StringComparison.Ordinal);

    /// <summary>The name part of a Host header, with a port and IPv6 brackets removed.</summary>
    private static string HostNameOf(string host)
    {
        var value = host.Trim();

        if (value.StartsWith('['))
        {
            var end = value.IndexOf(']');
            return end > 0 ? value[1..end] : value;
        }

        var colon = value.LastIndexOf(':');
        return colon > 0 ? value[..colon] : value;
    }

    /// <summary>What a request path asks for; anything else is answered 404 before the token is read.</summary>
    internal enum McpRoute
    {
        Unknown,
        Mcp,
        Health,
    }

    /// <summary>
    /// Matched per path, not per prefix: "/healthcheck" is not health and "/mcp/anything" is not the
    /// endpoint, and both used to be treated as if they were. One trailing slash is tolerated because
    /// clients and curl add one.
    /// </summary>
    internal static McpRoute RouteOf(string? path) =>
        (path ?? string.Empty).TrimEnd('/').ToLowerInvariant() switch
        {
            "/mcp" => McpRoute.Mcp,
            "/health" => McpRoute.Health,
            _ => McpRoute.Unknown,
        };

    /// <summary>
    /// The liveness answer, behind the same token as everything else. It names the server so a client
    /// that found the port can tell which app is holding it.
    /// </summary>
    internal static JsonObject Health() => new()
    {
        ["status"] = "ok",
        ["server"] = ServerName,
    };

    /// <summary>The tools this server serves, in the order tools/list advertises them.</summary>
    internal static readonly string[] ToolNames =
    {
        "get_tasks",
        "add_tasks",
        "complete_task",
        "delete_task",
        "set_reminder",
    };

    /// <summary>
    /// The methods the request handler answers. Anything else is method-not-found rather than
    /// silently ignored, which is what a client needs to tell "wrong method" from "server ignored me".
    /// </summary>
    internal static bool IsKnownTool(string? tool) =>
        tool is not null && Array.IndexOf(ToolNames, tool) >= 0;

    internal static JsonObject Initialize(JsonNode? id) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["result"] = new JsonObject
        {
            ["protocolVersion"] = ProtocolVersion,
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject(),
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = ServerName,
                ["version"] = "1.0.0",
            },
        },
    };

    /// <summary>
    /// The four tools, described the way an AI client reads them: name, purpose, and a JSON schema
    /// strict enough that a model can fill it in without guessing.
    /// </summary>
    internal static JsonObject ToolList(JsonNode? id) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["result"] = new JsonObject
        {
            ["tools"] = new JsonArray
            {
                Tool("get_tasks", "List the user's tasks with their dates, priority and state.", new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["includeCompleted"] = new JsonObject { ["type"] = "boolean" },
                    },
                }),
                Tool("add_tasks", "Add one or more tasks. Returns what was created.", new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["tasks"] = new JsonObject
                        {
                            ["type"] = "array",
                            ["items"] = new JsonObject
                            {
                                ["type"] = "object",
                                ["properties"] = new JsonObject
                                {
                                    ["title"] = new JsonObject { ["type"] = "string" },
                                    ["deadline"] = new JsonObject
                                    {
                                        ["type"] = "string",
                                        ["description"] = "ISO 8601 local date or date-time, e.g. 2026-11-18 or 2026-11-18T17:00",
                                    },
                                    ["priority"] = new JsonObject
                                    {
                                        ["type"] = "string",
                                        ["enum"] = new JsonArray("immediate", "high", "medium", "low"),
                                    },
                                    ["focusMinutes"] = new JsonObject { ["type"] = "integer" },
                                },
                                ["required"] = new JsonArray("title"),
                            },
                        },
                    },
                    ["required"] = new JsonArray("tasks"),
                }),
                Tool("complete_task", "Mark a task complete by id.", new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["id"] = new JsonObject { ["type"] = "string" },
                    },
                    ["required"] = new JsonArray("id"),
                }),
                Tool("delete_task", "Delete a task by id.", new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["id"] = new JsonObject { ["type"] = "string" },
                    },
                    ["required"] = new JsonArray("id"),
                }),
                Tool("set_reminder", "Set or clear the reminder banner for a task.", new JsonObject
                {
                    ["type"] = "object",
                    ["properties"] = new JsonObject
                    {
                        ["id"] = new JsonObject { ["type"] = "string" },
                        ["at"] = new JsonObject
                        {
                            ["type"] = "string",
                            ["description"] = "ISO 8601 local date-time; omit together with minutes to clear",
                        },
                        ["minutes"] = new JsonObject
                        {
                            ["type"] = "integer",
                            ["description"] = "Minutes from now, when a date is not given",
                        },
                    },
                    ["required"] = new JsonArray("id"),
                }),
            },
        },
    };

    internal static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject
        {
            ["code"] = code,
            ["message"] = message,
        },
    };

    /// <summary>A tool's answer: MCP carries text content, so the payload is JSON inside a string.</summary>
    internal static JsonObject ToolResult(JsonNode? id, string text, bool isError = false) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["result"] = new JsonObject
        {
            ["content"] = new JsonArray
            {
                new JsonObject
                {
                    ["type"] = "text",
                    ["text"] = text,
                },
            },
            ["isError"] = isError,
        },
    };

    /// <summary>
    /// Pulls the fields this server acts on out of a request body. Unknown methods are answered as
    /// method-not-found by the caller rather than silently ignored.
    /// </summary>
    internal static bool TryRead(string body, out string? method, out JsonNode? id, out JsonElement parameters)
    {
        method = null;
        id = null;
        parameters = default;

        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("method", out var methodElement) ||
                methodElement.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            method = methodElement.GetString();

            // The id is echoed back exactly as sent: a client matches a reply to its request by
            // value, so turning 1 into "1" would lose the answer.
            if (root.TryGetProperty("id", out var idElement) &&
                idElement.ValueKind is JsonValueKind.String or JsonValueKind.Number)
            {
                id = JsonNode.Parse(idElement.GetRawText());
            }

            parameters = root.TryGetProperty("params", out var paramsElement) ? paramsElement.Clone() : default;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static JsonObject Tool(string name, string description, JsonObject schema) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["inputSchema"] = schema,
    };
}
