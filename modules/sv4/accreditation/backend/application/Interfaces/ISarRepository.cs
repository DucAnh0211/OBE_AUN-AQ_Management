using ObeAunQa.Modules.Accreditation.Domain.Entities;

namespace ObeAunQa.Modules.Accreditation.Application;

public interface ISarRepository
{
    Task<IReadOnlyList<SarFrameworkRequirement>> FrameworkAsync(long frameworkId, CancellationToken ct);

    Task<IReadOnlyList<SarDocumentResponse>> ListAsync(long accreditationId, CancellationToken ct);

    Task<SarDocumentResponse?> FindResponseAsync(long accreditationId, long sarId, CancellationToken ct);

    Task<SarDocument?> FindAsync(long accreditationId, long sarId, CancellationToken ct);

    // --- Outline (steps 1–3)

    Task<IReadOnlyList<SarOutlineNode>> NodesAsync(long sarId, bool tracked, CancellationToken ct);

    Task DeleteNodesAsync(long sarId, CancellationToken ct);

    // --- Sections and blocks (step 4)

    Task<IReadOnlyList<SarSection>> SectionsAsync(long sarId, CancellationToken ct);

    Task<SarSection?> SectionWithBlocksAsync(long sarId, long sectionId, CancellationToken ct);

    Task<(byte[] Content, string ContentType)?> BlockImageAsync(long sarId, long blockId, CancellationToken ct);

    // Removes a cut (sections, their blocks and claims); a SAR with reviewed claims is never re-cut.
    Task DeleteSectionsAsync(long sarId, CancellationToken ct);

    Task<bool> HasClaimsAsync(long sarId, CancellationToken ct);

    // --- Claims (step 6, per requirement on request)

    Task<IReadOnlyList<SarClaim>> ClaimsAsync(long sarId, long? requirementId, string? status, CancellationToken ct);

    Task<SarClaim?> ClaimAsync(long sarId, long claimId, CancellationToken ct);

    // Claims of a round that mention an LMS topic and are not rejected, tracked with their evidence edges.
    Task<IReadOnlyList<SarClaim>> ClaimsWithTopicAsync(long accreditationId, string topic, CancellationToken ct);

    // Proposed (unreviewed) claims of a section are regenerated on every extraction run; reviewed ones stay.
    Task DeleteProposedClaimsAsync(long sarId, long sectionId, CancellationToken ct);

    // Queues the sections and moves a ready SAR to "extracting"; false when the SAR is not ready (outline, cut, failure).
    Task<bool> QueueClaimsAsync(long sarId, IReadOnlyCollection<long> sectionIds, CancellationToken ct);

    Task SetClaimsStatusAsync(long sectionId, string status, string? error, CancellationToken ct);

    // Back to "sectioned" once no section waits; false while one was queued meanwhile (the worker continues).
    Task<bool> FinishExtractingAsync(SarDocument job, CancellationToken ct);

    // --- AI SAR check against the rubric (per requirement, with the claims of its section)

    Task<IReadOnlyList<RubricCheckpointInfo>> CheckpointsAsync(long frameworkId, CancellationToken ct);

    // Checks of a SAR with their findings, untracked; one requirement only when given.
    Task<IReadOnlyList<SarRequirementCheck>> ChecksAsync(long sarId, long? requirementId, CancellationToken ct);

    // The check of one requirement, tracked with its findings; null when the requirement was never checked.
    Task<SarRequirementCheck?> CheckAsync(long sarId, long requirementId, CancellationToken ct);

    Task<SarCheckpointFinding?> FindingAsync(long sarId, long findingId, CancellationToken ct);

    void Add(SarRequirementCheck check);

    // --- Worker lease

    // Extends the lease of a long run; updates job.LeaseUntil. False when the lease was lost.
    Task<bool> RenewLeaseAsync(SarDocument job, CancellationToken ct);

    // A person moves the SAR on (confirm, retry, reopen) from one of the given states; false when it was elsewhere.
    Task<bool> MoveAsync(long sarId, IReadOnlyCollection<string> from, string to, CancellationToken ct);

    // At most one runner per SAR, three attempts, expired leases are taken over.
    Task<SarDocument?> ClaimJobAsync(CancellationToken ct);

    // Only the lease holder may move the job; returns false when the lease was lost.
    Task<bool> UpdateJobAsync(SarDocument job, string status, string? error, string? warning, string? model, string? promptVersion,
        bool release, CancellationToken ct);

    Task SetOutlineSourceAsync(long sarId, string source, CancellationToken ct);

    void Add(SarDocument sar);

    void Add(SarOutlineNode node);

    void Add(SarSection section);

    // One section at a time: the tenancy guard compares every row of a save with every other.
    Task AddBlocksAsync(IReadOnlyCollection<SarBlock> blocks, CancellationToken ct);

    void Add(SarClaim claim);

    void Add(Evidence evidence);

    Task SaveAsync(CancellationToken ct);

    // All or nothing: an interrupted cut never leaves sections without their blocks.
    Task InTransactionAsync(Func<Task> work, CancellationToken ct);
}
