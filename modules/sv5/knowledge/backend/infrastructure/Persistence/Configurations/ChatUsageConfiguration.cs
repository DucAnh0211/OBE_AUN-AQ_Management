using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ObeAunQa.Modules.Knowledge.Domain;
namespace ObeAunQa.Modules.Knowledge.Infrastructure;
public sealed class ChatUsageConfiguration : IEntityTypeConfiguration<ChatUsage>
{
    public void Configure(EntityTypeBuilder<ChatUsage> b)
    {
        b.ToTable("chat_usage", "knowledge"); b.HasKey(x => x.Id);
        b.Property(x => x.Id).UseIdentityAlwaysColumn();
        b.HasIndex(x => new { x.OwnerId, x.CreatedAt });
    }
}
