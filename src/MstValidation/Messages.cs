using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace MstValidation;

/// <summary>Language of the built-in validation error messages.</summary>
public enum MessageLanguage
{
    /// <summary>English (default).</summary>
    English,

    /// <summary>Japanese.</summary>
    Japanese,
}

/// <summary>
/// Identifies each error message, so that a project can replace it with its own wording.
/// The placeholders each message offers are listed on its member and by <see cref="ValidationMessages.PlaceholdersOf"/>.
/// The numbers never change, so they can be used as error codes.
/// </summary>
public enum MessageId
{
    /// <summary>{column}</summary>
    Empty = 0,
    /// <summary>{column} {value}</summary>
    Positive = 1,
    /// <summary>{column} {value}</summary>
    NonNegative = 2,
    /// <summary>{column} {min} {max} {value}</summary>
    MinMax = 3,
    /// <summary>{column} {divisor} {value}</summary>
    MultipleOf = 4,
    /// <summary>{column} {value}</summary>
    PerMyriad = 5,
    /// <summary>{column} {value}</summary>
    Finite = 6,
    /// <summary>{column} {value}</summary>
    PositiveFinite = 7,
    /// <summary>{column} {enum} {value}</summary>
    EnumUndefined = 8,
    /// <summary>{column} {max} {length} {value}</summary>
    MaxLength = 9,
    /// <summary>{column} {format} {value}</summary>
    DateTimeFormat = 10,
    /// <summary>{column} {value}</summary>
    BoolText = 11,
    /// <summary>{column} {schemes} {value}</summary>
    Url = 12,
    /// <summary>{column} {problem} {value}. {problem} is one of TagNotAllowed, TagNotOpened, TagMismatch, TagNotClosed.</summary>
    InvalidTags = 13,
    /// <summary>{tag}</summary>
    TagNotAllowed = 14,
    /// <summary>{tag}</summary>
    TagNotOpened = 15,
    /// <summary>{open} {close}</summary>
    TagMismatch = 16,
    /// <summary>{tags}</summary>
    TagNotClosed = 17,
    /// <summary>{column} {tag} {value}</summary>
    RichTextTag = 18,
    /// <summary>{column} {key} {table}</summary>
    ReferenceMissing = 19,
    /// <summary>{period} {start} {end}</summary>
    PeriodInvalid = 20,
    /// <summary>{end} {openEnds}</summary>
    NoEndTime = 21,
    /// <summary>{period} {table} {key} {referencePeriod}</summary>
    PeriodNotWithin = 22,
    /// <summary>{start} {table} {key} {referencePeriod}</summary>
    StartNotBeforeEnd = 23,
    /// <summary>{period} {other}. Within a group: {group} {groupKey} too (see OverlapInGroup).</summary>
    Overlap = 24,
    /// <summary>{group} {groupKey} {period} {other}</summary>
    OverlapInGroup = 25,
    /// <summary>{column} {key}</summary>
    Duplicate = 26,
    /// <summary>{sequence} {start} {missing} {below}. {missing} and {below} are empty when there are none.</summary>
    SequenceBroken = 27,
    /// <summary>{group} {groupKey} {sequence} {start} {missing} {below}</summary>
    SequenceBrokenInGroup = 28,
    /// <summary>{group} {groupKey} {column} {expected} {sum}</summary>
    SumMismatch = 29,
    /// <summary>{group} {groupKey} {sequence} {first} {column} {expected} {value}</summary>
    StartValueMismatch = 30,
    /// <summary>{group} {groupKey} {column} {sequence} {previousSequence} {previous} {currentSequence} {current}</summary>
    NotIncreasing = 31,
}

/// <summary>
/// Settings for validation error messages. Set them once at startup, before validation.
/// </summary>
/// <example>
/// // pick the built-in language
/// ValidationMessages.Language = MessageLanguage.Japanese;
///
/// // or replace individual messages to match your project's conventions
/// ValidationMessages.SetTemplate(MessageId.MinMax, "[{column}] は {min}〜{max} で入力してください (現在値: {value})");
///
/// // or take full control (return null to fall back to the template or the built-in message)
/// ValidationMessages.Formatter = (id, args) => $"E-{(int)id:000} {string.Join(", ", args.Select(a => $"{a.Key}={a.Value}"))}";
/// </example>
public static class ValidationMessages
{
    /// <summary>Language of the built-in messages. Default: English.</summary>
    public static MessageLanguage Language { get; set; } = MessageLanguage.English;

