using MasterMemory;
using MessagePack;

namespace MstValidation.Tests;

public enum Kind { A = 1, B = 2 }

// ---- Test tables. Each test plugs its rules into the static Rule hook ----

[MemoryTable("row"), MessagePackObject(true)]
public record Row : IValidatable<Row>
{
    public static Action<IValidator<Row>> Rule = _ => { };

    [PrimaryKey] public int Id { get; set; }
    public string? Name { get; set; } = "x";
    public string Code { get; set; } = "c";
    public int Value { get; set; } = 1;
    public Kind Kind { get; set; } = Kind.A;
    public string Text { get; set; } = "";
    public double Rate { get; set; } = 1;
    public float Speed { get; set; } = 1;

    void IValidatable<Row>.Validate(IValidator<Row> v) => Rule(v);
}

[MemoryTable("event"), MessagePackObject(true)]
public record Event : IValidatable<Event>, IHasPeriod
{
    public static Action<IValidator<Event>> Rule = _ => { };

    [PrimaryKey] public int Id { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime? EndAt { get; set; }
    TimeRange IHasPeriod.Period => new(StartAt, EndAt);

    void IValidatable<Event>.Validate(IValidator<Event> v) => Rule(v);
}

[MemoryTable("gacha"), MessagePackObject(true)]
public record Gacha : IValidatable<Gacha>, IHasPeriod
{
    public static Action<IValidator<Gacha>> Rule = _ => { };

    [PrimaryKey] public int Id { get; set; }
    public int EventId { get; set; }
    public int SlotId { get; set; }
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    TimeRange IHasPeriod.Period => new(StartAt, EndAt);

    void IValidatable<Gacha>.Validate(IValidator<Gacha> v) => Rule(v);
}

[MemoryTable("level"), MessagePackObject(true)]
public record Level : IValidatable<Level>
{
    public static Action<IValidator<Level>> Rule = _ => { };

    [PrimaryKey] public int Id { get; set; }
    public int CharacterId { get; set; }
    public int Lv { get; set; }
    public int Weight { get; set; }
    public long Exp { get; set; }

    void IValidatable<Level>.Validate(IValidator<Level> v) => Rule(v);
}

// Tests change the static Rule hooks and PeriodPolicy.Default, so they share one collection and never run in parallel
[CollectionDefinition("serial", DisableParallelization = true)]
public class SerialCollection { }

// These tests check the Japanese messages.
[Collection("serial")]
public class ValidatorRulesTests : IDisposable
{
    public ValidatorRulesTests() => ValidationMessages.Language = MessageLanguage.Japanese;
    public void Dispose() => ValidationMessages.Language = MessageLanguage.English;

    static readonly DateTime T0 = new(2026, 12, 1, 0, 0, 0);
    static DateTime D(int day) => T0.AddDays(day);

    static string[] Run(DatabaseBuilder builder)
    {
        var result = new MemoryDatabase(builder.Build()).Validate();
        return result.FailedResults.Select(x => x.Message).ToArray();
    }

    static string[] RunRows(Action<IValidator<Row>> rule, params Row[] rows)
    {
        Row.Rule = rule;
        try { return Run(new DatabaseBuilder().Append(rows)); }
        finally { Row.Rule = _ => { }; }
    }

    // ---------------- Row rules ----------------

    [Fact]
    public void NotEmpty_空と空白とnullを弾く()
    {
        var errors = RunRows(v => v.NotEmpty(x => x.Name),
            new Row { Id = 1, Name = "ok" }, new Row { Id = 2, Name = "" },
            new Row { Id = 3, Name = "  " }, new Row { Id = 4, Name = null });
        Assert.Equal(3, errors.Length);
        Assert.All(errors, m => Assert.StartsWith("Name が空", m));
    }

