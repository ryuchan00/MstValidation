using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using MasterMemory;
using MstValidation.Internal;

namespace MstValidation;

/// <summary>
/// Basic rules that check a single row.
/// The column name is taken from the lambda (x =&gt; x.Name); pass <c>name</c> to override it.
/// Errors are recorded on the row being validated, and messages include the actual value.
/// </summary>
/// <remarks>
/// For speed, every rule takes the current row, checks it in place, and builds the column name and message only on failure.
/// No lambdas are created, so nothing is allocated per row.
/// </remarks>
public static class BasicRules
{
    /// <summary>The string is not null, empty or whitespace only.</summary>
    public static void NotEmpty<T>(this IValidator<T> v, Func<T, string?> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        if (string.IsNullOrWhiteSpace(value)) v.Fail(Msg.Empty(RowAccess.Name(name, selectorExpr)));
    }

    /// <summary>The value is greater than 0 (0 is not allowed).</summary>
    public static void Positive<T, TValue>(this IValidator<T> v, Func<T, TValue> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
        where TValue : struct, IComparable<TValue>
    {
        var value = selector(RowAccess.Current(v));
        if (value.CompareTo(default) <= 0) v.Fail(Msg.Positive(RowAccess.Name(name, selectorExpr), value));
    }

    /// <summary>The value is 0 or greater.</summary>
    public static void NonNegative<T, TValue>(this IValidator<T> v, Func<T, TValue> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
        where TValue : struct, IComparable<TValue>
    {
        var value = selector(RowAccess.Current(v));
        if (value.CompareTo(default) < 0) v.Fail(Msg.NonNegative(RowAccess.Name(name, selectorExpr), value));
    }

    /// <summary>The value is between min and max, inclusive.</summary>
    public static void MinMax<T, TValue>(this IValidator<T> v, Func<T, TValue> selector, TValue min, TValue max, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
        where TValue : IComparable<TValue>
    {
        var value = selector(RowAccess.Current(v));
        if (value.CompareTo(min) < 0 || value.CompareTo(max) > 0)
            v.Fail(Msg.MinMax(RowAccess.Name(name, selectorExpr), min, max, value));
    }

    /// <summary>The value is a multiple of divisor. Example: prices in steps of 10.</summary>
    public static void MultipleOf<T>(this IValidator<T> v, Func<T, long> selector, long divisor, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        if (divisor == 0) throw new ArgumentOutOfRangeException(nameof(divisor), "divisor must not be 0");
        var value = selector(RowAccess.Current(v));
        if (value % divisor != 0) v.Fail(Msg.MultipleOf(RowAccess.Name(name, selectorExpr), divisor, value));
    }

    /// <summary>The value is a per-myriad (basis point) value in 0..10000. Example: 3% → 300.</summary>
    public static void PerMyriad<T>(this IValidator<T> v, Func<T, long> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        if (value is < 0 or > 10000) v.Fail(Msg.PerMyriad(RowAccess.Name(name, selectorExpr), value));
    }

    /// <summary>The value is finite (not NaN or infinity). float columns can be passed as they are.</summary>
    public static void Finite<T>(this IValidator<T> v, Func<T, double> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        if (!IsFinite(value)) v.Fail(Msg.Finite(RowAccess.Name(name, selectorExpr), value));
    }

    /// <summary>The value is finite and greater than 0 (rejects 0, negatives, NaN and infinity). Example: multipliers, speeds.</summary>
    public static void PositiveFinite<T>(this IValidator<T> v, Func<T, double> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        if (!(IsFinite(value) && value > 0)) v.Fail(Msg.PositiveFinite(RowAccess.Name(name, selectorExpr), value));
    }

    static bool IsFinite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);

    /// <summary>The value is a defined member of the enum (rejects values such as (Rarity)99).</summary>
    public static void IsDefinedEnum<T, TEnum>(this IValidator<T> v, Func<T, TEnum> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
        where TEnum : struct, Enum
    {
        var value = selector(RowAccess.Current(v));
        if (!EnumValues<TEnum>.Defined.Contains(value))
            v.Fail(Msg.EnumUndefined(RowAccess.Name(name, selectorExpr), typeof(TEnum).Name, Convert.ToInt64(value)));
    }

    // Enum.IsDefined boxes and uses reflection, so the defined values are collected once per enum type.
    static class EnumValues<TEnum> where TEnum : struct, Enum
    {
        public static readonly HashSet<TEnum> Defined = new((TEnum[])Enum.GetValues(typeof(TEnum)));
    }

    /// <summary>
    /// The string has at most max characters (fits its UI label).
    /// Surrogate pairs such as emoji count as one character.
    /// </summary>
    public static void MaxLength<T>(this IValidator<T> v, Func<T, string?> selector, int max, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        // If the UTF-16 length is within max, the character count is too, so skip counting.
        if (value is null || value.Length <= max) return;
        var length = new StringInfo(value).LengthInTextElements;
        if (length > max) v.Fail(Msg.MaxLength(RowAccess.Name(name, selectorExpr), max, length, value));
    }

    /// <summary>
    /// The string matches the date-time format (for string columns).
    /// DateTime columns are already converted before IValidator sees them, so this check is meaningless for them.
    /// </summary>
    public static void IsDateTimeFormat<T>(this IValidator<T> v, Func<T, string?> selector, string format, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        if (!DateTime.TryParseExact(value, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            v.Fail(Msg.DateTimeFormat(RowAccess.Name(name, selectorExpr), format, value));
    }

    static readonly HashSet<string> BoolTexts = new(StringComparer.OrdinalIgnoreCase) { "true", "false", "0", "1" };

    /// <summary>The string is true, false, 0 or 1 (case and surrounding spaces are ignored; for string columns).</summary>
    public static void IsBoolText<T>(this IValidator<T> v, Func<T, string?> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        if (value is null || !BoolTexts.Contains(value.Trim()))
            v.Fail(Msg.BoolText(RowAccess.Name(name, selectorExpr), value));
    }

    static readonly string[] DefaultSchemes = { "http", "https" };

    /// <summary>
    /// The string is an absolute URL. Without <paramref name="schemes"/>, http and https are allowed.
    /// With <paramref name="allowEmpty"/>: true, an empty value (no URL) is allowed.
    /// </summary>
    public static void Url<T>(this IValidator<T> v, Func<T, string?> selector, string[]? schemes = null, bool allowEmpty = false,
        string? name = null, [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var value = selector(RowAccess.Current(v));
        var allowed = SetCache.Of(schemes ?? DefaultSchemes);
        var ok = string.IsNullOrEmpty(value)
            ? allowEmpty
            : Uri.TryCreate(value, UriKind.Absolute, out var uri)
              && allowed.Contains(uri.Scheme)
              && !string.IsNullOrEmpty(uri.Host)
              && value!.Trim() == value;   // no leading or trailing spaces
        if (!ok) v.Fail(Msg.Url(RowAccess.Name(name, selectorExpr), allowed, value));
    }
}