    /// <summary>
    /// Builds every message when set. Gets the message ID and its named values (see <see cref="PlaceholdersOf"/>).
    /// Return null to fall back to a template set with <see cref="SetTemplate"/>, or to the built-in message.
    /// </summary>
    public static Func<MessageId, IReadOnlyDictionary<string, object?>, string?>? Formatter { get; set; }

    static readonly Dictionary<MessageId, string> _templates = new();

    /// <summary>
    /// Replaces one message with a template. Write values as {name}; write {{ and }} for literal braces.
    /// Throws <see cref="ArgumentException"/> when the template uses a name the message does not offer.
    /// </summary>
    public static void SetTemplate(MessageId id, string template)
    {
        if (template is null) throw new ArgumentNullException(nameof(template));
        var known = PlaceholdersOf(id);
        foreach (var name in Template.Names(template))
        {
            if (!known.Contains(name))
                throw new ArgumentException(
                    $"{id} has no placeholder {{{name}}}. Available: {string.Join(" ", known.Select(n => $"{{{n}}}"))}", nameof(template));
        }
        lock (_templates) _templates[id] = template;
    }

    /// <summary>Replaces several messages at once (e.g. loaded from a file). See <see cref="SetTemplate"/>.</summary>
    public static void SetTemplates(IEnumerable<KeyValuePair<MessageId, string>> templates)
    {
        foreach (var t in templates) SetTemplate(t.Key, t.Value);
    }

    /// <summary>Goes back to the built-in message for <paramref name="id"/>.</summary>
    public static void RemoveTemplate(MessageId id)
    {
        lock (_templates) _templates.Remove(id);
    }

    /// <summary>Removes every template and the formatter, and sets the language back to English.</summary>
    public static void Reset()
    {
        lock (_templates) _templates.Clear();
        Formatter = null;
        Language = MessageLanguage.English;
    }

    /// <summary>The placeholder names that the message <paramref name="id"/> offers.</summary>
    public static IReadOnlyList<string> PlaceholdersOf(MessageId id) => Placeholders.Of(id);

    internal static bool IsCustomized => Formatter is not null || _templates.Count > 0;

    internal static string? Custom(MessageId id, IReadOnlyDictionary<string, object?> args)
    {
        var formatted = Formatter?.Invoke(id, args);
        if (formatted is not null) return formatted;
        string? template;
        lock (_templates) _templates.TryGetValue(id, out template);
        return template is null ? null : Template.Fill(template, args);
    }
}

/// <summary>The placeholder names of each message, in one place.</summary>
internal static class Placeholders
{
    static readonly Dictionary<MessageId, string[]> _names = new()
    {
        [MessageId.Empty] = new[] { "column" },
        [MessageId.Positive] = new[] { "column", "value" },
        [MessageId.NonNegative] = new[] { "column", "value" },
        [MessageId.MinMax] = new[] { "column", "min", "max", "value" },
        [MessageId.MultipleOf] = new[] { "column", "divisor", "value" },
        [MessageId.PerMyriad] = new[] { "column", "value" },
        [MessageId.Finite] = new[] { "column", "value" },
        [MessageId.PositiveFinite] = new[] { "column", "value" },
        [MessageId.EnumUndefined] = new[] { "column", "enum", "value" },
        [MessageId.MaxLength] = new[] { "column", "max", "length", "value" },
        [MessageId.DateTimeFormat] = new[] { "column", "format", "value" },
        [MessageId.BoolText] = new[] { "column", "value" },
        [MessageId.Url] = new[] { "column", "schemes", "value" },
        [MessageId.InvalidTags] = new[] { "column", "problem", "value" },
        [MessageId.TagNotAllowed] = new[] { "tag" },
        [MessageId.TagNotOpened] = new[] { "tag" },
        [MessageId.TagMismatch] = new[] { "open", "close" },
        [MessageId.TagNotClosed] = new[] { "tags" },
        [MessageId.RichTextTag] = new[] { "column", "tag", "value" },
        [MessageId.ReferenceMissing] = new[] { "column", "key", "table" },
        [MessageId.PeriodInvalid] = new[] { "period", "start", "end" },
        [MessageId.NoEndTime] = new[] { "end", "openEnds" },
        [MessageId.PeriodNotWithin] = new[] { "period", "table", "key", "referencePeriod" },
        [MessageId.StartNotBeforeEnd] = new[] { "start", "table", "key", "referencePeriod" },
        [MessageId.Overlap] = new[] { "period", "other" },
        [MessageId.OverlapInGroup] = new[] { "group", "groupKey", "period", "other" },
        [MessageId.Duplicate] = new[] { "column", "key" },
        [MessageId.SequenceBroken] = new[] { "sequence", "start", "missing", "below" },
        [MessageId.SequenceBrokenInGroup] = new[] { "group", "groupKey", "sequence", "start", "missing", "below" },
        [MessageId.SumMismatch] = new[] { "group", "groupKey", "column", "expected", "sum" },
        [MessageId.StartValueMismatch] = new[] { "group", "groupKey", "sequence", "first", "column", "expected", "value" },
        [MessageId.NotIncreasing] = new[] { "group", "groupKey", "column", "sequence", "previousSequence", "previous", "currentSequence", "current" },
    };

