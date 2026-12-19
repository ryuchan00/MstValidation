using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MasterMemory;

namespace MstValidation.Internal;

/// <summary>
/// Caches results computed once per table (reference indexes, duplicate sets, and so on).
///
/// Validate runs once per row, so scanning the whole table in every row would cost rows × rows.
/// Results are keyed by the table data instance (TableData). Within one validation every row sees the same instance,
/// and a rebuilt database has a new one (verified with MasterMemory 4.0.0).
/// The cache is a ConditionalWeakTable, so it goes away with the database.
/// </summary>
internal static class TableCache
{
    static readonly ConditionalWeakTable<object, Dictionary<CacheKey, object>> Cache = new();

    // Remember the last two tables to avoid ConditionalWeakTable lookups.
    // Validating one row goes back and forth between its own table and a referenced table, hence two.
    [ThreadStatic] static object? _table0, _table1;
    [ThreadStatic] static Dictionary<CacheKey, object>? _entries0, _entries1;

    /// <summary>
    /// Looks up the cache. Callers compute and <see cref="Add"/> only on a miss.
    /// (Passing the computation as a lambda would allocate a closure even on a hit.)
    /// </summary>
    public static bool TryGet<TResult>(object table, CacheKey key, out TResult result)
        where TResult : class
    {
        // Level 1: the last few hits, compared by reference only (no reflection, no hashing).
        var l1 = _l1 ??= new L1Entry[L1Size];
        for (var i = 0; i < l1.Length; i++)
        {
            if (ReferenceEquals(l1[i].Table, table) && l1[i].Key.SameInstanceAs(key))
            {
                result = (TResult)l1[i].Value!;
                return true;
            }
        }

        // Level 2: the per-table dictionary.
        var entries = EntriesOf(table);
        lock (entries)
        {
            if (entries.TryGetValue(key, out var cached))
            {
                result = (TResult)cached;
                RememberL1(table, key, result);
                return true;
            }
        }
        result = null!;
        return false;
    }

    public static TResult Add<TResult>(object table, CacheKey key, TResult value)
        where TResult : class
    {
        var entries = EntriesOf(table);
        lock (entries) entries[key] = value;
        RememberL1(table, key, value);
        return value;
    }

    // Rules on one row hit several entries in turn, so keep a few.
    const int L1Size = 8;
    [ThreadStatic] static L1Entry[]? _l1;
    [ThreadStatic] static int _l1Next;

    struct L1Entry
    {
        public object? Table;
        public CacheKey Key;
        public object? Value;
    }

    static void RememberL1(object table, CacheKey key, object value)
    {
        var l1 = _l1 ??= new L1Entry[L1Size];
        l1[_l1Next] = new L1Entry { Table = table, Key = key, Value = value };
        _l1Next = (_l1Next + 1) % L1Size;
    }

    static Dictionary<CacheKey, object> EntriesOf(object table)
    {
        if (ReferenceEquals(table, _table0)) return _entries0!;
        if (ReferenceEquals(table, _table1))
        {
            // move the more recent one to slot 0
            (_table0, _table1) = (_table1, _table0);
            (_entries0, _entries1) = (_entries1, _entries0);
            return _entries0!;
        }

        var entries = Cache.GetValue(table, _ => new Dictionary<CacheKey, object>());
        (_table1, _entries1) = (_table0, _entries0);
        (_table0, _entries0) = (table, entries);
        return entries;
    }

    /// <summary>
    /// The data of the table being validated.
    /// IValidator is created per row, and GetTableSet() allocates on every call.
    /// Several rules on one row share the same IValidator, so the last result is reused.
    /// </summary>
    public static IReadOnlyList<T> TableOf<T>(IValidator<T> v)
    {
        if (!ReferenceEquals(v, Last<T>.Validator))
        {
            Last<T>.Validator = v;
            Last<T>.Table = v.GetTableSet().TableData;
        }
        return Last<T>.Table!;
    }

