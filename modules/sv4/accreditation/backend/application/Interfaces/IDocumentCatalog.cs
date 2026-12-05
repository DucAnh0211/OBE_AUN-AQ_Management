namespace ObeAunQa.Modules.Accreditation.Application;

public interface IDocumentCatalog
{
    Task<IReadOnlyList<SourceDocumentInfo>> SearchAsync(string[] terms, CancellationToken ct);

    // Knowledge base search with a filter (kinds, requirements, round); terms may then be empty. A default body keeps
    // existing implementations (test fixtures) compiling; the real catalog overrides it.
    Task<IReadOnlyList<SourceDocumentInfo>> SearchAsync(string[] terms, KnowledgeSearchFilter? filter, CancellationToken ct) =>
        filter is null ? SearchAsync(terms, ct) : throw new NotSupportedException("Bộ lọc knowledge base chưa được hỗ trợ.");
}
