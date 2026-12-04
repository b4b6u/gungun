using System.Text.Json;
using System.Text.Json.Nodes;
using Gungun.Pro.Mcp;
using Xunit;

namespace Gungun.Tests;

/// <summary>
/// The MCP wire format, pinned without opening a socket. Every assertion works on the JSON a client
/// would actually receive - parsed back from the serialized string, not on the object graph - so a
/// convenience rename inside the server cannot slip through as a protocol change.
/// </summary>
public sealed class McpProtocolTests
{
    private static JsonElement Wire(JsonNode node) =>
        JsonDocument.Parse(node.ToJsonString()).RootElement.Clone();

    private static JsonNode Id(string json) => JsonNode.Parse(json)!;

    // ---- handshake -------------------------------------------------------------------

    [Fact]
    public void TheHandshakeCarriesTheVersionAndServerName()
    {
        var json = Wire(McpProtocol.Initialize(Id("1")));

        Assert.Equal("2.0", json.GetProperty("jsonrpc").GetString());
        Assert.Equal(1, json.GetProperty("id").GetInt32());

        var result = json.GetProperty("result");
        Assert.Equal(McpProtocol.ProtocolVersion, result.GetProperty("protocolVersion").GetString());
        Assert.Equal("2024-11-05", result.GetProperty("protocolVersion").GetString());
        Assert.Equal(JsonValueKind.Object, result.GetProperty("capabilities").GetProperty("tools").ValueKind);

        var info = result.GetProperty("serverInfo");
        Assert.Equal("gungun", info.GetProperty("name").GetString());
        Assert.False(string.IsNullOrWhiteSpace(info.GetProperty("version").GetString()));

        Assert.False(json.TryGetProperty("error", out _));
    }

    [Theory]
    [InlineData("7")]
    [InlineData("\"abc\"")]
    public void TheHandshakeEchoesTheRequestId(string idJson)
    {
        // Same value and same JSON type: a client matches the reply to its request by id, so a
        // numeric 7 must not come back as the string "7".
        Assert.Equal(idJson, Wire(McpProtocol.Initialize(Id(idJson))).GetProperty("id").GetRawText());
    }

    // ---- routing ---------------------------------------------------------------------

    [Theory]
    [InlineData("/mcp", "Mcp")]
    [InlineData("/MCP", "Mcp")]
    [InlineData("/mcp/", "Mcp")]
    [InlineData("/health", "Health")]
    [InlineData("/Health/", "Health")]
    [InlineData("/mcp/anything", "Unknown")]
    [InlineData("/healthcheck", "Unknown")]
    [InlineData("/health/check", "Unknown")]
    [InlineData("/", "Unknown")]
    [InlineData(null, "Unknown")]
    public void PathsAreMatchedWholeAndNotByPrefix(string? path, string expected)
    {
        // A prefix match made "/healthz" a health answer and "/mcpfoo" the endpoint. Both routes are
        // exact now, with a trailing slash tolerated.
        Assert.Equal(expected, McpProtocol.RouteOf(path).ToString());
    }

    [Fact]
    public void TheHealthAnswerNamesThisServer()
    {
        var json = Wire(McpProtocol.Health());

        Assert.Equal("ok", json.GetProperty("status").GetString());
        Assert.Equal("gungun", json.GetProperty("server").GetString());
    }

    // ---- tools/list ------------------------------------------------------------------

    [Fact]
    public void ToolListAdvertisesExactlyTheKnownToolsInOrder()
    {
        var json = Wire(McpProtocol.ToolList(Id("2")));
        var tools = json.GetProperty("result").GetProperty("tools");

        Assert.Equal(2, json.GetProperty("id").GetInt32());
        Assert.Equal(JsonValueKind.Array, tools.ValueKind);

        var names = tools.EnumerateArray().Select(t => t.GetProperty("name").GetString()).ToArray();
        Assert.Equal(McpProtocol.ToolNames, names);
        Assert.Equal(5, names.Length);
        Assert.Equal(names.Length, names.Distinct().Count());
    }

