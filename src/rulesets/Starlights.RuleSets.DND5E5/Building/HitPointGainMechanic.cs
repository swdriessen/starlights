using Starlights.RuleSets.Core.Progression;
using Starlights.Modules.Characters.Domain.Building;
using Starlights.RuleSets.DND5E5.Content;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Identifies a trusted compiled mechanic and its contract version.</summary>
public readonly record struct MechanicKey(string Id, int Version);

/// <summary>One retained gain supplied to a Hit Point mechanic.</summary>
public sealed record HitPointGainInput(string EntryId, int AttainedLevel, int? AcceptedBase, int? ModifierAtGain);

/// <summary>Verified occurrence and declaration binding for one Hit Point ledger.</summary>
public sealed class HitPointProgressionContext
{
    internal HitPointProgressionContext(OccurrenceKey origin, OccurrenceKey owner, OccurrenceKey entry,
        ProgressionDeclaration declaration, int level, CharacterContentBinding content,
        HitPointGainComponent authoredMechanic)
    {
        Origin = origin;
        Owner = owner;
        Entry = entry;
        Declaration = declaration;
        Level = level;
        Content = content;
        AuthoredMechanic = authoredMechanic;
    }

    /// <summary>The adapter mechanic occurrence.</summary>
    public OccurrenceKey Origin { get; }
    /// <summary>The actual owning class occurrence.</summary>
    public OccurrenceKey Owner { get; }
    /// <summary>The retained class entry occurrence.</summary>
    public OccurrenceKey Entry { get; }
    /// <summary>The bounded declared progression.</summary>
    public ProgressionDeclaration Declaration { get; }
    /// <summary>The resolved current level.</summary>
    public int Level { get; }
    /// <summary>The exact content pin for the declaration.</summary>
    public CharacterContentBinding Content { get; }
    /// <summary>The matched authored declaration.</summary>
    public HitPointGainComponent AuthoredMechanic { get; }
}

/// <summary>A retained ledger evaluated against independently resolved current input.</summary>
public sealed record HitPointMechanicInput(
    HitPointProgressionContext Binding, IReadOnlyList<HitPointGainInput> Gains, int? CurrentModifier);

/// <summary>One evaluated gain and its current adjustment.</summary>
public sealed record HitPointGainResult(int? Adjustment, int? Contribution);

/// <summary>The unfloored ledger contribution and its gain evidence.</summary>
public sealed record HitPointMechanicResult(int? Contribution, IReadOnlyList<HitPointGainResult> Gains);

/// <summary>A trusted Ruleset mechanic with a unique registration key.</summary>
public interface IDndMechanic
{
    /// <summary>Gets the unique registration key.</summary>
    MechanicKey Key { get; }
}

/// <summary>A trusted implementation of the bounded Hit Point gain mechanic.</summary>
public interface IHitPointGainMechanic : IDndMechanic
{
    /// <summary>Evaluates retained gains without mutating them or drawing dice.</summary>
    HitPointMechanicResult Evaluate(HitPointMechanicInput input);
}

/// <summary>Immutable registry of trusted compiled D&amp;D mechanics.</summary>
public sealed class DndMechanicRegistry
{
    private readonly IReadOnlyDictionary<MechanicKey, IDndMechanic> _mechanics;

    /// <summary>Creates a registry, rejecting invalid or duplicate registrations.</summary>
    public DndMechanicRegistry(IEnumerable<IDndMechanic> mechanics)
    {
        ArgumentNullException.ThrowIfNull(mechanics);
        var registrations = new Dictionary<MechanicKey, IDndMechanic>();
        foreach (var mechanic in mechanics)
        {
            if (mechanic is null || string.IsNullOrWhiteSpace(mechanic.Key.Id) || mechanic.Key.Version < 1
                || !registrations.TryAdd(mechanic.Key, mechanic))
            {
                throw new InvalidOperationException("The D&D mechanic registry contains an invalid or duplicate key.");
            }
        }

        _mechanics = new System.Collections.ObjectModel.ReadOnlyDictionary<MechanicKey, IDndMechanic>(registrations);
    }

    /// <summary>Resolves an exact key or fails when no implementation was registered.</summary>
    public IDndMechanic Require(MechanicKey key)
    {
        return _mechanics.TryGetValue(key, out var mechanic)
            ? mechanic : throw new InvalidOperationException("The required D&D mechanic is not registered.");
    }

    /// <summary>Resolves an exact key and validates the expected mechanic contract.</summary>
    public T Require<T>(MechanicKey key) where T : class, IDndMechanic
    {
        return Require(key) as T
            ?? throw new InvalidOperationException("The registered D&D mechanic has an incompatible contract.");
    }

    /// <summary>Creates the immutable default registry used by D&amp;D composition.</summary>
    public static DndMechanicRegistry CreateDefault()
    {
        return new([new HitPointGainMechanic()]);
    }
}

/// <summary>Calculates retained per-level Hit Point gain contributions.</summary>
public sealed class HitPointGainMechanic : IHitPointGainMechanic
{
    /// <summary>The supported D&amp;D Hit Point mechanic key.</summary>
    public static MechanicKey SupportedKey => new("DND5E5.hit-point-gain", 1);

    /// <inheritdoc />
    public MechanicKey Key => SupportedKey;

    /// <inheritdoc />
    public HitPointMechanicResult Evaluate(HitPointMechanicInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Binding);
        ArgumentNullException.ThrowIfNull(input.Gains);
        var binding = input.Binding;
        if (binding.Origin.Parent != binding.Entry || binding.Entry.Parent != binding.Owner
            || binding.Entry.Kind != OccurrenceKind.Entry
            || binding.Origin.Kind != OccurrenceKind.Grant
            || binding.Level < binding.Declaration.Minimum || binding.Level > binding.Declaration.Maximum
            || input.Gains.Any(gain => gain is null || gain.EntryId != binding.Entry.First
                || gain.AttainedLevel < binding.Declaration.Minimum || gain.AttainedLevel > binding.Declaration.Maximum)
            || input.Gains.Select(gain => (gain.EntryId, gain.AttainedLevel)).Distinct().Count() != input.Gains.Count)
        {
            throw new InvalidOperationException("The Hit Point mechanic requires a unique, bound progression ledger.");
        }
        var gains = input.Gains.Select(gain => new HitPointLedger.Gain(gain.EntryId, gain.AttainedLevel,
            gain.AttainedLevel <= binding.Level, gain.AcceptedBase, gain.ModifierAtGain)).ToArray();
        return HitPointLedger.Evaluate(gains, input.CurrentModifier, true);
    }

    internal static int AcceptedBase(int rawInput, int modifier, bool rolled)
    {
        var adjusted = (long)rawInput + modifier;
        return checked((int)(rolled ? Math.Max(1L, adjusted) : adjusted));
    }
}