    [Fact]
    public void Positive_0を弾き_NonNegative_0を通す()
    {
        var pos = RunRows(v => v.Positive(x => x.Value), new Row { Id = 1, Value = 1 }, new Row { Id = 2, Value = 0 });
        Assert.StartsWith("Value は 0 より大きい値 (値: 0)", Assert.Single(pos));

        var nonNeg = RunRows(v => v.NonNegative(x => x.Value), new Row { Id = 1, Value = 0 }, new Row { Id = 2, Value = -1 });
        Assert.StartsWith("Value は 0 以上 (値: -1)", Assert.Single(nonNeg));
    }

    [Fact]
    public void MinMax_境界値は通り_外側は値付きで弾く()
    {
        var errors = RunRows(v => v.MinMax(x => x.Value, 1, 5),
            new Row { Id = 1, Value = 1 }, new Row { Id = 2, Value = 5 },
            new Row { Id = 3, Value = 0 }, new Row { Id = 4, Value = 6 });
        Assert.Equal(new[] { "Value は 1..5 (値: 0)", "Value は 1..5 (値: 6)" }, errors.Select(Strip));
    }

    [Fact]
    public void Nameを渡すとそれを使う()
    {
        var errors = RunRows(v => v.MinMax(x => x.Value, 1, 5, name: "レアリティ"), new Row { Id = 1, Value = 9 });
        Assert.StartsWith("レアリティ は 1..5", Assert.Single(errors));
    }

    [Fact]
    public void MultipleOf_倍数でない値を弾く()
    {
        var errors = RunRows(v => v.MultipleOf(x => x.Value, 10),
            new Row { Id = 1, Value = 0 }, new Row { Id = 2, Value = 30 }, new Row { Id = 3, Value = -20 },
            new Row { Id = 4, Value = 15 });
        Assert.StartsWith("Value は 10 の倍数 (値: 15)", Assert.Single(errors));
    }

    [Fact]
    public void PerMyriad_0から10000の外を弾く()
    {
        var errors = RunRows(v => v.PerMyriad(x => x.Value),
            new Row { Id = 1, Value = 0 }, new Row { Id = 2, Value = 10000 },
            new Row { Id = 3, Value = -1 }, new Row { Id = 4, Value = 10001 });
        Assert.Equal(new[] { "Value は万分率 0..10000 (値: -1)", "Value は万分率 0..10000 (値: 10001)" }, errors.Select(Strip));
    }

    [Fact]
    public void Finite_NaNと無限大を弾く()
    {
        var errors = RunRows(v => v.Finite(x => x.Rate),
            new Row { Id = 1, Rate = -1.5 }, new Row { Id = 2, Rate = double.NaN },
            new Row { Id = 3, Rate = double.PositiveInfinity });
        Assert.Equal(2, errors.Length);
    }

    [Fact]
    public void PositiveFinite_0と負とNaNと無限大を弾き_floatの列も使える()
    {
        var errors = RunRows(v => v.PositiveFinite(x => x.Speed),
            new Row { Id = 1, Speed = 0.5f }, new Row { Id = 2, Speed = 0f }, new Row { Id = 3, Speed = -1f },
            new Row { Id = 4, Speed = float.NaN }, new Row { Id = 5, Speed = float.PositiveInfinity });
        Assert.Equal(4, errors.Length);
        Assert.All(errors, m => Assert.StartsWith("Speed は 0 より大きい有限の値", m));
    }

    [Fact]
    public void IsDefinedEnum_未定義の値を弾く()
    {
        var errors = RunRows(v => v.IsDefinedEnum(x => x.Kind),
            new Row { Id = 1, Kind = Kind.B }, new Row { Id = 2, Kind = (Kind)99 });
        Assert.StartsWith("Kind が Kind に未定義 (値: 99)", Assert.Single(errors));
    }

