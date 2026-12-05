using ObeAunQa.Modules.Accreditation.Domain.Rules;

namespace ObeAunQa.Modules.Accreditation.Tests;

public sealed class SourceFileTypesTests
{
    [Theory]
    [InlineData("image/jpeg", new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10 })]
    [InlineData("image/png", new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0 })]
    [InlineData("image/webp", new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 0, 0, 0, 0x57, 0x45, 0x42, 0x50, 0x56 })]
    [InlineData("application/pdf", new byte[] { 0x25, 0x50, 0x44, 0x46 })]
    public void Accepts_a_file_that_starts_with_its_signature(string contentType, byte[] bytes)
    {
        Assert.True(SourceFileTypes.HasSignature(contentType, bytes));
    }

    [Theory]
    [InlineData("image/jpeg", new byte[] { 0x25, 0x50, 0x44, 0x46 })]
    [InlineData("image/png", new byte[] { 0xFF, 0xD8, 0xFF })]
    [InlineData("image/webp", new byte[] { 0x52, 0x49, 0x46, 0x46, 1, 0, 0, 0, 0x41, 0x56, 0x49, 0x20 })]
    [InlineData("image/png", new byte[0])]
    public void Rejects_a_renamed_file(string contentType, byte[] bytes)
    {
        Assert.False(SourceFileTypes.HasSignature(contentType, bytes));
    }

    [Fact]
    public void Images_are_evidence_types_only()
    {
        Assert.Equal("image/png", SourceFileTypes.Images[".PNG"]);
        Assert.False(SourceFileTypes.Documents.ContainsKey(".png"));
        Assert.False(SourceFileTypes.Images.ContainsKey(".svg"));
        Assert.True(SourceFileTypes.IsImage("image/webp"));
        Assert.False(SourceFileTypes.IsImage("application/pdf"));
    }
}
