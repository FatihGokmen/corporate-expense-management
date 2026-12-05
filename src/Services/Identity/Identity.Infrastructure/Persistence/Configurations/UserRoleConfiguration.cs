using Identity.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Identity.Infrastructure.Persistence.Configurations;

internal sealed class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(r => r.Id);

        // Ids are assigned by the domain; a new role found through the navigation must be inserted, not updated.
        builder.Property(r => r.Id).ValueGeneratedNever();
        builder.Property(r => r.Role).HasMaxLength(50);

        // Removed roles stay as history, so only one active row per role is enforced.
        builder.HasIndex(r => new { r.UserId, r.Role })
            .IsUnique()
            .HasFilter("\"IsDeleted\" = false");
    }
}
