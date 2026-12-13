using System.Text.Json;
using System.Text.Json.Nodes;

namespace Koto.Editor.Claude;

/// <summary>A permission prompt from Claude Code, waiting for the person.</summary>
/// <param name="Id">Its number.</param>
/// <param name="Tool">The tool Claude wants to use (Bash, Edit, Write...).</param>
/// <param name="Input">What it would run, as JSON.</param>
public sealed record Approval(int Id, string Tool, JsonObject Input);

/// <summary>
/// Claude Code's permission prompts, answered in the Claude panel. Claude Code calls the editor's
/// <c>claude_approve</c> MCP tool (its <c>--permission-prompt-tool</c>); the call waits here until the person picks
/// Allow or Deny. Editor tools are allowed up front (they are undoable), so prompts are for files and commands.
/// </summary>
public sealed class ApprovalBroker
{
    private readonly Dictionary<int, (Approval Ask, TaskCompletionSource<JsonObject> Done)> pending = [];
    private readonly Lock gate = new();
    private int next = 1;

    /// <summary>Prompts waiting for an answer, oldest first.</summary>
    public IReadOnlyList<Approval> Pending
    {
        get
        {
            lock (gate)
            {
                return [.. pending.Values.Select(static p => p.Ask).OrderBy(static a => a.Id)];
            }
        }
    }

    /// <summary>Raised when a prompt arrives (on the MCP server's thread).</summary>
    public event Action<Approval>? Asked;

    /// <summary>Wait for the person's answer to a prompt.</summary>
    /// <param name="args">The tool call's arguments: tool_name, input, tool_use_id.</param>
    /// <param name="cancel">Gives up (answered as deny).</param>
    /// <returns>Claude Code's answer: behavior allow with updatedInput, or deny with a message.</returns>
    public async Task<JsonObject> RequestAsync(JsonElement args, CancellationToken cancel)
    {
        string tool = args.TryGetProperty("tool_name", out JsonElement t) ? t.GetString() ?? "?" : "?";
        JsonObject input = args.TryGetProperty("input", out JsonElement i) && i.ValueKind == JsonValueKind.Object ? JsonNode.Parse(i.GetRawText())!.AsObject() : [];
        var done = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        Approval ask;
        lock (gate)
        {
            ask = new Approval(next++, tool, input);
            pending[ask.Id] = (ask, done);
        }

        Asked?.Invoke(ask);
        await using (cancel.Register(() => Decide(ask.Id, false, "The request was cancelled.")))
        {
            return await done.Task;
        }
    }

    /// <summary>Answer a prompt.</summary>
    /// <param name="id">The prompt.</param>
    /// <param name="allow">Allow or deny.</param>
    /// <param name="message">Why, for a deny.</param>
    public void Decide(int id, bool allow, string? message = null)
    {
        (Approval Ask, TaskCompletionSource<JsonObject> Done) p;
        lock (gate)
        {
            if (!pending.Remove(id, out p))
            {
                return;
            }
        }

        p.Done.TrySetResult(allow
            ? new JsonObject { ["behavior"] = "allow", ["updatedInput"] = p.Ask.Input.DeepClone() }
            : new JsonObject { ["behavior"] = "deny", ["message"] = message ?? "The person denied this in the Koto editor's Claude panel." });
    }
}
