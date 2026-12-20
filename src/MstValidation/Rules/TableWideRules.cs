using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using MasterMemory;
using MasterMemory.Validation;
using MstValidation.Internal;

namespace MstValidation;

/// <summary>
/// Rules that look at the whole table.
/// </summary>
/// <remarks>
/// These rules do not use IValidator.CallOnce(). CallOnce returns true only for its first call in a validation,
/// and a Fail inside it is always recorded on the first row.
/// Instead, each rule computes its result for the whole table once, caches it, and reports an error on every row
/// that has a problem. So, like row rules, you can write as many of them as you like.
///
/// For speed, every rule looks up the cache first and calls a Compute method only on a miss.
/// No lambdas are created in these methods: C# allocates a lambda's closure on method entry, even on a cache hit.
/// </remarks>
public static class TableWideRules
{
    // ---------------- UniqueKey ----------------

    /// <summary>
    /// The key is unique in the table. Errors are reported on the second and later rows.
    /// Pass a tuple for a composite key: x =&gt; (x.CharacterId, x.Level).
    /// (MasterMemory's own Unique takes an expression tree, which cannot contain a tuple literal.)
    /// </summary>
    public static void UniqueKey<T, TKey>(this IValidator<T> v, Func<T, TKey> key, string? name = null,
        [CallerArgumentExpression(nameof(key))] string keyExpr = "")
        where T : class
    {
        var table = TableCache.TableOf(v);
        var cacheKey = TableCache.KeyOf(nameof(UniqueKey), key);
        if (!TableCache.TryGet(table, cacheKey, out HashSet<T> duplicates))
            duplicates = TableCache.Add(table, cacheKey, ComputeDuplicates(table, key));

        var row = RowAccess.Current(v);
        if (duplicates.Contains(row)) v.Fail(Msg.Duplicate(RowAccess.Name(name, keyExpr), key(row)));
    }

    static HashSet<T> ComputeDuplicates<T, TKey>(IReadOnlyList<T> table, Func<T, TKey> key) where T : class
    {
        var seen = new HashSet<TKey>();
        var dup = new HashSet<T>(ReferenceComparer<T>.Instance);
        foreach (var row in table)
            if (!seen.Add(key(row))) dup.Add(row);
        return dup;
    }

    // ---------------- SequenceCoverage ----------------

    /// <summary>
    /// The sequence numbers form a continuous sequence from <paramref name="start"/> with no gaps (one sequence for the whole table).
    /// The error is reported on the first row of the table.
    /// </summary>
    public static void SequenceCoverage<T>(this IValidator<T> v, Func<T, int> sequence, int start = 1, string? name = null,
        [CallerArgumentExpression(nameof(sequence))] string sequenceExpr = "")
        where T : class
    {
        var table = TableCache.TableOf(v);
        var key = TableCache.KeyOf(nameof(SequenceCoverage), sequence, number: start);
        if (!TableCache.TryGet(table, key, out Dictionary<T, string> problems))
            problems = TableCache.Add(table, key,
                ComputeSequence(table, WholeTable<T>.Group, sequence, start, null, RowAccess.Name(name, sequenceExpr)));
        Report(v, problems);
    }

    /// <summary>
    /// In each group, the sequence numbers form a continuous sequence from <paramref name="start"/> with no gaps.
    /// Example: levels 1..N exist for each character. The error is reported on the first row of the group.
    /// </summary>
    /// <example>v.SequenceCoverageInGroup(x =&gt; x.CharacterId, x =&gt; x.Level);</example>
    public static void SequenceCoverageInGroup<T, TGroup>(this IValidator<T> v, Func<T, TGroup> group, Func<T, int> sequence,
        int start = 1, string? name = null,
        [CallerArgumentExpression(nameof(group))] string groupExpr = "",
        [CallerArgumentExpression(nameof(sequence))] string sequenceExpr = "")
        where T : class
        where TGroup : notnull
    {
        var table = TableCache.TableOf(v);
        var key = TableCache.KeyOf(nameof(SequenceCoverageInGroup), group, sequence, number: start);
        if (!TableCache.TryGet(table, key, out Dictionary<T, string> problems))
            problems = TableCache.Add(table, key,
                ComputeSequence(table, group, sequence, start, ColumnName.From(groupExpr), RowAccess.Name(name, sequenceExpr)));
        Report(v, problems);
    }

    static Dictionary<T, string> ComputeSequence<T, TGroup>(IReadOnlyList<T> table, Func<T, TGroup> group, Func<T, int> sequence,
        int start, string? groupName, string seqName)
        where T : class
    {
        var result = new Dictionary<T, string>(ReferenceComparer<T>.Instance);
        foreach (var g in table.GroupBy(group))
        {
            var values = new HashSet<int>(g.Select(sequence));
            var below = values.Where(x => x < start).OrderBy(x => x).ToList();
            var max = values.Count == 0 ? start - 1 : values.Max();
            var missing = Enumerable.Range(start, Math.Max(0, max - start + 1)).Where(i => !values.Contains(i)).ToList();
            if (missing.Count == 0 && below.Count == 0) continue;
            result[g.First()] = Msg.SequenceBroken(groupName, g.Key, seqName, start, missing, below);
        }
        return result;
    }

