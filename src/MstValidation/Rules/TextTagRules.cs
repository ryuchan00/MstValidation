using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using MasterMemory;
using MstValidation.Internal;

namespace MstValidation;

/// <summary>TextMeshPro rich text tags.</summary>
public static class TmpTags
{
    /// <summary>Tag names supported by TextMeshPro.</summary>
    public static readonly string[] All =
    {
        "align", "allcaps", "alpha", "b", "br", "color", "cspace", "font", "font-weight", "gradient",
        "i", "indent", "line-height", "line-indent", "link", "lowercase", "margin", "mark", "mspace",
        "nobr", "noparse", "page", "pos", "rotate", "s", "size", "smallcaps", "space", "sprite", "style",
        "sub", "sup", "u", "uppercase", "voffset", "width",
    };

    /// <summary>Tags that need no closing tag.</summary>
    public static readonly string[] SelfClosing = { "br", "sprite", "space", "page", "pos", "alpha" };
}

/// <summary>Rules for tags in text (rich text such as &lt;b&gt; or &lt;color=#ff0000&gt;...&lt;/color&gt;).</summary>
public static class TextTagRules
{
    // Matches <tag>, <tag=value>, </tag>, <tag/>, and the TextMeshPro color shorthand <#ff0000>.
    static readonly Regex TagPattern = new(@"<(/?)(#[0-9A-Fa-f]{3,8}|[A-Za-z][\w-]*)(=[^<>]*)?\s*(/?)>");

    static readonly string[] NoTags = Array.Empty<string>();
    static readonly HashSet<string> TmpTagSet = new(TmpTags.All, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Tags are used correctly:
    /// <list type="bullet">
    /// <item>tag names not in <paramref name="allowed"/> are rejected (null skips the name check)</item>
    /// <item>open tags are closed by the same name, in nesting order (&lt;b&gt;&lt;i&gt;&lt;/b&gt;&lt;/i&gt; is rejected)</item>
    /// <item>tags in <paramref name="selfClosing"/> (such as &lt;br&gt;) need no closing tag</item>
    /// <item>&lt;#ff0000&gt; counts as &lt;color&gt;; text inside &lt;noparse&gt; is not checked</item>
    /// </list>
    /// Pass static readonly arrays: the lookup sets are built once per array.
    /// </summary>
    public static void TextTags<T>(this IValidator<T> v, Func<T, string?> selector,
        string[]? allowed = null, string[]? selfClosing = null,
        string? name = null, [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var allowedSet = allowed is null ? null : SetCache.Of(allowed);
        var selfSet = SetCache.Of(selfClosing ?? NoTags);

        var text = selector(RowAccess.Current(v));
        var problem = FindProblem(text, allowedSet, selfSet);
        if (problem is not null) v.Fail(Msg.InvalidTags(RowAccess.Name(name, selectorExpr), problem, text));
    }

    /// <summary>
    /// The text is valid TextMeshPro rich text: <see cref="TextTags{T}"/> with the tags TextMeshPro supports.
    /// <paramref name="allowed"/> narrows them further (e.g. only b, color and size in descriptions).
    /// </summary>
    public static void TmpRichText<T>(this IValidator<T> v, Func<T, string?> selector, string[]? allowed = null,
        string? name = null, [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
        => v.TextTags(selector, allowed ?? TmpTags.All, TmpTags.SelfClosing, name, selectorExpr);

    /// <summary>
    /// The text contains no TextMeshPro tags. Use it for columns that must not be decorated, such as character names.
    /// A '&lt;' that is not a tag, as in "1 &lt; 2" or "&lt;3", is fine.
    /// </summary>
    public static void NoRichTextTags<T>(this IValidator<T> v, Func<T, string?> selector, string? name = null,
        [CallerArgumentExpression(nameof(selector))] string selectorExpr = "")
    {
        var text = selector(RowAccess.Current(v));
        if (string.IsNullOrEmpty(text) || text!.IndexOf('<') < 0) return;

        foreach (Match m in TagPattern.Matches(text))
        {
            var tag = m.Groups[2].Value;
            if (tag.StartsWith("#") || TmpTagSet.Contains(tag))
            {
                v.Fail(Msg.RichTextTag(RowAccess.Name(name, selectorExpr), m.Value, text));
                return;
            }
        }
    }

    /// <summary>Returns a description of the problem, or null if there is none.</summary>
    internal static string? FindProblem(string? text, HashSet<string>? allowed, HashSet<string> selfClosing)
    {
        if (string.IsNullOrEmpty(text) || text!.IndexOf('<') < 0) return null;

        var stack = new Stack<string>();
        var skipUntil = -1;   // skip the inside of <noparse>
        foreach (Match m in TagPattern.Matches(text))
        {
            if (m.Index < skipUntil) continue;

            var isClose = m.Groups[1].Value == "/";
            var tag = m.Groups[2].Value;
            var isSelfClose = m.Groups[4].Value == "/";
            if (tag.StartsWith("#")) tag = "color";   // <#ff0000> is short for <color=#ff0000>

            if (allowed is not null && !allowed.Contains(tag) && !selfClosing.Contains(tag))
                return Msg.TagNotAllowed(m.Value);

            if (!isClose && string.Equals(tag, "noparse", StringComparison.OrdinalIgnoreCase))
            {
                var end = text.IndexOf("</noparse>", m.Index + m.Length, StringComparison.OrdinalIgnoreCase);
                if (end < 0) return Msg.TagNotClosed(new[] { "noparse" });
                skipUntil = end + "</noparse>".Length;
                continue;
            }

            if (isSelfClose || (!isClose && selfClosing.Contains(tag))) continue;
            if (isClose && selfClosing.Contains(tag)) continue;   // </alpha> and the like may be written

            if (!isClose)
            {
                stack.Push(tag);
                continue;
            }

            if (stack.Count == 0) return Msg.TagNotOpened(tag);
            var open = stack.Pop();
            if (!string.Equals(open, tag, StringComparison.OrdinalIgnoreCase)) return Msg.TagMismatch(open, tag);
        }

        return stack.Count > 0 ? Msg.TagNotClosed(stack.Reverse()) : null;
    }
}
