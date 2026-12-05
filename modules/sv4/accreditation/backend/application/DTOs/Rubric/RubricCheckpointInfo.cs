namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record RubricCheckpointInfo(
    long Id,
    long RequirementId,
    string RequirementCode,
    string Code,
    int Ordinal,
    string Text,
    string TextEn,
    IReadOnlyList<string> Questions,
    int? QuestionPage,
    string RubricVersion);
