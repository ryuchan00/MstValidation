using System;
using System.Collections.Generic;
using System.Linq;

namespace MstValidation;

/// <summary>Language of validation error messages.</summary>
public enum MessageLanguage
{
    /// <summary>English (default).</summary>
    English,

    /// <summary>Japanese.</summary>
    Japanese,
}

/// <summary>Settings for validation error messages.</summary>
public static class ValidationMessages
{
    /// <summary>
    /// Language of error messages. Set it once at startup, before validation.
    /// <code>ValidationMessages.Language = MessageLanguage.Japanese;</code>
    /// </summary>
    public static MessageLanguage Language { get; set; } = MessageLanguage.English;
}

/// <summary>All error messages, in one place. Messages are built only when a check fails.</summary>
internal static class Msg
{
    static bool Ja => ValidationMessages.Language == MessageLanguage.Japanese;

    public static string NameNotSpecified => Ja ? "(name 未指定)" : "(name not specified)";
    public static string OpenEnd => Ja ? "無期限" : "open-ended";

    // ---- basic ----
    public static string Empty(string c) => Ja ? $"{c} が空" : $"{c} is empty";
    public static string Positive(string c, object? v) => Ja ? $"{c} は 0 より大きい値 (値: {v})" : $"{c} must be greater than 0 (value: {v})";
    public static string NonNegative(string c, object? v) => Ja ? $"{c} は 0 以上 (値: {v})" : $"{c} must be 0 or greater (value: {v})";
    public static string MinMax(string c, object? min, object? max, object? v)
        => Ja ? $"{c} は {min}..{max} (値: {v})" : $"{c} must be in {min}..{max} (value: {v})";
    public static string MultipleOf(string c, long d, long v)
        => Ja ? $"{c} は {d} の倍数 (値: {v})" : $"{c} must be a multiple of {d} (value: {v})";
    public static string PerMyriad(string c, long v)
        => Ja ? $"{c} は万分率 0..10000 (値: {v})" : $"{c} must be a per-myriad value in 0..10000 (value: {v})";
    public static string Finite(string c, double v) => Ja ? $"{c} は有限の値 (値: {v})" : $"{c} must be a finite number (value: {v})";
    public static string PositiveFinite(string c, double v)
        => Ja ? $"{c} は 0 より大きい有限の値 (値: {v})" : $"{c} must be a finite number greater than 0 (value: {v})";
    public static string EnumUndefined(string c, string e, long v)
        => Ja ? $"{c} が {e} に未定義 (値: {v})" : $"{c} is not defined in {e} (value: {v})";
    public static string MaxLength(string c, int max, int len)
        => Ja ? $"{c} は {max} 文字以内 (文字数: {len})" : $"{c} must be at most {max} characters (length: {len})";
    public static string DateTimeFormat(string c, string f, string? v)
        => Ja ? $"{c} が書式 {f} ではない (値: '{v}')" : $"{c} does not match the format {f} (value: '{v}')";
    public static string BoolText(string c, string? v)
        => Ja ? $"{c} は true/false/0/1 のみ (値: '{v}')" : $"{c} must be one of true/false/0/1 (value: '{v}')";
    public static string Url(string c, IEnumerable<string> schemes, string? v)
        => Ja ? $"{c} が URL ({string.Join("/", schemes)}) ではない (値: '{v}')"
              : $"{c} is not a valid URL ({string.Join("/", schemes)}) (value: '{v}')";

    // ---- text tags ----
    public static string InvalidTags(string c, string problem) => Ja ? $"{c} のタグが不正: {problem}" : $"{c} has invalid tags: {problem}";
    public static string TagNotAllowed(string tag) => Ja ? $"許可されていないタグ {tag}" : $"tag {tag} is not allowed";
    public static string TagNotOpened(string tag) => Ja ? $"開いていないタグを閉じている </{tag}>" : $"</{tag}> closes a tag that is not open";
    public static string TagMismatch(string open, string close) => Ja ? $"<{open}> を </{close}> で閉じている" : $"<{open}> is closed by </{close}>";
    public static string TagNotClosed(IEnumerable<string> tags)
        => Ja ? $"閉じていないタグ {string.Join(", ", tags.Select(t => $"<{t}>"))}"
              : $"unclosed tag {string.Join(", ", tags.Select(t => $"<{t}>"))}";
    public static string RichTextTag(string c, string tag)
        => Ja ? $"{c} にリッチテキストのタグ {tag} が入っている" : $"{c} contains the rich text tag {tag}";

