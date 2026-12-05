namespace ObeAunQa.Modules.Accreditation.Application;

// AI contract: SAR chunks cut by .NET from the confirmed sections, to be embedded only.
public sealed record KnowledgeTextsRequest(string Model, IReadOnlyList<KnowledgeChunkResult> Chunks);
