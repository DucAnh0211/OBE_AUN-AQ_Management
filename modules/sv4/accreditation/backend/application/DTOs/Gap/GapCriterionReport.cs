namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record GapCriterionReport(long Id, string Code, string Title, IReadOnlyList<GapExpectationStatus> Expectations,
    IReadOnlyList<GapRequirementReport> Requirements);
