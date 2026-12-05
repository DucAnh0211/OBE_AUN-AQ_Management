namespace ObeAunQa.Modules.Knowledge.Domain;

/// <summary>
/// One accepted chatbot question, kept per account and independent of threads, so deleting a conversation does not
/// reset the quota. Rows older than a day are purged opportunistically.
/// </summary>
public sealed class ChatUsage
{
    public long Id { get; set; }
    public long OwnerId { get; set; }
    public DateTime CreatedAt { get; set; }
}
