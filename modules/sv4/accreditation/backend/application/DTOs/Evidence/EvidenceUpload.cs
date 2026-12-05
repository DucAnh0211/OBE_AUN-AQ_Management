namespace ObeAunQa.Modules.Accreditation.Application;

// A real document uploaded as evidence, optionally under the code the SAR cites and linked to requirements at once.
public sealed record EvidenceUpload(
    string? Title,
    string? Code,
    string? Summary,
    string FileName,
    byte[] Content,
    IReadOnlyList<long> RequirementIds);
