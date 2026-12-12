using System.Security.Cryptography;

namespace Starlights.RuleSets.DND5E5.Building;

/// <summary>Produces a single Hit Point die result during a reserved preview operation.</summary>
public interface IHitPointDieRoller
{
    /// <summary>Rolls a die with results from one through <paramref name="dieSize"/>.</summary>
    int Roll(int dieSize);
}

/// <summary>Uses the platform cryptographic random number generator for Hit Point dice.</summary>
public sealed class HitPointDieRoller : IHitPointDieRoller
{
    /// <inheritdoc />
    public int Roll(int dieSize)
    {
        if (dieSize < 1 || dieSize == int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(dieSize));
        }

        return RandomNumberGenerator.GetInt32(1, dieSize + 1);
    }
}
