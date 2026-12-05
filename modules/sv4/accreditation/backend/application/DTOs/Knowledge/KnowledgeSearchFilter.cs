namespace ObeAunQa.Modules.Accreditation.Application;

// Optional filter of IDocumentCatalog.SearchAsync: only some source kinds, documents linked to given requirements
// (confirmed evidence links, SAR sections), or one accreditation round.
public sealed record KnowledgeSearchFilter(
    IReadOnlyList<string>? SourceKinds = null,
    IReadOnlyList<string>? RequirementCodes = null,
    long? AccreditationId = null);
