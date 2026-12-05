namespace ObeAunQa.Modules.Accreditation.Application;

// Tokens of the LLM calls behind one AI service response (a long section takes one call per window).
public sealed record AiUsage(int InputTokens, int OutputTokens, int Calls);
