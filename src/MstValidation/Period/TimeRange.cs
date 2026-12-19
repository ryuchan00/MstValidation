using System;

namespace MstValidation;

/// <summary>A start and an end. A null end means open-ended.</summary>
public readonly struct TimeRange
{
    /// <summary>The start.</summary>
    public DateTime Start { get; }

    /// <summary>The end, or null if open-ended.</summary>
    public DateTime? End { get; }

    /// <summary>Creates a period.</summary>
    public TimeRange(DateTime start, DateTime? end)
    {
        Start = start;
        End = end;
    }

    /// <inheritdoc />
    public override string ToString() => PeriodPolicy.Default.Format(this);
}

/// <summary>
/// A table with a period. Define the period columns here, once, and the period rules use it.
/// Implement it explicitly: no public member is added, so MessagePack serialization does not change.
/// </summary>
/// <example>
/// public record MstGacha : IValidatable&lt;MstGacha&gt;, IHasPeriod
/// {
///     public DateTime StartAt { get; set; }
///     public DateTime EndAt { get; set; }
///     TimeRange IHasPeriod.Period =&gt; new(StartAt, EndAt);
/// }
/// </example>
public interface IHasPeriod
{
    /// <summary>The period of the row.</summary>
    TimeRange Period { get; }
}
