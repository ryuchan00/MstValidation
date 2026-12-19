using System.Collections.Concurrent;

namespace MstValidation.Internal;

/// <summary>Extracts a column name ("Name") from a lambda expression string ("x =&gt; x.Name").</summary>
internal static class ColumnName
{
    // Rules run for every row, so each expression string is parsed only once.
    static readonly ConcurrentDictionary<string, string> Memo = new();

    public static string From(string selectorExpr)
    {
        // Compilers older than C# 10 (e.g. Unity 2022.3) leave CallerArgumentExpression empty.
        // In that case callers should pass the name argument.
        if (string.IsNullOrWhiteSpace(selectorExpr)) return Msg.NameNotSpecified;
        return Memo.GetOrAdd(selectorExpr, Parse);
    }

    static string Parse(string selectorExpr)
    {
        var body = selectorExpr;
        var param = "";
        var arrow = body.IndexOf("=>", System.StringComparison.Ordinal);
        if (arrow >= 0)
        {
            param = body.Substring(0, arrow).Trim().Trim('(', ')').Trim();
            // For a typed parameter "(MstEvent e)", take only the name.
            var space = param.LastIndexOf(' ');
            if (space >= 0) param = param.Substring(space + 1);
            body = body.Substring(arrow + 2);
        }
        body = body.Trim();

        // "x.Name" → "Name", "(x.CharacterId, x.Lv)" → "(CharacterId, Lv)", "x.Period.Start" → "Period.Start"
        if (param.Length > 0) return body.Replace(param + ".", "");
        var dot = body.IndexOf('.');
        return dot >= 0 ? body.Substring(dot + 1) : body;
    }
}
