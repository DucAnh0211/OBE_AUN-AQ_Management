namespace ObeAunQa.Modules.Accreditation.Application;

// SV4 only: an evidence original may also be a photo or a scan (JPG, PNG, WebP). The shared IDocumentLibrary keeps
// accepting text documents only, so SAR processing and the SV5 knowledge base never receive an image.
public interface IEvidenceFileLibrary
{
    // Stored for school staff, like every evidence original.
    Task<SourceDocumentInfo> UploadEvidenceAsync(string title, string fileName, byte[] bytes, long actor, CancellationToken ct);
}
