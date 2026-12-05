namespace ObeAunQa.Modules.Knowledge.Application;

/// <summary>Returned to the agent instead of an HTTP error, so it can explain the refusal gently and keep the run alive.</summary>
public sealed record CurriculumToolDenial(CurriculumToolRequest Denied, string Message);
