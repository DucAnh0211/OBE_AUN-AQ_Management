namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarCheckExport(long SarId, long AccreditationId, DateTime ExportedAt, IReadOnlyList<SarCheckExportRequirement> Requirements);
