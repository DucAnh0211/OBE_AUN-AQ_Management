namespace ObeAunQa.Modules.Accreditation.Application;

// Source is one of EvidenceCodes.LmsSources. outcome_snapshot and gpa_summary need an official CLO/PLO snapshot id.
public sealed record GenerateLmsEvidenceRequest(string? Source, long? VersionId, Guid? SnapshotId = null);
