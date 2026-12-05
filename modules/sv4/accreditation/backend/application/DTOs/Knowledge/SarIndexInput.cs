using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Application;

// A cut SAR as the index needs it: its sections and blocks, codes resolved.
public sealed record SarIndexInput(long SarId, string Title, IReadOnlyList<KnowledgeChunking.Section> Sections);