    // ---------------- PeriodNotOverlapping ----------------

    /// <summary>No two periods overlap in the table. The error is reported on the row that starts later.</summary>
    public static void PeriodNotOverlapping<T>(this IValidator<T> v, PeriodPolicy? policy = null)
        where T : class
    {
        var p = policy ?? PeriodPolicy.Default;
        var table = TableCache.TableOf(v);
        var key = TableCache.KeyOf(nameof(PeriodNotOverlapping), extra: p);
        if (!TableCache.TryGet(table, key, out Dictionary<T, string> problems))
            problems = TableCache.Add(table, key, ComputeOverlaps(table, WholeTable<T>.Group, null, p));
        Report(v, problems);
    }

    /// <summary>
    /// No two periods overlap within the same group. Example: two gachas never run in the same slot at the same time.
    /// The error is reported on the row that starts later.
    /// </summary>
    /// <example>v.PeriodNotOverlappingInGroup(x =&gt; x.SlotId);</example>
    public static void PeriodNotOverlappingInGroup<T, TGroup>(this IValidator<T> v, Func<T, TGroup> group, PeriodPolicy? policy = null,
        [CallerArgumentExpression(nameof(group))] string groupExpr = "")
        where T : class
        where TGroup : notnull
    {
        var p = policy ?? PeriodPolicy.Default;
        var table = TableCache.TableOf(v);
        var key = TableCache.KeyOf(nameof(PeriodNotOverlappingInGroup), group, extra: p);
        if (!TableCache.TryGet(table, key, out Dictionary<T, string> problems))
            problems = TableCache.Add(table, key, ComputeOverlaps(table, group, ColumnName.From(groupExpr), p));
        Report(v, problems);
    }

    static Dictionary<T, string> ComputeOverlaps<T, TGroup>(IReadOnlyList<T> table, Func<T, TGroup> group, string? groupName, PeriodPolicy p)
        where T : class
    {
        var result = new Dictionary<T, string>(ReferenceComparer<T>.Instance);
        foreach (var g in table.GroupBy(group))
        {
            // Sorted by start, comparing each period with the one that ends latest so far finds overlaps in O(n log n).
            var hasLatest = false;
            TimeRange latest = default;
            foreach (var (row, period) in g.Select(x => (Row: x, Period: PeriodOf<T>.Get(x))).OrderBy(x => x.Period.Start))
            {
                if (hasLatest && p.Overlaps(latest, period))
                    result[row] = Msg.Overlap(groupName, g.Key, p.Format(period), p.Format(latest));
                if (!hasLatest || p.EffectiveEnd(period.End) > p.EffectiveEnd(latest.End))
                {
                    latest = period;
                    hasLatest = true;
                }
            }
        }
        return result;
    }

    // ---------------- SumInGroup ----------------

    /// <summary>
    /// The sum in each group equals <paramref name="expected"/>. Example: gacha weights add up to 10000.
    /// The error is reported on the first row of the group.
    /// </summary>
    /// <example>v.SumInGroup(x =&gt; x.GachaId, x =&gt; x.Weight, 10000);</example>
    public static void SumInGroup<T, TGroup>(this IValidator<T> v, Func<T, TGroup> group, Func<T, long> value, long expected,
        [CallerArgumentExpression(nameof(group))] string groupExpr = "",
        [CallerArgumentExpression(nameof(value))] string valueExpr = "")
        where T : class
        where TGroup : notnull
    {
        var table = TableCache.TableOf(v);
        var key = TableCache.KeyOf(nameof(SumInGroup), group, value, number: expected);
        if (!TableCache.TryGet(table, key, out Dictionary<T, string> problems))
            problems = TableCache.Add(table, key,
                ComputeSum(table, group, value, expected, ColumnName.From(groupExpr), ColumnName.From(valueExpr)));
        Report(v, problems);
    }

    static Dictionary<T, string> ComputeSum<T, TGroup>(IReadOnlyList<T> table, Func<T, TGroup> group, Func<T, long> value, long expected,
        string groupName, string valueName)
        where T : class
    {
        var result = new Dictionary<T, string>(ReferenceComparer<T>.Instance);
        foreach (var grp in table.GroupBy(group))
        {
            var sum = grp.Sum(value);
            if (sum != expected) result[grp.First()] = Msg.SumMismatch(groupName, grp.Key, valueName, expected, sum);
        }
        return result;
    }

    // ---------------- StartValueInGroup ----------------