    public static IReadOnlyList<string> Of(MessageId id) => _names[id];
}

/// <summary>Fills "{name}" placeholders. "{{" and "}}" are literal braces.</summary>
internal static class Template
{
    public static IEnumerable<string> Names(string template)
    {
        for (var i = 0; i < template.Length; i++)
        {
            if (template[i] != '{') continue;
            if (i + 1 < template.Length && template[i + 1] == '{') { i++; continue; }
            var end = template.IndexOf('}', i + 1);
            if (end < 0) throw new ArgumentException($"'{{' at {i} is not closed. Write {{{{ for a literal brace.", nameof(template));
            yield return template.Substring(i + 1, end - i - 1);
            i = end;
        }
    }

    public static string Fill(string template, IReadOnlyDictionary<string, object?> args)
    {
        var sb = new StringBuilder(template.Length + 32);
        for (var i = 0; i < template.Length; i++)
        {
            var ch = template[i];
            if (ch == '{' && i + 1 < template.Length && template[i + 1] == '{') { sb.Append('{'); i++; continue; }
            if (ch == '}' && i + 1 < template.Length && template[i + 1] == '}') { sb.Append('}'); i++; continue; }
            if (ch == '{')
            {
                var end = template.IndexOf('}', i + 1);
                var name = template.Substring(i + 1, end - i - 1);
                sb.Append(args.TryGetValue(name, out var value) ? Format(value) : "{" + name + "}");
                i = end;
                continue;
            }
            sb.Append(ch);
        }
        return sb.ToString();
    }

    static string Format(object? value) => value switch
    {
        null => "",
        DateTime d => d.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };
}

/// <summary>
/// All error messages, in one place. Messages are built only when a check fails.
/// Each method returns the custom message when one is set, otherwise the built-in one.
/// </summary>
internal static class Msg
{
    static bool Ja => ValidationMessages.Language == MessageLanguage.Japanese;

    // Arguments are passed as (name, value) pairs in the order of Placeholders; built only when customized.
    static string Make(MessageId id, Func<string> builtIn, params object?[] values)
    {
        if (!ValidationMessages.IsCustomized) return builtIn();
        var names = Placeholders.Of(id);
        var args = new Dictionary<string, object?>(names.Count);
        for (var i = 0; i < names.Count; i++) args[names[i]] = i < values.Length ? values[i] : null;
        return ValidationMessages.Custom(id, args) ?? builtIn();
    }

    public static string NameNotSpecified => Ja ? "(name 未指定)" : "(name not specified)";
    public static string OpenEnd => Ja ? "無期限" : "open-ended";

