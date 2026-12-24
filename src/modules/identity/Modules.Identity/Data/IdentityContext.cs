using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Starlights.Modules.Identity.Data;

internal sealed class IdentityContext(DbContextOptions<IdentityContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;

    /// <inheritdoc />
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateException exception) when (exception is not DbUpdateConcurrencyException && Database.CurrentTransaction is null)
        {
            // Inside a transaction the caller's execution strategy still needs the original error to decide on a retry.
            throw WithoutStoredValues(exception);
        }
    }

    /// <summary>
    /// Replaces a database error, which can quote an email address, with one that is safe to log.
    /// </summary>
    internal static DbUpdateException WithoutStoredValues(DbUpdateException exception)
    {
        var cause = exception.InnerException;
        var code = cause is SqlException sqlException ? $" {sqlException.Number}" : string.Empty;
        return new DbUpdateException($"Saving Identity data failed: {cause?.GetType().Name}{code}. Its message is omitted because it can contain personal data.");
    }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // This event logs the database's message; failures still reach the caller without stored values.
        optionsBuilder.ConfigureWarnings(warnings => warnings.Ignore(CoreEventId.SaveChangesFailed));
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("identity");
        builder.ApplyConfiguration(new ApplicationUserConfiguration());
        builder.ApplyConfiguration(new StoredSessionConfiguration());
        builder.Entity<DataProtectionKey>().ToTable("DataProtectionKeys");
    }
}