    /// <summary>The data of a referenced table. Reused within a row, like <see cref="TableOf{T}"/>.</summary>
    public static IReadOnlyList<TRef> ReferenceTableOf<T, TRef>(IValidator<T> v)
    {
        if (!ReferenceEquals(v, LastRef<T, TRef>.Validator))
        {
            LastRef<T, TRef>.Validator = v;
            LastRef<T, TRef>.Table = v.GetReferenceSet<TRef>().TableData;
        }
        return LastRef<T, TRef>.Table!;
    }

    static class Last<T>
    {
        [ThreadStatic] public static object? Validator;
        [ThreadStatic] public static IReadOnlyList<T>? Table;
    }

    static class LastRef<T, TRef>
    {
        [ThreadStatic] public static object? Validator;
        [ThreadStatic] public static IReadOnlyList<TRef>? Table;
    }

    /// <summary>
    /// A key made of the rule name, selectors (lambdas) and extra values (expected values and so on).
    /// A lambda that captures no variables has the same MethodInfo at each call site.
    /// It is a struct, so building it for every row allocates nothing.
    /// </summary>
    public static CacheKey KeyOf(string rule, Delegate? a = null, Delegate? b = null, Delegate? c = null,
        object? extra = null, long number = 0)
        => new(rule, a, b, c, extra, number);
}

/// <remarks>
/// Selectors are kept as delegates. Equality for the dictionary compares their MethodInfo, so the same lambda
/// matches even if the delegate instance differs (C# caches non-capturing lambdas, so it usually does not).
/// <see cref="SameInstanceAs"/> compares by reference only, for the level-1 cache.
/// </remarks>
internal readonly struct CacheKey : IEquatable<CacheKey>
{
    readonly string _rule;
    readonly object? _a, _b, _c, _extra;
    readonly long _number;   // numeric extra key, kept apart from _extra to avoid boxing on every row

    public CacheKey(string rule, object? a, object? b, object? c, object? extra, long number = 0)
    {
        _rule = rule;
        _a = a;
        _b = b;
        _c = c;
        _extra = extra;
        _number = number;
    }

    /// <summary>Same rule, same delegate instances, same extra values. No reflection.</summary>
    public bool SameInstanceAs(in CacheKey o)
        => _number == o._number && ReferenceEquals(_rule, o._rule)
           && ReferenceEquals(_a, o._a) && ReferenceEquals(_b, o._b) && ReferenceEquals(_c, o._c)
           && (ReferenceEquals(_extra, o._extra) || Equals(_extra, o._extra));

    public bool Equals(CacheKey o)
        => _number == o._number && _rule == o._rule
           && Same(_a, o._a) && Same(_b, o._b) && Same(_c, o._c) && Equals(_extra, o._extra);

    static bool Same(object? x, object? y)
        => ReferenceEquals(x, y) || (x is Delegate dx && y is Delegate dy ? dx.Method == dy.Method : Equals(x, y));

    static int Hash(object? x) => x is Delegate d ? d.Method.GetHashCode() : x?.GetHashCode() ?? 0;

    public override bool Equals(object? obj) => obj is CacheKey o && Equals(o);

    public override int GetHashCode()
    {
        unchecked
        {
            var h = _rule.GetHashCode();
            h = h * 31 + Hash(_a);
            h = h * 31 + Hash(_b);
            h = h * 31 + Hash(_c);
            h = h * 31 + (_extra?.GetHashCode() ?? 0);
            h = h * 31 + _number.GetHashCode();
            return h;
        }
    }
}

/// <summary>Compares rows by reference. Records compare by value, which is not what we want here.</summary>
internal sealed class ReferenceComparer<T> : IEqualityComparer<T> where T : class
{
    public static readonly ReferenceComparer<T> Instance = new();
    public bool Equals(T? x, T? y) => ReferenceEquals(x, y);
    public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
}

/// <summary>
/// Builds a HashSet from a caller's array (allowed tags, URL schemes, ...) once per array instance.
/// Pass the same array (e.g. a static readonly field) and no HashSet is built per row.
/// </summary>
internal static class SetCache
{
    static readonly ConditionalWeakTable<string[], HashSet<string>> Sets = new();

    public static HashSet<string> Of(string[] values)
        => Sets.GetValue(values, v => new HashSet<string>(v, StringComparer.OrdinalIgnoreCase));
}
