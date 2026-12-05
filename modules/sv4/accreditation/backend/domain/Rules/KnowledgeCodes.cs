namespace ObeAunQa.Modules.Accreditation.Domain.Rules;

// Vocabulary of the knowledge base index (contract docs/meeting-notes/2026-11-28-contract-knowledge-base-sv4-sv5.md).
public static class KnowledgeCodes
{
    public static class Kinds
    {
        public const string Document = "document";
        public const string Evidence = "evidence";
        public const string Sar = "sar";
        public static readonly string[] All = [Document, Evidence, Sar];
    }

    // Same values as the SV5 ingestion it replaces, so the knowledge base page reads them unchanged.
    public static class Statuses
    {
        public const string Uploaded = "uploaded";
        public const string Queued = "queued";
        public const string Processing = "processing";
        public const string Ready = "ready";
        public const string Failed = "failed";
        public const string Disabled = "disabled";
        public static readonly string[] All = [Uploaded, Queued, Processing, Ready, Failed, Disabled];
    }

    public const int MaxChunks = 2000;
    public const int MaxChunkText = 2400;
    public const int BatchSize = 128;
}
