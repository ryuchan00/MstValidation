using System;
using MasterMemory;

namespace MstValidation.Internal;

internal static class RowAccess
{
    /// <summary>
    /// Returns the row being validated.
    /// IValidator has no API for the current row, but the predicate of Validate(Func) receives it, so we capture it there.
    /// The predicate is one static delegate per type, so this allocates nothing per row.
    /// </summary>
    public static T Current<T>(IValidator<T> v)
    {
        v.Validate(Capture<T>.Predicate, "");
        var row = Capture<T>.Value;
        Capture<T>.Value = default!;   // do not keep the row alive
        return row;
    }

    static class Capture<T>
    {
        [ThreadStatic] public static T Value = default!;
        public static readonly Func<T, bool> Predicate = x => { Value = x; return true; };
    }

    /// <summary>Column name: name if given, otherwise taken from the lambda expression. Call it only when a check fails.</summary>
    public static string Name(string? name, string selectorExpr) => name ?? ColumnName.From(selectorExpr);
}
