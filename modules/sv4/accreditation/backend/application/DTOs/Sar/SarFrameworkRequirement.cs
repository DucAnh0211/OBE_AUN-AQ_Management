namespace ObeAunQa.Modules.Accreditation.Application;

// Layer-1 node as the SAR pipeline needs it. Statement and CriterionTitle prefer the Vietnamese text of the framework; the
// English texts let a SAR written in English be matched too.
public sealed record SarFrameworkRequirement(long CriterionId, string CriterionCode, int CriterionOrder, long RequirementId,
    string RequirementCode, int RequirementOrder, string Statement, string CriterionTitle = "", string? StatementEn = null, string? CriterionTitleEn = null);
