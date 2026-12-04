using BuildingBlocks.Application.Abstractions;
using BuildingBlocks.Domain;
using BuildingBlocks.Infrastructure.Persistence;
using Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Identity.Infrastructure.Persistence;

/// <summary>
/// The service checks that an email is free before saving, but two requests can pass that check together.
/// The unique index then decides, and its violation is reported like the check would have.
/// </summary>
internal sealed class IdentityUnitOfWork(IdentityDbContext context) : IUnitOfWork
{
    internal const string UserEmailIndex = "IX_users_TenantId_NormalizedEmail";

    private readonly UnitOfWork<IdentityDbContext> _inner = new(context);

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _inner.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: UserEmailIndex,
        })
        {
            throw new DomainException(IdentityErrors.EmailTaken, "A user with this email already exists.");
        }
    }
}