    [Fact]
    public void IsDateTimeFormat_書式違いを弾く()
    {
        var errors = RunRows(v => v.IsDateTimeFormat(x => x.Text, "yyyy/MM/dd HH:mm"),
            new Row { Id = 1, Text = "2026/12/19 10:00" }, new Row { Id = 2, Text = "2026-12-19" },
            new Row { Id = 3, Text = "2026/13/01 10:00" });
        Assert.Equal(2, errors.Length);
    }

    [Fact]
    public void IsBoolText_大文字と空白は通り_それ以外は弾く()
    {
        var errors = RunRows(v => v.IsBoolText(x => x.Text),
            new Row { Id = 1, Text = "TRUE" }, new Row { Id = 2, Text = " 1" }, new Row { Id = 3, Text = "false" },
            new Row { Id = 4, Text = "yes" }, new Row { Id = 5, Text = "" });
        Assert.Equal(2, errors.Length);
    }

    [Fact]
    public void Url_httpとhttpsを通し_それ以外を弾く()
    {
        var errors = RunRows(v => v.Url(x => x.Text),
            new Row { Id = 1, Text = "https://example.com/a?b=1" },
            new Row { Id = 2, Text = "http://example.com" },
            new Row { Id = 3, Text = "ftp://example.com" },
            new Row { Id = 4, Text = "example.com" },
            new Row { Id = 5, Text = "https://" },
            new Row { Id = 6, Text = " https://example.com" },
            new Row { Id = 7, Text = "" });
        Assert.Equal(5, errors.Length);
        Assert.All(errors, m => Assert.StartsWith("Text が URL (http/https) ではない", m));
    }

    [Fact]
    public void Url_schemesとallowEmptyを指定できる()
    {
        var errors = RunRows(v => v.Url(x => x.Text, schemes: new[] { "https" }, allowEmpty: true),
            new Row { Id = 1, Text = "" }, new Row { Id = 2, Text = "http://example.com" });
        Assert.StartsWith("Text が URL (https) ではない", Assert.Single(errors));
    }

    [Fact]
    public void MaxLength_絵文字を1文字として数える()
    {
        var errors = RunRows(v => v.MaxLength(x => x.Text, 3),
            new Row { Id = 1, Text = "あい😀" }, new Row { Id = 2, Text = "あいうえ" });
        Assert.StartsWith("Text は 3 文字以内 (文字数: 4)", Assert.Single(errors));
    }

    [Theory]
    [InlineData("普通の<b>太字</b>と<color=#ff0000>赤</color>", null)]
    [InlineData("改行<br>あり", null)]
    [InlineData("<b><i>入れ子</i></b>", null)]
    [InlineData("<b>閉じていない", "閉じていないタグ <b>")]
    [InlineData("<b><i>順番違い</b></i>", "<i> を </b> で閉じている")]
    [InlineData("余計な</b>", "開いていないタグを閉じている </b>")]
    [InlineData("<script>悪い</script>", "許可されていないタグ <script>")]
    [InlineData("1 < 2 は比較", null)]
    public void TextTags_タグの対応と許可リストを検査する(string text, string? expected)
    {
        var errors = RunRows(v => v.TextTags(x => x.Text, allowed: new[] { "b", "i", "color", "size" }, selfClosing: new[] { "br" }),
            new Row { Id = 1, Text = text });
        if (expected is null) Assert.Empty(errors);
        else Assert.StartsWith($"Text のタグが不正: {expected}", Assert.Single(errors));
    }

    [Theory]
    [InlineData("<#ff0000>赤</color>", null)]                       // the color shorthand closes with </color>
    [InlineData("<noparse><b></noparse>は文字として表示", null)]      // nothing inside noparse is checked
    [InlineData("<alpha=#80>半透明", null)]                          // a tag that needs no closing
    [InlineData("<font-weight=700>太</font-weight>", null)]          // a tag name with a hyphen
    [InlineData("<blink>点滅</blink>", "許可されていないタグ <blink>")] // not a TextMeshPro tag
    [InlineData("<size=40>大きい", "閉じていないタグ <size>")]
    public void TmpRichText_TextMeshProのタグとして検査する(string text, string? expected)
    {
        var errors = RunRows(v => v.TmpRichText(x => x.Text), new Row { Id = 1, Text = text });
        if (expected is null) Assert.Empty(errors);
        else Assert.StartsWith($"Text のタグが不正: {expected}", Assert.Single(errors));
    }

