namespace ObeAunQa.Modules.Accreditation.Application;

// Status: present / missing for LMS data the system can check, manual for documents a reviewer must look for.
public sealed record GapExpectationStatus(long Id, string Title, string Kind, string? LmsSource, int? SourcePage, string Status);
