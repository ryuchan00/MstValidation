using MasterMemory;
using MessagePack;

namespace MstValidation.Tests;

// A table as a generator would write it: plain period columns, no IHasPeriod, no extra members.
[MemoryTable("campaign"), MessagePackObject(true)]
public record Campaign : IValidatable<Campaign>
{
    public static Action<IValidator<Campaign>> Rule = _ => { };

    [PrimaryKey] public int Id { get; set; }
    public int EventId { get; set; }
    public int SlotId { get; set; }
    public DateTime StartTime { get; set; }
    public DateTime EndTime { get; set; }

    void IValidatable<Campaign>.Validate(IValidator<Campaign> v) => Rule(v);
}

[Collection("serial")]
public class PeriodColumnsTests : IDisposable
{
    static readonly DateTime T0 = new(2026, 12, 1, 0, 0, 0);
    static DateTime D(int day) => T0.AddDays(day);

    public PeriodColumnsTests() => PeriodColumns.Register<Campaign>(x => x.StartTime, x => x.EndTime);

    public void Dispose()
    {
        Campaign.Rule = _ => { };
        PeriodColumns.Unregister<Campaign>();
    }

    static string[] Run(Action<IValidator<Campaign>> rule, params Campaign[] rows)
    {
        Campaign.Rule = rule;
        var events = new[] { new Event { Id = 1, StartAt = D(0), EndAt = D(10) } };
        var result = new MemoryDatabase(new DatabaseBuilder().Append(rows).Append(events).Build()).Validate();
        return result.FailedResults.Select(x => x.Message).ToArray();
    }

    [Fact]
    public void Period_rules_use_the_registered_columns()
    {
        var errors = Run(v =>
            {
                v.Period();
                v.NoEndTime();
                v.PeriodWithinReference(x => x.EventId, (Event e) => e.Id);   // child registered, parent implements IHasPeriod
                v.PeriodNotOverlappingInGroup(x => x.SlotId);
            },
            new Campaign { Id = 1, EventId = 1, SlotId = 1, StartTime = D(0), EndTime = D(5) },
            new Campaign { Id = 2, EventId = 1, SlotId = 1, StartTime = D(4), EndTime = D(12) },   // overlaps 1, outside the event
            new Campaign { Id = 3, EventId = 1, SlotId = 2, StartTime = D(3), EndTime = D(2) },    // start after end
            new Campaign { Id = 4, EventId = 1, SlotId = 3, StartTime = D(1), EndTime = new DateTime(2099, 12, 31) });

        Assert.Contains(errors, e => e.StartsWith("period 2026/12/05 00:00..2026/12/13 00:00 is not within"));
        Assert.Contains(errors, e => e.StartsWith("in SlotId=1, period 2026/12/05 00:00..2026/12/13 00:00 overlaps"));
        Assert.Contains(errors, e => e.StartsWith("period 2026/12/04 00:00..2026/12/03 00:00: the start is not before the end"));
        Assert.Contains(errors, e => e.StartsWith("the end 2099/12/31 00:00:00 does not use the open-end value"));
    }

    [Fact]
    public void Unknown_period_columns_fail_with_how_to_fix_it()
    {
        PeriodColumns.Unregister<Campaign>();
        Assert.False(PeriodColumns.IsKnown<Campaign>());
        Assert.True(PeriodColumns.IsKnown<Event>());

        var ex = Assert.ThrowsAny<Exception>(() => Run(v => v.Period(), new Campaign { Id = 1 }));
        var inner = ex as InvalidOperationException ?? ex.InnerException as InvalidOperationException;
        Assert.NotNull(inner);
        Assert.Contains("PeriodColumns.Register<Campaign>", inner!.Message);
    }

    [Fact]
    public void A_registration_takes_precedence_over_IHasPeriod()
    {
        try
        {
            // Event implements IHasPeriod as [StartAt, EndAt); register [StartAt, StartAt + 1 day) instead.
            PeriodColumns.Register<Event>(x => x.StartAt, x => x.StartAt.AddDays(1));
            Assert.Single(Run(v => v.PeriodWithinReference(x => x.EventId, (Event e) => e.Id),
                new Campaign { Id = 1, EventId = 1, StartTime = D(0), EndTime = D(2) }));
        }
        finally { PeriodColumns.Unregister<Event>(); }
    }
}

// IHasPeriod.Period must not be serialized: check it with both MessagePack contracts.
[MessagePackObject(true)]
public class ByName : IHasPeriod
{
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }
    TimeRange IHasPeriod.Period => new(StartAt, EndAt);
}

[MessagePackObject]
public class ByKey : IHasPeriod
{
    [Key(0)] public DateTime StartAt { get; set; }
    [Key(1)] public DateTime EndAt { get; set; }
    TimeRange IHasPeriod.Period => new(StartAt, EndAt);
}

