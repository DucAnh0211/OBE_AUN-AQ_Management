namespace ObeAunQa.Modules.Curriculum.Application;

/// <summary>Outcomes an assessment scheme leaves unassessed.</summary>
public sealed record OutcomeGaps(IReadOnlyList<string> Clos, IReadOnlyList<string> Plos)
{
    public bool Any => Clos.Count > 0 || Plos.Count > 0;
}
