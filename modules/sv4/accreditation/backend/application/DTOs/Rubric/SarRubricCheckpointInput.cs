namespace ObeAunQa.Modules.Accreditation.Application;

public sealed record SarRubricCheckpointInput(string Code, string Text, IReadOnlyList<string> Questions);
