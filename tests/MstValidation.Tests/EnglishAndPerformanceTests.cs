using MasterMemory;

namespace MstValidation.Tests;

[Collection("serial")]
public class EnglishMessagesTests
{
    static string[] RunRows(Action<IValidator<Row>> rule, params Row[] rows)
    {
        Row.Rule = rule;
        try
        {
            var result = new MemoryDatabase(new DatabaseBuilder().Append(rows).Build()).Validate();
            return result.FailedResults.Select(x => x.Message).ToArray();
        }
        finally { Row.Rule = _ => { }; }
    }

    [Fact]
    public void English_is_the_default()
    {
        Assert.Equal(MessageLanguage.English, ValidationMessages.Language);
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Messages_are_in_English(string expectedStart, Action<IValidator<Row>> rule, Row row)
    {
        Assert.StartsWith(expectedStart, Assert.Single(RunRows(rule, row)));
    }

    public static IEnumerable<object[]> Cases() => new[]
    {
        Case("Name is empty", v => v.NotEmpty(x => x.Name), new Row { Id = 1, Name = "" }),
        Case("Value must be in 1..5 (value: 9)", v => v.MinMax(x => x.Value, 1, 5), new Row { Id = 1, Value = 9 }),
        Case("Value must be greater than 0 (value: 0)", v => v.Positive(x => x.Value), new Row { Id = 1, Value = 0 }),
        Case("Value must be a multiple of 10 (value: 15)", v => v.MultipleOf(x => x.Value, 10), new Row { Id = 1, Value = 15 }),
        Case("Value must be a per-myriad value in 0..10000 (value: 10001)", v => v.PerMyriad(x => x.Value), new Row { Id = 1, Value = 10001 }),
        Case("Kind is not defined in Kind (value: 99)", v => v.IsDefinedEnum(x => x.Kind), new Row { Id = 1, Kind = (Kind)99 }),
        Case("Text is not a valid URL (http/https) (value: 'x')", v => v.Url(x => x.Text), new Row { Id = 1, Text = "x" }),
        Case("Text has invalid tags: unclosed tag <b>", v => v.TmpRichText(x => x.Text), new Row { Id = 1, Text = "<b>x" }),
        Case("Text contains the rich text tag <b>", v => v.NoRichTextTags(x => x.Text), new Row { Id = 1, Text = "<b>x</b>" }),
        Case("Value=7: the referenced Event does not exist", v => v.Reference(x => x.Value, (Event e) => e.Id), new Row { Id = 1, Value = 7 }),
    };

    static object[] Case(string expected, Action<IValidator<Row>> rule, Row row) => new object[] { expected, rule, row };
}

[Collection("serial")]
public class AllocationTests
{
    // Bytes allocated by one validation with `rule`.
    // The same database is validated once beforehand, so JIT and the one-time work (indexes, duplicate sets)
    // are done and only the per-row cost is measured.
    static long Measure(Action<IValidator<Row>> rule, Row[] rows, byte[] bin)
    {
        Row.Rule = rule;
        try
        {
            var db = new MemoryDatabase(bin);
            db.Validate();
            var before = GC.GetAllocatedBytesForCurrentThread();
            db.Validate();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        finally { Row.Rule = _ => { }; }
    }

    [Fact]
    public void Passing_row_rules_allocate_nothing_per_row()
    {
        const int N = 10_000;
        var rows = Enumerable.Range(1, N).Select(i => new Row { Id = i, Name = "ok", Value = 3, Text = "https://example.com" }).ToArray();
        var bin = new DatabaseBuilder().Append(rows).Build();

        var baseline = Measure(_ => { }, rows, bin);
        var withRules = Measure(v =>
        {
            v.NotEmpty(x => x.Name);
            v.MinMax(x => x.Value, 1, 5);
            v.Positive(x => x.Value);
            v.IsDefinedEnum(x => x.Kind);
            v.MaxLength(x => x.Name, 10);
            v.NoRichTextTags(x => x.Name);
        }, rows, bin);

        var perRow = (double)(withRules - baseline) / N;
        Assert.True(perRow < 1, $"allocated {perRow:F1} bytes per row");
    }

    [Fact]
    public void Reference_allocates_nothing_beyond_MasterMemorys_GetReferenceSet()
    {
        // GetReferenceSet() itself allocates a small object per call (MasterMemory's API); the rule calls it once per row.
        const int N = 10_000;
        var rows = Enumerable.Range(1, N).Select(i => new Row { Id = i, Value = 1 }).ToArray();
        var bin = new DatabaseBuilder().Append(rows).Append(new[] { new Event { Id = 1 } }).Build();

        var baseline = Measure(v => v.GetReferenceSet<Event>(), rows, bin);
        var withRules = Measure(v =>
        {
            v.Reference(x => x.Value, (Event e) => e.Id);
            v.Reference(x => x.Value, (Event e) => e.Id, optional: true);
        }, rows, bin);

        var perRow = (double)(withRules - baseline) / N;
        Assert.True(perRow < 1, $"allocated {perRow:F1} bytes per row");
    }

    static int _keyCalls;
    static int CountedKey(Row r) { _keyCalls++; return r.Value; }

    [Fact]
    public void Table_wide_rules_scan_the_table_once_per_validation()
    {
        const int N = 1_000;
        var rows = Enumerable.Range(1, N).Select(i => new Row { Id = i, Value = i }).ToArray();
        var bin = new DatabaseBuilder().Append(rows).Build();

        Row.Rule = v =>
        {
            v.UniqueKey(x => CountedKey(x));
            v.SequenceCoverage(x => CountedKey(x));
        };
        try
        {
            _keyCalls = 0;
            Assert.Empty(new MemoryDatabase(bin).Validate().FailedResults);
            Assert.Equal(2 * N, _keyCalls);   // each rule reads every row once, not once per row
        }
        finally { Row.Rule = _ => { }; }
    }
}