    /// <summary>
    /// In each group, the value on the row with the smallest sequence number (the starting level, for example)
    /// equals <paramref name="expected"/>. Example: the required exp at level 1 is 0 for every character.
    /// The error is reported on that starting row.
    /// Whether the sequence itself is continuous is checked by SequenceCoverageInGroup.
    /// </summary>
    /// <example>v.StartValueInGroup(x =&gt; x.CharacterId, x =&gt; x.Level, x =&gt; x.RequiredExp, 0L);</example>
    public static void StartValueInGroup<T, TGroup, TValue>(this IValidator<T> v, Func<T, TGroup> group, Func<T, int> sequence,
        Func<T, TValue> value, TValue expected,
        [CallerArgumentExpression(nameof(group))] string groupExpr = "",
        [CallerArgumentExpression(nameof(sequence))] string sequenceExpr = "",
        [CallerArgumentExpression(nameof(value))] string valueExpr = "")
        where T : class
        where TGroup : notnull
    {
        var table = TableCache.TableOf(v);
        var key = TableCache.KeyOf(nameof(StartValueInGroup), group, sequence, value, extra: expected);
        if (!TableCache.TryGet(table, key, out Dictionary<T, string> problems))
            problems = TableCache.Add(table, key, ComputeStartValue(table, group, sequence, value, expected,
                ColumnName.From(groupExpr), ColumnName.From(sequenceExpr), ColumnName.From(valueExpr)));
        Report(v, problems);
    }

    static Dictionary<T, string> ComputeStartValue<T, TGroup, TValue>(IReadOnlyList<T> table, Func<T, TGroup> group,
        Func<T, int> sequence, Func<T, TValue> value, TValue expected, string g, string s, string n)
        where T : class
    {
        var result = new Dictionary<T, string>(ReferenceComparer<T>.Instance);
        foreach (var grp in table.GroupBy(group))
        {
            var first = grp.OrderBy(sequence).First();
            var actual = value(first);
            if (!EqualityComparer<TValue>.Default.Equals(actual, expected))
                result[first] = Msg.StartValueMismatch(g, grp.Key, s, sequence(first), n, expected, actual);
        }
        return result;
    }

    // ---------------- IncreasingInGroup ----------------

    /// <summary>
    /// In each group, the value increases in order of the sequence number. Example: required exp or HP grows with level.
    /// With <paramref name="strict"/>: true (default) an equal value is an error; with false only a decrease is.
    /// The error is reported on the row that does not increase.
    /// </summary>
    /// <example>v.IncreasingInGroup(x =&gt; x.CharacterId, x =&gt; x.Level, x =&gt; x.RequiredExp);</example>
    public static void IncreasingInGroup<T, TGroup, TValue>(this IValidator<T> v, Func<T, TGroup> group, Func<T, int> sequence,
        Func<T, TValue> value, bool strict = true,
        [CallerArgumentExpression(nameof(group))] string groupExpr = "",
        [CallerArgumentExpression(nameof(sequence))] string sequenceExpr = "",
        [CallerArgumentExpression(nameof(value))] string valueExpr = "")
        where T : class
        where TGroup : notnull
        where TValue : IComparable<TValue>
    {
        var table = TableCache.TableOf(v);
        var key = TableCache.KeyOf(nameof(IncreasingInGroup), group, sequence, value, number: strict ? 1 : 0);
        if (!TableCache.TryGet(table, key, out Dictionary<T, string> problems))
            problems = TableCache.Add(table, key, ComputeIncreasing(table, group, sequence, value, strict,
                ColumnName.From(groupExpr), ColumnName.From(sequenceExpr), ColumnName.From(valueExpr)));
        Report(v, problems);
    }

    static Dictionary<T, string> ComputeIncreasing<T, TGroup, TValue>(IReadOnlyList<T> table, Func<T, TGroup> group,
        Func<T, int> sequence, Func<T, TValue> value, bool strict, string g, string s, string n)
        where T : class
        where TValue : IComparable<TValue>
    {
        var result = new Dictionary<T, string>(ReferenceComparer<T>.Instance);
        foreach (var grp in table.GroupBy(group))
        {
            T? prev = null;
            foreach (var row in grp.OrderBy(sequence))
            {
                if (prev is not null)
                {
                    var cmp = value(row).CompareTo(value(prev));
                    if (cmp < 0 || (strict && cmp == 0))
                        result[row] = Msg.NotIncreasing(g, grp.Key, n, s, sequence(prev), value(prev), sequence(row), value(row));
                }
                prev = row;
            }
        }
        return result;
    }

    // ---------------- shared ----------------

    /// <summary>Reports an error if the current row is in the "problem row → message" map.</summary>
    static void Report<T>(IValidator<T> v, Dictionary<T, string> problems)
        where T : class
    {
        if (problems.Count == 0) return;
        if (problems.TryGetValue(RowAccess.Current(v), out var message)) v.Fail(message);
    }

    /// <summary>A selector that puts the whole table into one group (one per type).</summary>
    static class WholeTable<T>
    {
        public static readonly Func<T, bool> Group = _ => true;
    }

    /// <summary>
    /// Runs MasterMemory's own table-wide checks (Unique, Sequential, ...) exactly once.
    /// If you write CallOnce() twice yourself, the second one is skipped silently, so always put them in here.
    /// The rules in this package do not use CallOnce and need not go in here.
    /// </summary>
    public static void TableRules<T>(this IValidator<T> v, Action<ValidatableSet<T>> rules)
    {
        if (v.CallOnce()) rules(v.GetTableSet());
    }
}
