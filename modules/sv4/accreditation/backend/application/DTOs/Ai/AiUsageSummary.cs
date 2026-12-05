namespace ObeAunQa.Modules.Accreditation.Application;

// Spending of one operation and model in an accreditation round (or one SAR): for the cost figures of the evaluation.
public sealed record AiUsageSummary(string Operation, string Model, int Records, long InputTokens, long OutputTokens, long Calls, long DurationMs);