    // ---- reference ----
    public static string ReferenceMissing(string c, object? key, string refTable)
        => Ja ? $"{c}={key} の参照先 {refTable} が存在しない" : $"{c}={key}: the referenced {refTable} does not exist";

    // ---- period ----
    public static string PeriodInvalid(string p) => Ja ? $"期間 {p} の開始が終了以降" : $"period {p}: the start is not before the end";
    public static string NoEndTime(DateTime end, IEnumerable<DateTime> openEnds)
    {
        var values = string.Join(", ", openEnds.Select(d => d.ToString("yyyy/MM/dd HH:mm:ss")));
        return Ja
            ? $"終了 {end:yyyy/MM/dd HH:mm:ss} は無期限の表し方になっていない (無期限は null か {values})"
            : $"the end {end:yyyy/MM/dd HH:mm:ss} does not use the open-end value (open-ended is null or {values})";
    }
    public static string PeriodNotWithin(string p, string refTable, object key, string refPeriod)
        => Ja ? $"期間 {p} が {refTable}({key}) の期間 {refPeriod} に収まっていない"
              : $"period {p} is not within the period {refPeriod} of {refTable}({key})";
    public static string StartNotBeforeEnd(DateTime start, string refTable, object key, string refPeriod)
        => Ja ? $"開始 {start:yyyy/MM/dd HH:mm} が {refTable}({key}) の終了 {refPeriod} 以降"
              : $"the start {start:yyyy/MM/dd HH:mm} is not before the end of {refTable}({key}) {refPeriod}";
    public static string Overlap(string? group, object? groupKey, string p, string other)
        => Ja ? $"{(group is null ? "" : $"{group}={groupKey} の中で")}期間 {p} が 期間 {other} と重なる"
              : $"{(group is null ? "" : $"in {group}={groupKey}, ")}period {p} overlaps period {other}";

    // ---- table-wide ----
    public static string Duplicate(string c, object? key) => Ja ? $"{c}={key} が重複" : $"{c}={key} is duplicated";
    public static string SequenceBroken(string? group, object? groupKey, string seq, int start, IList<int> missing, IList<int> below)
    {
        var detail = new List<string>();
        if (missing.Count > 0) detail.Add(Ja ? $"抜け: {Summarize(missing)}" : $"missing: {Summarize(missing)}");
        if (below.Count > 0) detail.Add(Ja ? $"{start} 未満: {Summarize(below)}" : $"below {start}: {Summarize(below)}");
        var where = group is null ? "" : Ja ? $"{group}={groupKey} の " : $"{group}={groupKey}: ";
        return Ja
            ? $"{where}{seq} が {start} からの連番になっていない ({string.Join(", ", detail)})"
            : $"{where}{seq} is not a continuous sequence from {start} ({string.Join(", ", detail)})";
    }
    public static string SumMismatch(string group, object? groupKey, string value, long expected, long sum)
        => Ja ? $"{group}={groupKey} の {value} の合計が {expected} ではない (合計: {sum})"
              : $"{group}={groupKey}: the sum of {value} is not {expected} (sum: {sum})";
    public static string StartValueMismatch(string group, object? groupKey, string seq, int first, string value, object? expected, object? actual)
        => Ja ? $"{group}={groupKey} の {seq}={first} の {value} が {expected} ではない (値: {actual})"
              : $"{group}={groupKey}: {value} at {seq}={first} is not {expected} (value: {actual})";
    public static string NotIncreasing(string group, object? groupKey, string value, string seq, int prevSeq, object? prev, int curSeq, object? cur)
        => Ja ? $"{group}={groupKey} の {value} が {seq} の順に増えていない ({seq}={prevSeq}: {prev} → {seq}={curSeq}: {cur})"
              : $"{group}={groupKey}: {value} does not increase in order of {seq} ({seq}={prevSeq}: {prev} → {seq}={curSeq}: {cur})";

    /// <summary>[3, 4, 5, 9] → "3..5, 9". Shows only the first 10 ranges.</summary>
    static string Summarize(IList<int> sorted)
    {
        var parts = new List<string>();
        for (var i = 0; i < sorted.Count;)
        {
            var j = i;
            while (j + 1 < sorted.Count && sorted[j + 1] == sorted[j] + 1) j++;
            parts.Add(i == j ? $"{sorted[i]}" : $"{sorted[i]}..{sorted[j]}");
            i = j + 1;
        }
        if (parts.Count <= 10) return string.Join(", ", parts);
        var rest = parts.Count - 10;
        return string.Join(", ", parts.Take(10)) + (Ja ? $" ほか {rest} 件" : $" and {rest} more");
    }
}
