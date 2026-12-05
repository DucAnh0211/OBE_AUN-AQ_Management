namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record EvidenceExpectationInfo(
    long Id,
    long CriterionId,
    string CriterionCode,
    string Title,
    string Kind,
    string? LmsSource,
    int? SourcePage,
    int DisplayOrder);
