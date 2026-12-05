namespace ObeAunQa.Modules.Knowledge.Application;
/// <summary>Role tells the agent which tools to offer in its prompt; .NET still enforces every tool call.</summary>
public sealed record AgentRunRequest(Guid ThreadId, Guid RunId, Guid Lease, string Question, IReadOnlyList<ChatTurn> History, string Role);