    [Fact]
    public void TmpRichText_allowedでさらに絞れる()
    {
        var errors = RunRows(v => v.TmpRichText(x => x.Text, allowed: new[] { "b", "color" }),
            new Row { Id = 1, Text = "<b>太</b><color=red>赤</color>" },
            new Row { Id = 2, Text = "<size=40>大</size>" });
        Assert.StartsWith("Text のタグが不正: 許可されていないタグ <size=40>", Assert.Single(errors));
    }

    [Theory]
    [InlineData("勇者", null)]
    [InlineData("1 < 2 で <3", null)]                  // a < that is not a tag
    [InlineData("<Enter>キー", null)]                   // not a TextMeshPro tag
    [InlineData("<b>勇者</b>", "<b>")]
    [InlineData("勇者<#ff0000>", "<#ff0000>")]
    [InlineData("勇者<sprite=1>", "<sprite=1>")]
    public void NoRichTextTags_TextMeshProのタグが入っていたら弾く(string text, string? tag)
    {
        var errors = RunRows(v => v.NoRichTextTags(x => x.Text), new Row { Id = 1, Text = text });
        if (tag is null) Assert.Empty(errors);
        else Assert.StartsWith($"Text にリッチテキストのタグ {tag} が入っている", Assert.Single(errors));
    }

    // ---------------- References ----------------

    static DatabaseBuilder EventsAndGachas(params Gacha[] gachas) => new DatabaseBuilder()
        .Append(new[]
        {
            new Event { Id = 1, StartAt = D(0), EndAt = D(10) },
            new Event { Id = 2, StartAt = D(0), EndAt = null },   // open-ended
        })
        .Append(gachas);

    static string[] RunGacha(Action<IValidator<Gacha>> rule, params Gacha[] gachas)
    {
        Gacha.Rule = rule;
        try { return Run(EventsAndGachas(gachas)); }
        finally { Gacha.Rule = _ => { }; }
    }

    [Fact]
    public void Reference_存在しない参照を弾き_optionalなら0を許す()
    {
        var errors = RunGacha(v => v.Reference(x => x.EventId, (Event e) => e.Id),
            new Gacha { Id = 1, EventId = 1 }, new Gacha { Id = 2, EventId = 99 }, new Gacha { Id = 3, EventId = 0 });
        Assert.Equal(new[] { "EventId=99 の参照先 Event が存在しない", "EventId=0 の参照先 Event が存在しない" }, errors.Select(Strip));

        var optional = RunGacha(v => v.Reference(x => x.EventId, (Event e) => e.Id, optional: true),
            new Gacha { Id = 1, EventId = 0 }, new Gacha { Id = 2, EventId = 99 });
        Assert.StartsWith("EventId=99", Assert.Single(optional));
    }

    [Fact]
    public void GetReferenceIndex_検証1回の中では同じ索引を使い回す()
    {
        var seen = new List<object>();
        RunGacha(v => seen.Add(v.GetReferenceIndex((Event e) => e.Id)),
            new Gacha { Id = 1 }, new Gacha { Id = 2 }, new Gacha { Id = 3 });
        Assert.Equal(3, seen.Count);
        Assert.Single(seen.Distinct());
    }

    // A key function that counts how often the referenced table is scanned
    static int _eventKeyCalls;
    static int CountedId(Event e) { _eventKeyCalls++; return e.Id; }

