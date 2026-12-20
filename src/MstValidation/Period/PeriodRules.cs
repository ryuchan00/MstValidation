using System;
using System.Runtime.CompilerServices;
using MasterMemory;
using MstValidation.Internal;

namespace MstValidation;

/// <summary>
/// Period rules. Each table defines its period columns once: with PeriodColumns.Register (no change to the table)
/// or by implementing IHasPeriod.
/// The interpretation (half-open or not, how open-ended is written) is PeriodPolicy.Default; pass policy to override it.
/// </summary>
public static class PeriodRules
{
    /// <summary>start &lt; end (open-ended is fine).</summary>
    public static void Period<T>(this IValidator<T> v, PeriodPolicy? policy = null)
    {
        var p = policy ?? PeriodPolicy.Default;
        var period = PeriodOf<T>.Get(RowAccess.Current(v));
        if (!p.IsValid(period)) v.Fail(Msg.PeriodInvalid(p.Format(period), period.Start, period.End));
    }

    /// <summary>
    /// Open-ended periods are written the agreed way.
    /// Ends on or after PeriodPolicy.SuspiciousAfter (default: year 2090) that are not in PeriodPolicy.OpenEndValues are errors.
    /// Example: open-ended was agreed to be 2099/12/31 23:59:59, but 2099/12/31 00:00 or 9999/12/31 slipped in.
    /// </summary>
    public static void NoEndTime<T>(this IValidator<T> v, PeriodPolicy? policy = null)
    {
        var p = policy ?? PeriodPolicy.Default;
        var end = PeriodOf<T>.Get(RowAccess.Current(v)).End;
        if (!p.IsOpenEnd(end) && end!.Value >= p.SuspiciousAfter) v.Fail(Msg.NoEndTime(end.Value, p.OpenEndValues));
    }

    /// <summary>
    /// The child's period is within the period of the referenced (parent) row. Example: a gacha runs within its event.
    /// Does nothing when the parent is missing (Reference checks that; this avoids reporting one mistake twice).
    /// </summary>
    /// <example>v.PeriodWithinReference(x =&gt; x.EventId, (MstEvent e) =&gt; e.Id);</example>
    public static void PeriodWithinReference<T, TRef, TKey>(this IValidator<T> v, Func<T, TKey> foreignKey, Func<TRef, TKey> referenceKey,
        PeriodPolicy? policy = null,
        [CallerArgumentExpression(nameof(referenceKey))] string referenceKeyExpr = "")
        where TKey : notnull
    {
        var p = policy ?? PeriodPolicy.Default;
        var row = RowAccess.Current(v);
        if (!ReferenceRules.TryGetReference(v, row, foreignKey, referenceKey, referenceKeyExpr, out var key, out var parent)) return;

        var period = PeriodOf<T>.Get(row);
        var parentPeriod = PeriodOf<TRef>.Get(parent);
        if (!p.Contains(parentPeriod, period))
            v.Fail(Msg.PeriodNotWithin(p.Format(period), typeof(TRef).Name, key, p.Format(parentPeriod)));
    }

    /// <summary>
    /// The child's start is before the end of the referenced (parent) row. The child's end may run past the parent's.
    /// Example: an exchange shop that stays open for a while after its event ends.
    /// Does nothing when the parent is missing.
    /// </summary>
    public static void StartBeforeReferenceEnd<T, TRef, TKey>(this IValidator<T> v, Func<T, TKey> foreignKey, Func<TRef, TKey> referenceKey,
        PeriodPolicy? policy = null,
        [CallerArgumentExpression(nameof(referenceKey))] string referenceKeyExpr = "")
        where TKey : notnull
    {
        var p = policy ?? PeriodPolicy.Default;
        var row = RowAccess.Current(v);
        if (!ReferenceRules.TryGetReference(v, row, foreignKey, referenceKey, referenceKeyExpr, out var key, out var parent)) return;

        var start = PeriodOf<T>.Get(row).Start;
        var parentPeriod = PeriodOf<TRef>.Get(parent);
        if (!p.StartsBeforeEnd(start, parentPeriod))
            v.Fail(Msg.StartNotBeforeEnd(start, typeof(TRef).Name, key, p.Format(parentPeriod)));
    }
}
