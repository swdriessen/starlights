using System.Data;
using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Starlights.Modules.Characters.Domain.Characters;
using Starlights.Modules.Characters.Domain.Classes;

namespace Starlights.Modules.Characters.Data.EntityFramework.Building.Migration;

internal static class MigrationLocks
{
    internal static async Task<MigrationTransaction> BeginAsync(CharactersContext context, CancellationToken cancellationToken)
    {
        if (context.Database.IsSqlServer())
        {
            return new(await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken));
        }
        if (context.Database.IsSqlite())
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            var connection = (SqliteConnection)context.Database.GetDbConnection();
            // deferred:false issues BEGIN IMMEDIATE before any corresponding read.
            var transaction = connection.BeginTransaction(IsolationLevel.Serializable, deferred: false);
            try
            {
                return new((await context.Database.UseTransactionAsync(transaction, cancellationToken))!, transaction);
            }
            catch
            {
                await transaction.DisposeAsync();
                throw;
            }
        }
        throw new InvalidOperationException("Migration requires SQL Server SERIALIZABLE or SQLite BEGIN IMMEDIATE.");
    }

    internal static async Task LockCharacterAsync(CharactersContext context, Guid characterId, CancellationToken cancellationToken)
    {
        if (context.Database.IsSqlServer())
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.Transaction = context.Database.CurrentTransaction!.GetDbTransaction();
            command.CommandText = """
                SELECT [id] FROM [characters].[character] WITH (UPDLOCK,HOLDLOCK)
                WHERE [id] = @id;
                SELECT [character_id] FROM [characters].[character_build] WITH (UPDLOCK,HOLDLOCK)
                WHERE [character_id] = @id;
                """;
            AddId(command, characterId);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.NextResultAsync(cancellationToken)) { }
        }
        else if (!context.Database.IsSqlite() || context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("The protected read requires an immediate/serializable transaction.");
        }
    }

    internal static async Task<int> ReadLegacyCountAsync(CharactersContext context, Guid characterId,
        bool locked, CancellationToken cancellationToken)
    {
        if (locked && context.Database.IsSqlServer())
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.Transaction = context.Database.CurrentTransaction!.GetDbTransaction();
            command.CommandText = """
                SELECT COUNT(*) FROM [characters].[component_class]
                WITH (UPDLOCK,HOLDLOCK,INDEX(IX_component_class_parent_character))
                WHERE [parent_character] = @id;
                """;
            AddId(command, characterId);
            return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
        }
        return await context.Set<ClassComponent>().CountAsync(
            value => value.ParentCharacter == new CharacterId(characterId), cancellationToken);
    }

    private static void AddId(DbCommand command, Guid id)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = "@id";
        parameter.Value = id;
        command.Parameters.Add(parameter);
    }
}