    [Fact]
    public void 参照テーブルは検証1回につき1回しか走査しない_ルールとテーブルをまたいで共有()
    {
        _eventKeyCalls = 0;
        // Two rules on Gacha and one on Row all reference Event by Id
        Gacha.Rule = v =>
        {
            v.Reference(x => x.EventId, (Event e) => CountedId(e));
            v.PeriodWithinReference(x => x.EventId, (Event e) => CountedId(e));
        };
        Row.Rule = v => v.Reference(x => x.Value, (Event e) => CountedId(e));
        try
        {
            var gachas = Enumerable.Range(1, 50).Select(i => new Gacha { Id = i, EventId = 1, StartAt = D(0), EndAt = D(1) }).ToArray();
            var rows = Enumerable.Range(1, 50).Select(i => new Row { Id = i, Value = 2 }).ToArray();
            var builder = EventsAndGachas(gachas).Append(rows);

            Assert.Empty(Run(builder));
            Assert.Equal(2, _eventKeyCalls);          // Event has 2 rows: one scan for 100 rows × 3 rules

            Run(EventsAndGachas(gachas).Append(rows)); // a new database rebuilds the index
            Assert.Equal(4, _eventKeyCalls);
        }
        finally
        {
            Gacha.Rule = _ => { };
            Row.Rule = _ => { };
        }
    }

    // ---------------- Periods ----------------

    [Fact]
    public void Period_開始が終了以降を弾く()
    {
        var errors = RunGacha(v => v.Period(),
            new Gacha { Id = 1, StartAt = D(0), EndAt = D(1) },
            new Gacha { Id = 2, StartAt = D(1), EndAt = D(1) },
            new Gacha { Id = 3, StartAt = D(2), EndAt = D(1) });
        Assert.Equal(2, errors.Length);
        Assert.All(errors, m => Assert.Contains("の開始が終了以降", m));
    }

    [Fact]
    public void Period_無期限は通る()
    {
        Event.Rule = v => v.Period();
        try
        {
            var errors = Run(new DatabaseBuilder().Append(new[]
            {
                new Event { Id = 1, StartAt = D(0), EndAt = null },
                new Event { Id = 2, StartAt = D(0), EndAt = DateTime.MaxValue },
            }));
            Assert.Empty(errors);
        }
        finally { Event.Rule = _ => { }; }
    }

    [Fact]
    public void NoEndTime_決めた表し方以外の遠い未来を弾く()
    {
        var sentinel = new DateTime(2099, 12, 31, 23, 59, 59);
        var policy = new PeriodPolicy { OpenEndValues = new[] { sentinel } };
        var errors = RunGacha(v => v.NoEndTime(policy),
            new Gacha { Id = 1, StartAt = D(0), EndAt = sentinel },
            new Gacha { Id = 2, StartAt = D(0), EndAt = new DateTime(2099, 12, 31) },
            new Gacha { Id = 3, StartAt = D(0), EndAt = new DateTime(9999, 12, 31) },
            new Gacha { Id = 4, StartAt = D(0), EndAt = D(10) });
        Assert.Equal(2, errors.Length);
        Assert.All(errors, m => Assert.Contains("無期限の表し方になっていない", m));
    }

    [Fact]
    public void PeriodWithinReference_親の期間からはみ出すと弾き_親が無いときは何もしない()
    {
        var errors = RunGacha(v => v.PeriodWithinReference(x => x.EventId, (Event e) => e.Id),
            new Gacha { Id = 1, EventId = 1, StartAt = D(0), EndAt = D(10) },   // exactly the same
            new Gacha { Id = 2, EventId = 1, StartAt = D(5), EndAt = D(11) },   // ends too late
            new Gacha { Id = 3, EventId = 1, StartAt = D(-1), EndAt = D(3) },   // starts too early
            new Gacha { Id = 4, EventId = 2, StartAt = D(5), EndAt = D(999) },  // the parent is open-ended
            new Gacha { Id = 5, EventId = 99, StartAt = D(0), EndAt = D(1) });  // no parent
        Assert.Equal(2, errors.Length);
        Assert.All(errors, m => Assert.Contains("が Event(1) の期間 2026/12/01 00:00..2026/12/11 00:00 に収まっていない", m));
    }

