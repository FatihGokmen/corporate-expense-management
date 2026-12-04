using Duende.IdentityServer.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

/// <summary>Refresh tokens survive restarts and are shared by every instance of the service.</summary>
internal sealed class PersistedGrantConfiguration : IEntityTypeConfiguration<PersistedGrant>
{
    public void Configure(EntityTypeBuilder<PersistedGrant> builder)
    {
        builder.ToTable("persisted_grants");
        builder.HasKey(g => g.Key);
        builder.Property(g => g.Key).HasMaxLength(200);
        builder.Property(g => g.Type).HasMaxLength(50).IsRequired();
        builder.Property(g => g.SubjectId).HasMaxLength(200).IsRequired(false);
        builder.Property(g => g.SessionId).HasMaxLength(100);
        builder.Property(g => g.ClientId).HasMaxLength(200).IsRequired();
        builder.Property(g => g.Description).HasMaxLength(200);
        builder.Property(g => g.Data).IsRequired();

        builder.HasIndex(g => new { g.SubjectId, g.ClientId, g.Type });
        builder.HasIndex(g => new { g.SubjectId, g.SessionId, g.Type });
        builder.HasIndex(g => g.Expiration);
    }
}
