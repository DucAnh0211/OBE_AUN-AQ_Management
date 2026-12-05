namespace ObeAunQa.Modules.Accreditation.Application;

// Audience of an uploaded document: "school", "staff" (lecturers and school admins) or "personal" (one student, OwnerUserId).
public sealed record DocumentAccess(string Scope, long? OwnerUserId = null);