    [Fact]
    public void StartBeforeReferenceEnd_半開区間では親の終了と同時刻の開始を弾く()
    {
        var errors = RunGacha(v => v.StartBeforeReferenceEnd(x => x.EventId, (Event e) => e.Id),
            new Gacha { Id = 1, EventId = 1, StartAt = D(9), EndAt = D(20) },   // may end later
            new Gacha { Id = 2, EventId = 1, StartAt = D(10), EndAt = D(20) },  // starts exactly when the parent ends
            new Gacha { Id = 3, EventId = 2, StartAt = D(500), EndAt = D(501) });
        Assert.Contains("開始 2026/12/11 00:00 が Event(1) の終了", Assert.Single(errors));
    }

    [Fact]
    public void StartBeforeReferenceEnd_閉区間なら親の終了と同時刻を許す()
    {
        var policy = new PeriodPolicy { EndInclusive = true };
        var errors = RunGacha(v => v.StartBeforeReferenceEnd(x => x.EventId, (Event e) => e.Id, policy),
            new Gacha { Id = 1, EventId = 1, StartAt = D(10), EndAt = D(20) });
        Assert.Empty(errors);
    }

    [Fact]
    public void PeriodNotOverlappingInGroup_同じ枠の重なりだけを後の行で弾く()
    {
        var errors = RunGacha(v => v.PeriodNotOverlappingInGroup(x => x.SlotId),
            new Gacha { Id = 1, SlotId = 1, StartAt = D(0), EndAt = D(5) },
            new Gacha { Id = 2, SlotId = 1, StartAt = D(5), EndAt = D(10) },   // half-open, so only touching → OK
            new Gacha { Id = 3, SlotId = 1, StartAt = D(8), EndAt = D(12) },   // overlaps Id=2
            new Gacha { Id = 4, SlotId = 2, StartAt = D(0), EndAt = D(20) });  // another slot → OK
        var e = Assert.Single(errors);
        Assert.Contains("SlotId=1 の中で期間 2026/12/09 00:00..2026/12/13 00:00 が 期間 2026/12/06 00:00..2026/12/11 00:00 と重なる", e);
        Assert.Contains("PK(Id) = 3", e);
    }

    [Fact]
    public void PeriodNotOverlapping_閉区間なら接しているだけでも重なり()
    {
        var policy = new PeriodPolicy { EndInclusive = true };
        var errors = RunGacha(v => v.PeriodNotOverlapping(policy),
            new Gacha { Id = 1, StartAt = D(0), EndAt = D(5) },
            new Gacha { Id = 2, StartAt = D(5), EndAt = D(10) });
        Assert.Contains("PK(Id) = 2", Assert.Single(errors));
    }

    [Fact]
    public void PeriodNotOverlapping_長い期間に包まれた後続も検出する()
    {
        var errors = RunGacha(v => v.PeriodNotOverlapping(),
            new Gacha { Id = 1, StartAt = D(0), EndAt = D(30) },
            new Gacha { Id = 2, StartAt = D(1), EndAt = D(2) },
            new Gacha { Id = 3, StartAt = D(10), EndAt = D(11) });
        Assert.Equal(2, errors.Length);
    }

    // ---------------- Table-wide rules ----------------

    static string[] RunLevels(Action<IValidator<Level>> rule, params Level[] levels)
    {
        Level.Rule = rule;
        try { return Run(new DatabaseBuilder().Append(levels)); }
        finally { Level.Rule = _ => { }; }
    }

