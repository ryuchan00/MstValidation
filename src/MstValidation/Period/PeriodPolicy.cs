using System;
using System.Collections.Generic;
using System.Linq;

namespace MstValidation;

/// <summary>
/// How periods are interpreted. Decide it once per project and set <see cref="Default"/> at startup.
/// Every period rule uses this interpretation, so tables and rules never disagree.
/// </summary>
/// <example>
/// // once at startup, before validation
/// PeriodPolicy.Default = new PeriodPolicy
/// {
///     EndInclusive = false,
///     OpenEndValues = new[] { new DateTime(2099, 12, 31, 23, 59, 59) },
/// };
/// </example>
public sealed class PeriodPolicy
{
    /// <summary>The interpretation used when a period rule gets no policy.</summary>
    public static PeriodPolicy Default { get; set; } = new();

    /// <summary>
    /// false (default): half-open [start, end). A's end == B's start is not an overlap.
    /// true: closed [start, end]. A's end == B's start is an overlap.
    /// </summary>
    public bool EndInclusive { get; init; }

    /// <summary>
    /// End values that mean "open-ended" (no end). null always means open-ended.
    /// Default: DateTime.MaxValue only. Add your sentinel (such as 2099/12/31) here if you use one.
    /// </summary>
    public IReadOnlyList<DateTime> OpenEndValues { get; init; } = new[] { DateTime.MaxValue };

    /// <summary>
    /// The point after which NoEndTime treats an end as "meant to be open-ended but not written the agreed way".
    /// Default: 2090/01/01. Ends on or after it that are not in OpenEndValues are errors.
    /// </summary>
    public DateTime SuspiciousAfter { get; init; } = new(2090, 1, 1);

    /// <summary>Whether the end means open-ended.</summary>
    public bool IsOpenEnd(DateTime? end) => end is null || OpenEndValues.Contains(end.Value);

    /// <summary>The end used for comparison: DateTime.MaxValue if open-ended.</summary>
    public DateTime EffectiveEnd(DateTime? end) => IsOpenEnd(end) ? DateTime.MaxValue : end!.Value;

    /// <summary>start &lt; end (always true when open-ended).</summary>
    public bool IsValid(TimeRange r) => r.Start < EffectiveEnd(r.End);

    /// <summary>Whether two periods overlap.</summary>
    public bool Overlaps(TimeRange a, TimeRange b) => EndInclusive
        ? a.Start <= EffectiveEnd(b.End) && b.Start <= EffectiveEnd(a.End)
        : a.Start < EffectiveEnd(b.End) && b.Start < EffectiveEnd(a.End);

    /// <summary>Whether inner is within outer.</summary>
    public bool Contains(TimeRange outer, TimeRange inner)
        => inner.Start >= outer.Start && EffectiveEnd(inner.End) <= EffectiveEnd(outer.End);

    /// <summary>Whether start is before the end of period (equal is allowed when EndInclusive).</summary>
    public bool StartsBeforeEnd(DateTime start, TimeRange period) => EndInclusive
        ? start <= EffectiveEnd(period.End)
        : start < EffectiveEnd(period.End);

    internal string Format(TimeRange r)
        => $"{r.Start:yyyy/MM/dd HH:mm}..{(IsOpenEnd(r.End) ? Msg.OpenEnd : r.End!.Value.ToString("yyyy/MM/dd HH:mm"))}";
}