    // ---- basic ----
    public static string Empty(string c)
        => Make(MessageId.Empty, () => Ja ? $"{c} が空" : $"{c} is empty", c);
    public static string Positive(string c, object? v)
        => Make(MessageId.Positive, () => Ja ? $"{c} は 0 より大きい値 (値: {v})" : $"{c} must be greater than 0 (value: {v})", c, v);
    public static string NonNegative(string c, object? v)
        => Make(MessageId.NonNegative, () => Ja ? $"{c} は 0 以上 (値: {v})" : $"{c} must be 0 or greater (value: {v})", c, v);
    public static string MinMax(string c, object? min, object? max, object? v)
        => Make(MessageId.MinMax, () => Ja ? $"{c} は {min}..{max} (値: {v})" : $"{c} must be in {min}..{max} (value: {v})", c, min, max, v);
    public static string MultipleOf(string c, long d, long v)
        => Make(MessageId.MultipleOf, () => Ja ? $"{c} は {d} の倍数 (値: {v})" : $"{c} must be a multiple of {d} (value: {v})", c, d, v);
    public static string PerMyriad(string c, long v)
        => Make(MessageId.PerMyriad, () => Ja ? $"{c} は万分率 0..10000 (値: {v})" : $"{c} must be a per-myriad value in 0..10000 (value: {v})", c, v);
    public static string Finite(string c, double v)
        => Make(MessageId.Finite, () => Ja ? $"{c} は有限の値 (値: {v})" : $"{c} must be a finite number (value: {v})", c, v);
    public static string PositiveFinite(string c, double v)
        => Make(MessageId.PositiveFinite, () => Ja ? $"{c} は 0 より大きい有限の値 (値: {v})" : $"{c} must be a finite number greater than 0 (value: {v})", c, v);
    public static string EnumUndefined(string c, string e, long v)
        => Make(MessageId.EnumUndefined, () => Ja ? $"{c} が {e} に未定義 (値: {v})" : $"{c} is not defined in {e} (value: {v})", c, e, v);
    public static string MaxLength(string c, int max, int len, string? v)
        => Make(MessageId.MaxLength, () => Ja ? $"{c} は {max} 文字以内 (文字数: {len})" : $"{c} must be at most {max} characters (length: {len})", c, max, len, v);
    public static string DateTimeFormat(string c, string f, string? v)
        => Make(MessageId.DateTimeFormat, () => Ja ? $"{c} が書式 {f} ではない (値: '{v}')" : $"{c} does not match the format {f} (value: '{v}')", c, f, v);
    public static string BoolText(string c, string? v)
        => Make(MessageId.BoolText, () => Ja ? $"{c} は true/false/0/1 のみ (値: '{v}')" : $"{c} must be one of true/false/0/1 (value: '{v}')", c, v);
    public static string Url(string c, IEnumerable<string> schemes, string? v)
    {
        var s = string.Join("/", schemes);
        return Make(MessageId.Url, () => Ja ? $"{c} が URL ({s}) ではない (値: '{v}')" : $"{c} is not a valid URL ({s}) (value: '{v}')", c, s, v);
    }

    // ---- text tags ----
    public static string InvalidTags(string c, string problem, string? v)
        => Make(MessageId.InvalidTags, () => Ja ? $"{c} のタグが不正: {problem}" : $"{c} has invalid tags: {problem}", c, problem, v);
    public static string TagNotAllowed(string tag)
        => Make(MessageId.TagNotAllowed, () => Ja ? $"許可されていないタグ {tag}" : $"tag {tag} is not allowed", tag);
    public static string TagNotOpened(string tag)
        => Make(MessageId.TagNotOpened, () => Ja ? $"開いていないタグを閉じている </{tag}>" : $"</{tag}> closes a tag that is not open", tag);
    public static string TagMismatch(string open, string close)
        => Make(MessageId.TagMismatch, () => Ja ? $"<{open}> を </{close}> で閉じている" : $"<{open}> is closed by </{close}>", open, close);
    public static string TagNotClosed(IEnumerable<string> tags)
    {
        var t = string.Join(", ", tags.Select(x => $"<{x}>"));
        return Make(MessageId.TagNotClosed, () => Ja ? $"閉じていないタグ {t}" : $"unclosed tag {t}", t);
    }
    public static string RichTextTag(string c, string tag, string? v)
        => Make(MessageId.RichTextTag, () => Ja ? $"{c} にリッチテキストのタグ {tag} が入っている" : $"{c} contains the rich text tag {tag}", c, tag, v);

    // ---- reference ----
    public static string ReferenceMissing(string c, object? key, string refTable)
        => Make(MessageId.ReferenceMissing, () => Ja ? $"{c}={key} の参照先 {refTable} が存在しない" : $"{c}={key}: the referenced {refTable} does not exist", c, key, refTable);