    [Fact]
    public void UniqueKey_複合キーの重複を2件目以降で弾く()
    {
        var errors = RunLevels(v => v.UniqueKey(x => (x.CharacterId, x.Lv)),
            new Level { Id = 1, CharacterId = 1, Lv = 1 },
            new Level { Id = 2, CharacterId = 1, Lv = 2 },
            new Level { Id = 3, CharacterId = 1, Lv = 1 },
            new Level { Id = 4, CharacterId = 2, Lv = 1 });
        var e = Assert.Single(errors);
        Assert.StartsWith("(CharacterId, Lv)=(1, 1) が重複", e);
        Assert.Contains("PK(Id) = 3", e);
    }

    [Fact]
    public void SequenceCoverageInGroup_グループごとの抜けを先頭行で報告する()
    {
        var errors = RunLevels(v => v.SequenceCoverageInGroup(x => x.CharacterId, x => x.Lv),
            new Level { Id = 1, CharacterId = 1, Lv = 1 },
            new Level { Id = 2, CharacterId = 1, Lv = 2 },
            new Level { Id = 3, CharacterId = 1, Lv = 3 },
            new Level { Id = 4, CharacterId = 2, Lv = 1 },
            new Level { Id = 5, CharacterId = 2, Lv = 2 },
            new Level { Id = 6, CharacterId = 2, Lv = 6 },
            new Level { Id = 7, CharacterId = 3, Lv = 2 });
        Assert.Equal(new[]
        {
            "CharacterId=2 の Lv が 1 からの連番になっていない (抜け: 3..5)",
            "CharacterId=3 の Lv が 1 からの連番になっていない (抜け: 1)",
        }, errors.Select(Strip));
        Assert.Contains("PK(Id) = 4", errors[0]);
    }

    [Fact]
    public void SequenceCoverage_テーブル全体の連番とstart未満を報告する()
    {
        var errors = RunLevels(v => v.SequenceCoverage(x => x.Lv, start: 1),
            new Level { Id = 1, Lv = 0 }, new Level { Id = 2, Lv = 1 }, new Level { Id = 3, Lv = 3 });
        Assert.Equal("Lv が 1 からの連番になっていない (抜け: 2, 1 未満: 0)", Strip(Assert.Single(errors)));
    }

    [Fact]
    public void SumInGroup_重みの合計が違うグループを報告する()
    {
        var errors = RunLevels(v => v.SumInGroup(x => x.CharacterId, x => x.Weight, 10000),
            new Level { Id = 1, CharacterId = 1, Weight = 7000 },
            new Level { Id = 2, CharacterId = 1, Weight = 3000 },
            new Level { Id = 3, CharacterId = 2, Weight = 5000 },
            new Level { Id = 4, CharacterId = 2, Weight = 4999 });
        Assert.Equal("CharacterId=2 の Weight の合計が 10000 ではない (合計: 9999)", Strip(Assert.Single(errors)));
    }

    [Fact]
    public void StartValueInGroup_開始レベルの値を検査する()
    {
        var errors = RunLevels(v => v.StartValueInGroup(x => x.CharacterId, x => x.Lv, x => x.Exp, 0L),
            new Level { Id = 1, CharacterId = 1, Lv = 1, Exp = 0 },
            new Level { Id = 2, CharacterId = 1, Lv = 2, Exp = 100 },
            new Level { Id = 3, CharacterId = 2, Lv = 2, Exp = 100 },   // the smallest Lv counts, whatever the row order
            new Level { Id = 4, CharacterId = 2, Lv = 1, Exp = 10 });
        var e = Assert.Single(errors);
        Assert.StartsWith("CharacterId=2 の Lv=1 の Exp が 0 ではない (値: 10)", e);
        Assert.Contains("PK(Id) = 4", e);
    }

