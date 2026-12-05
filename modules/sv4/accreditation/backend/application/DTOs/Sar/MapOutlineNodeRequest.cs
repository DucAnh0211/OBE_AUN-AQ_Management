namespace ObeAunQa.Modules.Accreditation.Application;

// The place a person confirms for one outline node; requirementId implies its criterion.
public sealed record MapOutlineNodeRequest(string? Kind, long? CriterionId, long? RequirementId);
