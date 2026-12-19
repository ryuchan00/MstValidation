using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MasterMemory;
using MstValidation.Internal;

namespace MstValidation;

/// <summary>
/// Rules that look at other tables.
/// </summary>
/// <remarks>
/// Referenced tables are never scanned per row. A "key → row" index (Dictionary) of the referenced table is built
/// once per validation for each (referenced table, key column), and every row looks it up in O(1).
/// The index is shared across rules and tables: if MstGacha's Reference and PeriodWithinReference and MstGachaLot's
/// Reference all use (MstEvent e) =&gt; e.Id, MstEvent is scanned once.
/// </remarks>
public static class ReferenceRules
{
    /// <summary>
    /// The "key → row" index of a referenced table, for writing your own rules.
    /// If keys are duplicated in the referenced table, the first row wins (check duplicates with UniqueKey on that table).
    /// </summary>
    /// <example>
    /// var events = v.GetReferenceIndex((MstEvent e) =&gt; e.Id);
    /// if (events.TryGetValue(row.EventId, out var ev)) { ... }
    /// </example>
    public static IReadOnlyDictionary<TKey, TRef> GetReferenceIndex<T, TRef, TKey>(this IValidator<T> v, Func<TRef, TKey> key,
        [CallerArgumentExpression(nameof(key))] string keyExpr = "")
        where TKey : notnull
        => Index(v, key, keyExpr);

    /// <summary>
    /// The referenced row exists.
    /// With <paramref name="optional"/>: true, 0, null and "" mean "no reference" and are not checked.
    /// </summary>
    /// <example>v.Reference(x =&gt; x.EventId, (MstEvent e) =&gt; e.Id);</example>
    public static void Reference<T, TRef, TKey>(this IValidator<T> v, Func<T, TKey> foreignKey, Func<TRef, TKey> referenceKey,
        bool optional = false, string? name = null,
        [CallerArgumentExpression(nameof(foreignKey))] string foreignKeyExpr = "",
        [CallerArgumentExpression(nameof(referenceKey))] string referenceKeyExpr = "")
        where TKey : notnull
    {
        var index = Index(v, referenceKey, referenceKeyExpr);
        var k = foreignKey(RowAccess.Current(v));
        if (optional && IsNone(k)) return;
        if (k is null || !index.ContainsKey(k))
            v.Fail(Msg.ReferenceMissing(RowAccess.Name(name, foreignKeyExpr), k, typeof(TRef).Name));
    }

    /// <summary>Finds the referenced row. Returns false when there is no reference or the row is missing.</summary>
    internal static bool TryGetReference<T, TRef, TKey>(IValidator<T> v, T row, Func<T, TKey> foreignKey,
        Func<TRef, TKey> referenceKey, string referenceKeyExpr, out TKey key, out TRef reference)
        where TKey : notnull
    {
        key = foreignKey(row);
        reference = default!;
        if (IsNone(key)) return false;
        return Index(v, referenceKey, referenceKeyExpr).TryGetValue(key, out reference!);
    }

    /// <summary>
    /// Gets (or builds) the index. The cache key is (referenced table instance, key type, key column).
    /// The referenced table instance (TableData) is the same whichever table references it, and is new
    /// when the database is rebuilt (verified with MasterMemory 4.0.0).
    /// </summary>
    static Dictionary<TKey, TRef> Index<T, TRef, TKey>(IValidator<T> v, Func<TRef, TKey> key, string keyExpr)
        where TKey : notnull
    {
        var table = TableCache.ReferenceTableOf<T, TRef>(v);

        // The key column comes from the lambda text: e => e.Id and (MstEvent e) => e.Id both become "Id" and share an index.
        // When the text is unavailable (C# 9 and older), one index is built per lambda (correct, but not shared).
        var cacheKey = string.IsNullOrWhiteSpace(keyExpr)
            ? TableCache.KeyOf("index", key)
            : new CacheKey("index", typeof(TKey), null, null, ColumnName.From(keyExpr));

        if (TableCache.TryGet(table, cacheKey, out Dictionary<TKey, TRef> index)) return index;

        index = new Dictionary<TKey, TRef>(table.Count);
        foreach (var row in table)
        {
            var k = key(row);
            if (!index.ContainsKey(k)) index.Add(k, row);
        }
        return TableCache.Add(table, cacheKey, index);
    }

    internal static bool IsNone<TKey>(TKey key)
        => key is null
           || (key is string s && s.Length == 0)
           || EqualityComparer<TKey>.Default.Equals(key, default!);
}