    [Fact]
    public void IncreasingInGroup_レベル順に増えていない行を弾く()
    {
        var levels = new[]
        {
            new Level { Id = 1, CharacterId = 1, Lv = 1, Exp = 0 },
            new Level { Id = 2, CharacterId = 1, Lv = 2, Exp = 100 },
            new Level { Id = 3, CharacterId = 1, Lv = 3, Exp = 100 },   // equal
            new Level { Id = 4, CharacterId = 1, Lv = 4, Exp = 90 },    // went down
            new Level { Id = 5, CharacterId = 2, Lv = 1, Exp = 0 },
            new Level { Id = 6, CharacterId = 2, Lv = 2, Exp = 50 },
        };

        var strict = RunLevels(v => v.IncreasingInGroup(x => x.CharacterId, x => x.Lv, x => x.Exp), levels);
        Assert.Equal(new[]
        {
            "CharacterId=1 の Exp が Lv の順に増えていない (Lv=2: 100 → Lv=3: 100)",
            "CharacterId=1 の Exp が Lv の順に増えていない (Lv=3: 100 → Lv=4: 90)",
        }, strict.Select(Strip));

        var loose = RunLevels(v => v.IncreasingInGroup(x => x.CharacterId, x => x.Lv, x => x.Exp, strict: false), levels);
        Assert.Contains("(Lv=3: 100 → Lv=4: 90)", Assert.Single(loose));
    }

    [Fact]
    public void レベル表_連番と開始値と増加をまとめて検査する()
    {
        var errors = RunLevels(v =>
            {
                v.SequenceCoverageInGroup(x => x.CharacterId, x => x.Lv);
                v.StartValueInGroup(x => x.CharacterId, x => x.Lv, x => x.Exp, 0L);
                v.IncreasingInGroup(x => x.CharacterId, x => x.Lv, x => x.Exp);
            },
            new Level { Id = 1, CharacterId = 1, Lv = 1, Exp = 5 },     // wrong start value
            new Level { Id = 2, CharacterId = 1, Lv = 2, Exp = 3 },     // went down
            new Level { Id = 3, CharacterId = 1, Lv = 4, Exp = 10 });   // Lv3 missing
        Assert.Equal(3, errors.Length);
    }

    [Fact]
    public void テーブル全体のルールを複数並べても全部実行される()
    {
        // The rules do not use CallOnce, so none after the first is skipped
        var errors = RunLevels(v =>
            {
                v.UniqueKey(x => x.Lv);
                v.SequenceCoverage(x => x.Lv);
                v.SumInGroup(x => x.CharacterId, x => x.Weight, 100);
            },
            new Level { Id = 1, CharacterId = 1, Lv = 1, Weight = 10 },
            new Level { Id = 2, CharacterId = 1, Lv = 1, Weight = 10 },
            new Level { Id = 3, CharacterId = 1, Lv = 3, Weight = 10 });
        Assert.Equal(3, errors.Length);
    }

    [Fact]
    public void CallOnceを2回呼ぶと2回目はスキップされる_落とし穴の確認()
    {
        var errors = RunRows(v =>
            {
                if (v.CallOnce()) v.GetTableSet().Unique(x => x.Name);
                if (v.CallOnce()) v.GetTableSet().Unique(x => x.Code);
            },
            new Row { Id = 1, Name = "dup", Code = "dup" }, new Row { Id = 2, Name = "dup", Code = "dup" });
        Assert.Contains(".Name", Assert.Single(errors));
    }

    [Fact]
    public void TableRules_MasterMemory標準のUniqueを複数まとめて実行できる()
    {
        var errors = RunRows(v => v.TableRules(set =>
            {
                set.Unique(x => x.Name);
                set.Unique(x => x.Code);
            }),
            new Row { Id = 1, Name = "dup", Code = "dup" }, new Row { Id = 2, Name = "dup", Code = "dup" });
        Assert.Equal(2, errors.Length);
    }

    /// <summary>Removes the trailing ", PK(Id) = n" from a message.</summary>
    static string Strip(string message)
    {
        var i = message.LastIndexOf(", PK(", StringComparison.Ordinal);
        return i < 0 ? message : message[..i];
    }
}