    // ---- period ----
    public static string PeriodInvalid(string p, DateTime start, DateTime? end)
        => Make(MessageId.PeriodInvalid, () => Ja ? $"期間 {p} の開始が終了以降" : $"period {p}: the start is not before the end", p, start, end);
    public static string NoEndTime(DateTime end, IEnumerable<DateTime> openEnds)
    {
        var values = string.Join(", ", openEnds.Select(d => d.ToString("yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture)));
        return Make(MessageId.NoEndTime, () => Ja
            ? $"終了 {end:yyyy/MM/dd HH:mm:ss} は無期限の表し方になっていない (無期限は null か {values})"
            : $"the end {end:yyyy/MM/dd HH:mm:ss} does not use the open-end value (open-ended is null or {values})", end, values);
    }
    public static string PeriodNotWithin(string p, string refTable, object key, string refPeriod)
        => Make(MessageId.PeriodNotWithin, () => Ja
            ? $"期間 {p} が {refTable}({key}) の期間 {refPeriod} に収まっていない"
            : $"period {p} is not within the period {refPeriod} of {refTable}({key})", p, refTable, key, refPeriod);
    public static string StartNotBeforeEnd(DateTime start, string refTable, object key, string refPeriod)
        => Make(MessageId.StartNotBeforeEnd, () => Ja
            ? $"開始 {start:yyyy/MM/dd HH:mm} が {refTable}({key}) の終了 {refPeriod} 以降"
            : $"the start {start:yyyy/MM/dd HH:mm} is not before the end of {refTable}({key}) {refPeriod}", start, refTable, key, refPeriod);
    public static string Overlap(string? group, object? groupKey, string p, string other)
        => group is null
            ? Make(MessageId.Overlap, () => Ja ? $"期間 {p} が 期間 {other} と重なる" : $"period {p} overlaps period {other}", p, other)
            : Make(MessageId.OverlapInGroup, () => Ja
                ? $"{group}={groupKey} の中で期間 {p} が 期間 {other} と重なる"
                : $"in {group}={groupKey}, period {p} overlaps period {other}", group, groupKey, p, other);

    // ---- table-wide ----
    public static string Duplicate(string c, object? key)
        => Make(MessageId.Duplicate, () => Ja ? $"{c}={key} が重複" : $"{c}={key} is duplicated", c, key);
    public static string SequenceBroken(string? group, object? groupKey, string seq, int start, IList<int> missing, IList<int> below)
    {
        var m = missing.Count > 0 ? Summarize(missing) : "";
        var b = below.Count > 0 ? Summarize(below) : "";
        string BuiltIn()
        {
            var detail = new List<string>();
            if (m.Length > 0) detail.Add(Ja ? $"抜け: {m}" : $"missing: {m}");
            if (b.Length > 0) detail.Add(Ja ? $"{start} 未満: {b}" : $"below {start}: {b}");
            var where = group is null ? "" : Ja ? $"{group}={groupKey} の " : $"{group}={groupKey}: ";
            return Ja
                ? $"{where}{seq} が {start} からの連番になっていない ({string.Join(", ", detail)})"
                : $"{where}{seq} is not a continuous sequence from {start} ({string.Join(", ", detail)})";
        }
        return group is null
            ? Make(MessageId.SequenceBroken, BuiltIn, seq, start, m, b)
            : Make(MessageId.SequenceBrokenInGroup, BuiltIn, group, groupKey, seq, start, m, b);
    }
    public static string SumMismatch(string group, object? groupKey, string value, long expected, long sum)
        => Make(MessageId.SumMismatch, () => Ja
            ? $"{group}={groupKey} の {value} の合計が {expected} ではない (合計: {sum})"
            : $"{group}={groupKey}: the sum of {value} is not {expected} (sum: {sum})", group, groupKey, value, expected, sum);
    public static string StartValueMismatch(string group, object? groupKey, string seq, int first, string value, object? expected, object? actual)
        => Make(MessageId.StartValueMismatch, () => Ja
            ? $"{group}={groupKey} の {seq}={first} の {value} が {expected} ではない (値: {actual})"
            : $"{group}={groupKey}: {value} at {seq}={first} is not {expected} (value: {actual})", group, groupKey, seq, first, value, expected, actual);
    public static string NotIncreasing(string group, object? groupKey, string value, string seq, int prevSeq, object? prev, int curSeq, object? cur)
        => Make(MessageId.NotIncreasing, () => Ja
            ? $"{group}={groupKey} の {value} が {seq} の順に増えていない ({seq}={prevSeq}: {prev} → {seq}={curSeq}: {cur})"
            : $"{group}={groupKey}: {value} does not increase in order of {seq} ({seq}={prevSeq}: {prev} → {seq}={curSeq}: {cur})",
            group, groupKey, value, seq, prevSeq, prev, curSeq, cur);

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
