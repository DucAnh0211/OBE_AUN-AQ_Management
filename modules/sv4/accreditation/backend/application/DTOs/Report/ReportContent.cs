namespace ObeAunQa.Modules.Accreditation.Application;

// One statement of a self-assessment section and the references it rests on ("E12" evidence, "D3" system figure).
public sealed record ReportStatement(string Text, IReadOnlyList<string> Refs);

// The text of one criterion: situation, strengths, weaknesses, improvement plan and the evidence still to add.
public sealed record ReportContent(
    IReadOnlyList<ReportStatement> Situation,
    IReadOnlyList<ReportStatement> Strengths,
    IReadOnlyList<ReportStatement> Weaknesses,
    IReadOnlyList<ReportStatement> Improvements,
    IReadOnlyList<string> MissingEvidence);

// A reference a section may cite: an evidence of the round (E…, EvidenceId set) or a frozen system figure (D…, Detail is the figure).
public sealed record ReportSource(string Ref, string Title, string Kind, long? EvidenceId = null, string? Detail = null);

// A programme figure frozen when the report was created.
public sealed record ReportFact(string Ref, string Group, string Text);
