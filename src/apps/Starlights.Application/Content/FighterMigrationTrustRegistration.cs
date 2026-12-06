using System.Collections.Immutable;
using System.Security.Cryptography;
using Starlights.Modules.Characters.Data.ContentMigration;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.DND5E5.Building.Migration;
using Starlights.RuleSets.DND5E5.Rules;

namespace Starlights.Application.Content;

/// <summary>
/// Prepares one cohesive administrator trust declaration from independently verified
/// immutable embedded artifacts. It deliberately does not register services or consumers.
/// </summary>
public static class FighterMigrationTrustRegistration
{
    /// <summary>
    /// Creates the exact planner, immutable descriptor loaders and independent detail
    /// validator together. Activation remains a separate, reviewed host operation.
    /// </summary>
    public static (ICharacterMigrationPlanner Planner, CharacterMigrationDescriptor Descriptor,
        ICharacterMigrationPreviewDetailValidator DetailValidator) CreateVerified()
    {
        var source = Read("srd-5.2.1-reference.json");
        var target = Read("srd-5.2.1-f05-1.3.0.json");
        var sourceDigest = Convert.ToHexString(SHA256.HashData(source.AsSpan()));
        var targetDigest = Convert.ToHexString(SHA256.HashData(target.AsSpan()));
        var (planner, validator) = FighterMigrationRegistration.CreateVerified(source, target);
        var descriptor = new CharacterMigrationDescriptor(planner.Pair,
            new(sourceDigest, cancellationToken => Copy(source, cancellationToken)),
            new(targetDigest, cancellationToken => Copy(target, cancellationToken)));
        return (planner, descriptor, validator);
    }

    private static ImmutableArray<byte> Read(string file)
    {
        using var stream = typeof(Ruleset).Assembly.GetManifestResourceStream($"Starlights.RuleSets.DND5E5.Content.{file}")
            ?? throw new InvalidOperationException("An exact Fighter migration artifact is unavailable.");
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return ImmutableArray.CreateRange(bytes.ToArray());
    }

    private static Task<byte[]> Copy(ImmutableArray<byte> bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(bytes.ToArray());
    }
}