public class MessagePackTests
{
    [Fact]
    public void Explicit_IHasPeriod_is_not_serialized_by_name()
    {
        var json = MessagePackSerializer.ConvertToJson(MessagePackSerializer.Serialize(new ByName { StartAt = DateTime.UnixEpoch, EndAt = DateTime.UnixEpoch }));
        Assert.Contains("\"StartAt\"", json);
        Assert.Contains("\"EndAt\"", json);
        Assert.DoesNotContain("Period", json);
    }

    [Fact]
    public void Explicit_IHasPeriod_is_not_serialized_by_key()
    {
        var bytes = MessagePackSerializer.Serialize(new ByKey { StartAt = DateTime.UnixEpoch, EndAt = DateTime.UnixEpoch });
        var json = MessagePackSerializer.ConvertToJson(bytes);
        Assert.StartsWith("[", json);
        Assert.Equal(2, json.Split(',').Length);   // [StartAt, EndAt] only
    }
}

[Collection("serial")]
public class CustomMessagesTests : IDisposable
{
    public void Dispose()
    {
        ValidationMessages.Reset();
        Row.Rule = _ => { };
    }

    static string[] RunRows(Action<IValidator<Row>> rule, params Row[] rows)
    {
        Row.Rule = rule;
        var result = new MemoryDatabase(new DatabaseBuilder().Append(rows).Build()).Validate();
        return result.FailedResults.Select(x => x.Message.Split(", PK(")[0]).ToArray();
    }

    [Fact]
    public void A_template_replaces_one_message()
    {
        ValidationMessages.SetTemplate(MessageId.MinMax, "[{column}] は {min}〜{max} で入力してください (現在値: {value}) {{MinMax}}");

        var errors = RunRows(v => { v.MinMax(x => x.Value, 1, 5); v.NotEmpty(x => x.Name); },
            new Row { Id = 1, Value = 9, Name = "" });

        Assert.Equal(new[] { "[Value] は 1〜5 で入力してください (現在値: 9) {MinMax}", "Name is empty" }, errors);
    }

    [Fact]
    public void Templates_work_with_the_Japanese_built_in_messages()
    {
        ValidationMessages.Language = MessageLanguage.Japanese;
        ValidationMessages.SetTemplate(MessageId.Duplicate, "{column} の値 {key} が重複しています");

        var errors = RunRows(v => { v.UniqueKey(x => x.Code); v.NotEmpty(x => x.Name); },
            new Row { Id = 1, Code = "a" }, new Row { Id = 2, Code = "a", Name = "" });

        Assert.Equal(new[] { "Code の値 a が重複しています", "Name が空" }, errors);
    }

    [Fact]
    public void A_template_with_an_unknown_placeholder_is_rejected()
    {
        var ex = Assert.Throws<ArgumentException>(() => ValidationMessages.SetTemplate(MessageId.MinMax, "{column} {minimum}"));
        Assert.Contains("{minimum}", ex.Message);
        Assert.Contains("{min}", ex.Message);
        Assert.Throws<ArgumentException>(() => ValidationMessages.SetTemplate(MessageId.MinMax, "{column"));
    }

    [Fact]
    public void A_formatter_gets_the_id_and_the_values()
    {
        ValidationMessages.Formatter = (id, args) => id == MessageId.ReferenceMissing
            ? $"E{(int)id:000} {args["table"]}:{args["key"]} ({args["column"]})"
            : null;   // falls back to the built-in message

        var errors = RunRows(v => { v.Reference(x => x.Value, (Event e) => e.Id); v.Positive(x => x.Value); },
            new Row { Id = 1, Value = 0 }, new Row { Id = 2, Value = 7 });

        Assert.Equal(new[] { "E019 Event:0 (Value)", "Value must be greater than 0 (value: 0)", "E019 Event:7 (Value)" }, errors);
    }

    [Fact]
    public void Every_message_id_lists_its_placeholders()
    {
        foreach (MessageId id in Enum.GetValues(typeof(MessageId)))
            Assert.NotEmpty(ValidationMessages.PlaceholdersOf(id));
    }

    [Fact]
    public void Templates_get_the_values_of_table_wide_rules()
    {
        ValidationMessages.SetTemplate(MessageId.SequenceBroken, "{sequence}: {start} から欠番 [{missing}]");
        var errors = RunRows(v => v.SequenceCoverage(x => x.Value), new Row { Id = 1, Value = 1 }, new Row { Id = 2, Value = 4 });
        Assert.Equal(new[] { "Value: 1 から欠番 [2..3]" }, errors);
    }
}
