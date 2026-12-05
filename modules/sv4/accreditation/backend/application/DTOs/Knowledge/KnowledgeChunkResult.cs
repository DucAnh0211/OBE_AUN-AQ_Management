namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record KnowledgeChunkResult(int Ordinal, string Text, string Locator, int StartOffset, float[]? Embedding);
