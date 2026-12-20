using System;

namespace MstValidation;

/// <summary>
/// Tells the period rules which columns hold a table's start and end, without changing the table type.
/// Use it for generated tables, where implementing <see cref="IHasPeriod"/> would need a partial class
/// and an extra property next to the serialized ones.
/// Register once at startup, before validation.
/// </summary>
/// <example>
/// PeriodColumns.Register&lt;MstEvent&gt;(x =&gt; x.StartTime, x =&gt; x.EndTime);   // EndTime: DateTime
/// PeriodColumns.Register&lt;MstGacha&gt;(x =&gt; x.StartTime, x =&gt; x.EndTime);   // EndTime: DateTime? (null = open-ended)
/// </example>
public static class PeriodColumns
{
    /// <summary>Registers the start and end columns of <typeparamref name="T"/>.</summary>
    public static void Register<T>(Func<T, DateTime> start, Func<T, DateTime> end)
    {
        if (start is null) throw new ArgumentNullException(nameof(start));
        if (end is null) throw new ArgumentNullException(nameof(end));
        PeriodOf<T>.Registered = row => new TimeRange(start(row), end(row));
    }

    /// <summary>Registers the start and end columns of <typeparamref name="T"/>. A null end means open-ended.</summary>
    public static void Register<T>(Func<T, DateTime> start, Func<T, DateTime?> end)
    {
        if (start is null) throw new ArgumentNullException(nameof(start));
        if (end is null) throw new ArgumentNullException(nameof(end));
        PeriodOf<T>.Registered = row => new TimeRange(start(row), end(row));
    }

    /// <summary>Removes the registration of <typeparamref name="T"/>.</summary>
    public static void Unregister<T>() => PeriodOf<T>.Registered = null;

    /// <summary>Whether the period rules can read the period of <typeparamref name="T"/>.</summary>
    public static bool IsKnown<T>() => PeriodOf<T>.Registered is not null || PeriodOf<T>.ImplementsInterface;
}

/// <summary>Reads the period of a row: a registration first, then <see cref="IHasPeriod"/>.</summary>
internal static class PeriodOf<T>
{
    public static Func<T, TimeRange>? Registered;
    public static readonly bool ImplementsInterface = typeof(IHasPeriod).IsAssignableFrom(typeof(T));

    public static TimeRange Get(T row)
    {
        var registered = Registered;
        if (registered is not null) return registered(row);
        if (ImplementsInterface) return ((IHasPeriod)row!).Period;
        throw new InvalidOperationException(
            $"The period rules do not know the period columns of {typeof(T).Name}. " +
            $"Call PeriodColumns.Register<{typeof(T).Name}>(x => x.Start, x => x.End) at startup, or implement IHasPeriod.");
    }
}
