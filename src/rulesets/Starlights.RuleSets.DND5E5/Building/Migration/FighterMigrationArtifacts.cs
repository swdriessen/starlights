using System.Collections.Immutable;
using System.Security.Cryptography;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.Modules.Characters.Domain.Building.Migration;
using Starlights.RuleSets.Core.Content;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building.Migration;

// An execution-owned handle constructed only from independently verified actual bytes.
internal sealed class FighterMigrationArtifacts
{
    internal const string Root = "srd521:character:default";
    internal const string Fighter = "srd521:class:fighter";
    internal const string SourceId = "source:srd-5.2.1";
    internal static readonly CharacterContentBinding SourceBinding = new("srd-5.2.1", "0.2.0", Root);
    internal static readonly CharacterContentBinding TargetBinding = new("srd-5.2.1-f05", "1.3.0", Root);
    internal static readonly CharacterMigrationPair Pair = new("DND5E5", SourceBinding, TargetBinding,
        FighterSourceClassifier.PolicyVersion, 1);

    private FighterMigrationArtifacts(ContentPackDocument sourceDocument, ContentPack source, ContentPack target)
    {
        SourceDocument = sourceDocument;
        Source = source;
        Target = target;
    }

    internal ContentPackDocument SourceDocument { get; }
    internal ContentPack Source { get; }
    internal ContentPack Target { get; }

    internal static FighterMigrationArtifacts Verify(ImmutableArray<byte> source, ImmutableArray<byte> target)
    {
        VerifyDigest(source, FighterMigrationBaseline.SourcePackDigest);
        VerifyDigest(target, FighterMigrationBaseline.TargetPackDigest);
        var sourceDocument = Parse(source);
        var targetDocument = Parse(target);
        var interpreter = new ContentPackInterpreter();
        var sourcePack = interpreter.Interpret(sourceDocument);
        var targetPack = interpreter.Interpret(targetDocument);
        Validate(sourceDocument, sourcePack, SourceBinding, FighterMigrationBaseline.SourcePackDigest);
        Validate(targetDocument, targetPack, TargetBinding, FighterMigrationBaseline.TargetPackDigest);
        if (targetPack.Elements[Fighter].Property<FighterAdvancementProperty>() is null)
        {
            throw new InvalidOperationException("The exact Fighter migration target declaration is unavailable.");
        }
        return new(sourceDocument, sourcePack, targetPack);
    }

    private static void VerifyDigest(ImmutableArray<byte> bytes, string expected)
    {
        if (bytes.IsDefaultOrEmpty || Convert.ToHexString(SHA256.HashData(bytes.AsSpan())) != expected)
        {
            throw new InvalidOperationException("The exact Fighter migration artifact is untrusted.");
        }
    }

    private static ContentPackDocument Parse(ImmutableArray<byte> bytes)
    {
        var interpreter = new ContentPackInterpreter();
        using var stream = new MemoryStream(bytes.ToArray(), writable: false);
        return new ContentPackReader(new RulesetContentRegistry([interpreter])).Read(stream);
    }

    private static void Validate(ContentPackDocument document, ContentPack pack,
        CharacterContentBinding binding, string digest)
    {
        if (document.RulesetId != Pair.RulesetId || document.Id != binding.PackId
            || document.Version != binding.PackVersion || document.RawPackSha256 != digest
            || pack.PackId != binding.PackId || pack.Version != binding.PackVersion || pack.RawPackSha256 != digest
            || !pack.Elements.TryGetValue(Fighter, out var fighter) || fighter.Type != "class"
            || fighter.SourceId != SourceId || !pack.Sources.ContainsKey(SourceId))
        {
            throw new InvalidOperationException("The Fighter migration artifact does not match the frozen exact pair.");
        }
        pack.ValidateCharacterRoot(binding.CharacterElementId);
    }
}
