namespace ObeAunQa.Modules.Accreditation.Application;

// UC23. Status null means live records only (active and temporary); "all" includes superseded and disabled.
// DocType matches the type a person chose, or the AI's proposal while no person has chosen one.
public sealed record EvidenceSearchFilter(
    string? Search = null,
    string? Kind = null,
    string? Status = null,
    long? RequirementId = null,
    long? ProgramCourseId = null,
    string? Code = null,
    string? DocType = null);
