namespace ObeAunQa.Modules.Accreditation.Application;

// AI contract: one requirement, its checkpoints and the SAR text written for it.
public sealed record SarRubricRequest(string RequirementCode, string Statement, string Heading, string Text,
    IReadOnlyList<SarRubricCheckpointInput> Checkpoints);
