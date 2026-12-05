namespace ObeAunQa.Modules.Accreditation.Application;

// AI contract: one AUN criterion with its requirement statements (Vietnamese and English), for outline suggestions and the cut.
public sealed record SarFrameworkCriterionInput(string Code, string Title, string? TitleEn, IReadOnlyList<SarFrameworkRequirementInput> Requirements);