    [Fact]
    public void EveryAdvertisedToolIsOneTheServerWouldDispatch()
    {
        var tools = Wire(McpProtocol.ToolList(Id("2"))).GetProperty("result").GetProperty("tools");

        foreach (var tool in tools.EnumerateArray())
        {
            var name = tool.GetProperty("name").GetString();
            Assert.True(McpProtocol.IsKnownTool(name), $"{name} is advertised but not known");
        }
    }

    [Fact]
    public void EveryToolHasAUsableSchema()
    {
        var tools = Wire(McpProtocol.ToolList(Id("3"))).GetProperty("result").GetProperty("tools");

        foreach (var tool in tools.EnumerateArray())
        {
            var name = tool.GetProperty("name").GetString();
            Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("description").GetString()), name);

            var schema = tool.GetProperty("inputSchema");
            Assert.Equal("object", schema.GetProperty("type").GetString());
            Assert.Equal(JsonValueKind.Object, schema.GetProperty("properties").ValueKind);
        }
    }

    [Theory]
    [InlineData("complete_task", "id")]
    [InlineData("delete_task", "id")]
    [InlineData("set_reminder", "id")]
    [InlineData("add_tasks", "tasks")]
    public void TheToolsThatNeedAnArgumentRequireIt(string toolName, string required)
    {
        var tools = Wire(McpProtocol.ToolList(Id("4"))).GetProperty("result").GetProperty("tools");
        var tool = tools.EnumerateArray().Single(t => t.GetProperty("name").GetString() == toolName);

        var requiredNames = tool.GetProperty("inputSchema").GetProperty("required")
            .EnumerateArray().Select(r => r.GetString()).ToArray();

        Assert.Contains(required, requiredNames);
    }

    [Fact]
    public void AddTasksKeepsItsPriorityVocabulary()
    {
        var tools = Wire(McpProtocol.ToolList(Id("5"))).GetProperty("result").GetProperty("tools");
        var add = tools.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "add_tasks");

        var priority = add.GetProperty("inputSchema").GetProperty("properties")
            .GetProperty("tasks").GetProperty("items").GetProperty("properties").GetProperty("priority");

        Assert.Equal(
            new[] { "immediate", "high", "medium", "low" },
            priority.GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    [Fact]
    public void GetTasksDoesNotRequireAnything()
    {
        var tools = Wire(McpProtocol.ToolList(Id("6"))).GetProperty("result").GetProperty("tools");
        var get = tools.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "get_tasks");

        Assert.False(get.GetProperty("inputSchema").TryGetProperty("required", out _));
    }

    // ---- errors ----------------------------------------------------------------------

    [Fact]
    public void TheErrorCodesAreTheOnesJsonRpcDefines()
    {
        Assert.Equal(-32700, McpProtocol.ParseErrorCode);
        Assert.Equal(-32601, McpProtocol.MethodNotFoundCode);
        Assert.Equal(-32602, McpProtocol.InvalidParamsCode);

        // The server-owned codes must stay out of the reserved range.
        Assert.Equal(-32001, McpProtocol.UnauthorizedCode);
        Assert.Equal(-32002, McpProtocol.ForbiddenCode);
    }

    [Fact]
    public void AnErrorEnvelopeHasJsonRpcAnIdAndACode()
    {
        var json = Wire(McpProtocol.Error(Id("9"), McpProtocol.MethodNotFoundCode, "Unknown method 'x'"));

        Assert.Equal("2.0", json.GetProperty("jsonrpc").GetString());
        Assert.Equal(9, json.GetProperty("id").GetInt32());

        var error = json.GetProperty("error");
        Assert.Equal(-32601, error.GetProperty("code").GetInt32());
        Assert.Equal("Unknown method 'x'", error.GetProperty("message").GetString());
        Assert.False(json.TryGetProperty("result", out _));
    }

    [Fact]
    public void AParseErrorHasANullId()
    {
        var json = Wire(McpProtocol.Error(null, McpProtocol.ParseErrorCode, "Parse error"));

        Assert.Equal(JsonValueKind.Null, json.GetProperty("id").ValueKind);
        Assert.Equal(-32700, json.GetProperty("error").GetProperty("code").GetInt32());
    }

    [Fact]
    public void AnUnknownToolIsInvalidParams()
    {
        Assert.False(McpProtocol.IsKnownTool("drop_everything"));

        var json = Wire(McpProtocol.Error(Id("3"), McpProtocol.InvalidParamsCode, "Unknown tool 'drop_everything'"));
        Assert.Equal(-32602, json.GetProperty("error").GetProperty("code").GetInt32());
    }

    // ---- tool results ----------------------------------------------------------------

    [Fact]
    public void AToolResultCarriesTextContentAndAnErrorFlag()
    {
        var json = Wire(McpProtocol.ToolResult(Id("11"), "{\"deleted\":true}"));
        var result = json.GetProperty("result");

        Assert.Equal(11, json.GetProperty("id").GetInt32());
        var content = result.GetProperty("content");
        Assert.Equal(JsonValueKind.Array, content.ValueKind);

        var first = content[0];
        Assert.Equal("text", first.GetProperty("type").GetString());
        Assert.Equal("{\"deleted\":true}", first.GetProperty("text").GetString());
        Assert.False(result.GetProperty("isError").GetBoolean());
    }

    [Fact]
    public void TextSurvivesQuotesNewlinesAndUnicode()
    {
        const string awkward = "line one\nline \"two\" — ünïcode ✅";

        var json = Wire(McpProtocol.ToolResult(Id("1"), awkward, isError: true));

        Assert.Equal(awkward, json.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString());
        Assert.True(json.GetProperty("result").GetProperty("isError").GetBoolean());
    }

    // ---- request parsing -------------------------------------------------------------

    [Fact]
    public void ARequestIsReadIntoMethodIdAndParams()
    {
        const string body = """
            {"jsonrpc":"2.0","id":42,"method":"tools/call","params":{"name":"get_tasks","arguments":{"includeCompleted":true}}}
            """;

        Assert.True(McpProtocol.TryRead(body, out var method, out var id, out var parameters));

        Assert.Equal("tools/call", method);
        Assert.Equal(42, id!.GetValue<int>());
        Assert.Equal(JsonValueKind.Number, id.GetValueKind());
        Assert.Equal("get_tasks", parameters.GetProperty("name").GetString());
        Assert.True(parameters.GetProperty("arguments").GetProperty("includeCompleted").GetBoolean());
    }

    [Fact]
    public void AStringIdIsKeptAsAString()
    {
        Assert.True(McpProtocol.TryRead("{\"id\":\"abc\",\"method\":\"ping\"}", out _, out var id, out _));

        Assert.Equal("\"abc\"", id!.ToJsonString());
    }

    [Fact]
    public void AParamsLessNotificationStillReads()
    {
        Assert.True(McpProtocol.TryRead("{\"method\":\"notifications/initialized\"}", out var method, out var id, out var parameters));

        Assert.Equal("notifications/initialized", method);
        Assert.Null(id);
        Assert.Equal(JsonValueKind.Undefined, parameters.ValueKind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("{\"method\":5}")]
    [InlineData("{\"id\":1}")]
    [InlineData("{\"method\":null}")]
    [InlineData("{\"method\":\"ping\"")]
    public void AMalformedBodyIsRefused(string body) =>
        Assert.False(McpProtocol.TryRead(body, out _, out _, out _));

    [Fact]
    public void ParamsAreUsableAfterTheDocumentIsGone()
    {
        // TryRead disposes its JsonDocument; the returned element must be a clone or this throws.
        McpProtocol.TryRead("{\"id\":1,\"method\":\"tools/call\",\"params\":{\"name\":\"ping\"}}", out _, out _, out var parameters);

        Assert.Equal("ping", parameters.GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Object, parameters.ValueKind);
    }
}
