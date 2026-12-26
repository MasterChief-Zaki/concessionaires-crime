using System;
using Concessionaire.Core.Case;

namespace Concessionaire.Core.Tutorial;

public enum LeverBalance { LoadHeavier, Level, EffortHeavier }

/// <summary>Measured from the load, independent of reading direction. Positive travel means up.</summary>
public readonly record struct LeverReading(int LoadArm, int EffortArm, LeverBalance Balance, int LoadTravel, int EffortTravel);

/// <summary>
/// A light rigid bar with a sliding support. Compare the moments of two hanging masses (gravity cancels).
/// A stop limits the tilt to a rise of one centimetre per five along the bar. A grounded load cannot sink.
/// </summary>
public sealed record LeverModel(string SlotId, PuzzleVersion Version, int LengthCm, int LoadKg, int EffortKg, bool Grounded)
    : PuzzleTryOut(SlotId, Version)
{
    public const int StepCm = 10;

    protected override bool IsValid => LengthCm >= 2 * StepCm && LengthCm % (2 * StepCm) == 0 && LoadKg > 0 && EffortKg > 0;

    public LeverReading Push(int pivotCm)
    {
        var limited = Math.Clamp(pivotCm, StepCm, LengthCm - StepCm);
        var loadArm = (limited + StepCm / 2) / StepCm * StepCm;
        var effortArm = LengthCm - loadArm;
        var direction = ((long)EffortKg * effortArm).CompareTo((long)LoadKg * loadArm);
        var balance = direction switch
        {
            > 0 => LeverBalance.EffortHeavier,
            < 0 => LeverBalance.LoadHeavier,
            _ => LeverBalance.Level,
        };
        var tilt = Grounded ? Math.Max(0, direction) : direction;
        return new LeverReading(loadArm, effortArm, balance, tilt * loadArm / 5, -tilt * effortArm / 5);
    }
}
