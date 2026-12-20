# MstValidation

[日本語](https://github.com/ryuchan00/MstValidation/blob/main/README.ja.md)

Reusable validation rules for [MasterMemory](https://github.com/Cysharp/MasterMemory)'s `IValidator<T>`, made for mobile game master data.
It depends only on MasterMemory. Each check you used to write by hand with `v.Validate(...)` becomes one extension method call.

```csharp
// once at startup: which columns hold the period (the table type is not changed)
PeriodColumns.Register<MstGacha>(x => x.StartAt, x => x.EndAt);

[MemoryTable("mst_gacha"), MessagePackObject(true)]
public record MstGacha : IValidatable<MstGacha>
{
    [PrimaryKey] public int Id { get; set; }
    public int EventId { get; set; }
    public int SlotId { get; set; }
    public string Description { get; set; } = "";
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }

    void IValidatable<MstGacha>.Validate(IValidator<MstGacha> v)
    {
        v.Period();                                                     // start < end
        v.Reference(x => x.EventId, (MstEvent e) => e.Id, optional: true);
        v.PeriodWithinReference(x => x.EventId, (MstEvent e) => e.Id);  // within its event
        v.PeriodNotOverlappingInGroup(x => x.SlotId);                   // no overlap in the same slot
        v.MaxLength(x => x.Description, 40);
        v.TmpRichText(x => x.Description, allowed: AllowedTags);        // TextMeshPro rich text
    }

    static readonly string[] AllowedTags = { "b", "color", "br" };
}
```

Errors are recorded on the offending row, with the actual values in the message:

```
MstGacha - period 2026/12/11 00:00..2026/12/21 00:00 is not within the period 2026/12/01 00:00..2026/12/15 00:00 of MstEvent(1), PK(Id) = 3
MstGacha - in SlotId=1, period 2026/12/11 00:00..2026/12/21 00:00 overlaps period 2026/12/08 00:00..2026/12/15 00:00, PK(Id) = 3
MstGachaLot - GachaId=2: the sum of Weight is not 10000 (sum: 9000), PK(Id) = 3
MstCharacterLevel - CharacterId=1: Level is not a continuous sequence from 1 (missing: 3), PK(Id) = 1
```

## Features

- **Ready-made rules for game master data**: references, periods, sequences, gacha weights, per-myriad rates, TextMeshPro rich text, URLs, and more.
- **Fast**: referenced tables are indexed once per validation and never scanned per row.
  `Reference` is far faster than MasterMemory's `Exists` on large tables (see [Performance](#performance)).
- **Table-wide rules that just work**: write as many as you like; they do not use `CallOnce()`, and errors land on the right row.
- **Column names from your lambdas**: `v.MinMax(x => x.Hp, 1, 99999)` reports `Hp must be in 1..99999 (value: 0)`.
- **Messages your way**: English or Japanese built in, or replace any message with your own template or formatter.
- **MasterMemory 3.x and 4.x.**

## Install

```bash
dotnet add package MstValidation
```

Your project must reference MasterMemory itself (the source generator runs in your project).

### Requirements

- MasterMemory 3.0.1 or later (3.x and 4.x; tested with 3.0.1, 3.0.4 and 4.0.0). 3.0.0 cannot be restored from nuget.org.
- netstandard2.1 (.NET 6 or later, Unity 2022.3 or later)
- Column names are taken from lambdas with C# 10's `CallerArgumentExpression`.
  If the rules are compiled by Unity (C# 9), pass the column name with `name:`; otherwise messages show "(name not specified)".
  This does not matter if you validate in CI or a .NET tool.

## Rules

### Row rules

| Method | Checks |
|---|---|
| `NotEmpty(x => x.Col)` | not null, empty or whitespace |
| `Positive(x => x.Col)` | greater than 0 |
| `NonNegative(x => x.Col)` | 0 or greater |
| `MinMax(x => x.Col, min, max)` | between min and max, inclusive |
| `MultipleOf(x => x.Col, n)` | a multiple of n (e.g. prices in steps of 10) |
| `PerMyriad(x => x.Col)` | a per-myriad value, 0..10000 |
| `Finite(x => x.Col)` | finite (rejects NaN and infinity of double and float) |
| `PositiveFinite(x => x.Col)` | finite and greater than 0 (multipliers, speeds) |
| `IsDefinedEnum(x => x.Col)` | a defined enum member (rejects `(Rarity)99`) |
| `MaxLength(x => x.Col, max)` | at most max characters (an emoji counts as one) |
| `Url(x => x.Col)` | an absolute http/https URL; change with `schemes:` and `allowEmpty:` |
| `IsDateTimeFormat(x => x.Col, format)` | a string in the date-time format (for string columns) |
| `IsBoolText(x => x.Col)` | a string true/false/0/1 (for string columns) |

### Text tags

| Method | Checks |
|---|---|
| `TmpRichText(x => x.Col, allowed:)` | valid TextMeshPro rich text: supported tags only, `<#ff0000>` shorthand, `<noparse>`, tags that need no closing (`<br>`, `<sprite>`). `allowed:` narrows the tags further |
| `NoRichTextTags(x => x.Col)` | no TextMeshPro tags (for names and other undecorated text; a `<` that is not a tag, as in `1 < 2`, is fine) |
| `TextTags(x => x.Col, allowed:, selfClosing:)` | tags are closed in nesting order and only allowed tags are used (for any tag set) |

### References

| Method | Checks |
|---|---|
| `Reference(x => x.FkId, (TRef r) => r.Id, optional:)` | the referenced row exists. With `optional: true`, 0, null and "" mean "no reference" |
| `GetReferenceIndex((TRef r) => r.Id)` | the "key → row" index of a referenced table, for your own rules |

### Periods

The period rules need to know which columns hold a table's start and end. Tell them once, in one of two ways:

- **`PeriodColumns.Register` (no change to the table)**: for tables written by a generator.
  ```csharp
  // once at startup, before validation
  PeriodColumns.Register<MstEvent>(x => x.StartTime, x => x.EndTime);   // EndTime: DateTime or DateTime? (null = open-ended)
  ```
- **Implement `IHasPeriod`** in the table, explicitly:
  ```csharp
  TimeRange IHasPeriod.Period => new(StartAt, EndAt);
  ```
  An explicit interface implementation is not public, so MessagePack does not serialize it,
  with either `[MessagePackObject(true)]` or `[MessagePackObject]` + `[Key]` (covered by tests).

A registration takes precedence over `IHasPeriod`. A rule on a table with neither throws an exception that says how to register.

| Method | Checks |
|---|---|
| `Period()` | start < end (open-ended is fine) |
| `NoEndTime()` | open-ended periods are written the agreed way (ends after 2090 that are not the agreed value are errors) |
| `PeriodWithinReference(x => x.FkId, (TRef r) => r.Id)` | the child's period is within the parent's |
| `StartBeforeReferenceEnd(x => x.FkId, (TRef r) => r.Id)` | the child starts before the parent ends (the child may end later) |
| `PeriodNotOverlapping()` | no two periods overlap in the table |
| `PeriodNotOverlappingInGroup(x => x.Group)` | no two periods overlap in a group |

### Table-wide rules

| Method | Checks |
|---|---|
| `UniqueKey(x => x.Col)` / `UniqueKey(x => (x.A, x.B))` | the key is unique; composite keys as tuples (MasterMemory's `Unique` cannot take a tuple) |
| `SequenceCoverage(x => x.Seq, start:)` | a continuous sequence from start, no gaps |
| `SequenceCoverageInGroup(x => x.Group, x => x.Seq, start:)` | a continuous sequence in each group (levels 1..N per character) |
| `SumInGroup(x => x.Group, x => x.Value, expected)` | the sum in each group (gacha weights add up to 10000) |
| `StartValueInGroup(x => x.Group, x => x.Seq, x => x.Value, expected)` | the value on the first row of each group (required exp at level 1 is 0) |
| `IncreasingInGroup(x => x.Group, x => x.Seq, x => x.Value, strict:)` | the value grows in sequence order (required exp grows with level); `strict: false` allows equal values |
| `TableRules(set => ...)` | runs MasterMemory's own `Unique`, `Sequential` and so on exactly once |

A level table, for example, combines three rules:

```csharp
v.SequenceCoverageInGroup(x => x.CharacterId, x => x.Level);                    // levels 1..N exist
v.StartValueInGroup(x => x.CharacterId, x => x.Level, x => x.RequiredExp, 0L);  // level 1 needs 0 exp
v.IncreasingInGroup(x => x.CharacterId, x => x.Level, x => x.RequiredExp);      // exp grows with level
```

## Settings

Set these once at startup, before validation.

### Messages

Pick the built-in language:

```csharp
ValidationMessages.Language = MessageLanguage.Japanese;   // default: English
```

Or replace messages to match your project's conventions. Each message has a `MessageId` and named values:

```csharp
// one message, as a template; {{ and }} are literal braces
ValidationMessages.SetTemplate(MessageId.MinMax, "[{column}] must be {min} to {max} (current: {value})");
ValidationMessages.SetTemplate(MessageId.ReferenceMissing, "{table} with id {key} not found ({column})");

// or many at once, e.g. loaded from a file
ValidationMessages.SetTemplates(myTemplates);

// or full control; return null to fall back to the template or the built-in message
ValidationMessages.Formatter = (id, args) => $"E{(int)id:000}: {args["column"]}";
```

- `SetTemplate` throws when the template uses a name the message does not offer, so typos are caught at startup.
- `ValidationMessages.PlaceholdersOf(id)` lists the names; they are also in the doc comment of each `MessageId` member.
- The `MessageId` numbers never change, so they can be used as error codes.
- `{value}` is the row's value. Dates are written as `yyyy/MM/dd HH:mm:ss`, numbers in the invariant culture.

| MessageId | Placeholders |
|---|---|
| `Empty` | column |
| `Positive`, `NonNegative`, `PerMyriad`, `Finite`, `PositiveFinite`, `BoolText` | column, value |
| `MinMax` | column, min, max, value |
| `MultipleOf` | column, divisor, value |
| `EnumUndefined` | column, enum, value |
| `MaxLength` | column, max, length, value |
| `DateTimeFormat` | column, format, value |
| `Url` | column, schemes, value |
| `InvalidTags` | column, problem, value (problem is one of the four below) |
| `TagNotAllowed`, `TagNotOpened` | tag |
| `TagMismatch` | open, close |
| `TagNotClosed` | tags |
| `RichTextTag` | column, tag, value |
| `ReferenceMissing` | column, key, table |
| `PeriodInvalid` | period, start, end |
| `NoEndTime` | end, openEnds |
| `PeriodNotWithin` | period, table, key, referencePeriod |
| `StartNotBeforeEnd` | start, table, key, referencePeriod |
| `Overlap` / `OverlapInGroup` | period, other / group, groupKey, period, other |
| `Duplicate` | column, key |
| `SequenceBroken` / `SequenceBrokenInGroup` | sequence, start, missing, below / with group, groupKey |
| `SumMismatch` | group, groupKey, column, expected, sum |
| `StartValueMismatch` | group, groupKey, sequence, first, column, expected, value |
| `NotIncreasing` | group, groupKey, column, sequence, previousSequence, previous, currentSequence, current |

### Periods (`PeriodPolicy`)

Every period rule uses `PeriodPolicy.Default`, so tables and rules never interpret periods differently.

```csharp
PeriodPolicy.Default = new PeriodPolicy
{
    EndInclusive = false,                                              // half-open [start, end) (default)
    OpenEndValues = new[] { new DateTime(2099, 12, 31, 23, 59, 59) },  // values that mean open-ended (null always does)
    SuspiciousAfter = new DateTime(2090, 1, 1),                        // where NoEndTime starts to suspect
};
```

| Setting | Default | Meaning |
|---|---|---|
| `EndInclusive` | false | false: `[start, end)`, so A's end == B's start is not an overlap. true: `[start, end]` |
| `OpenEndValues` | `DateTime.MaxValue` | end values that mean open-ended; null always means open-ended |
| `SuspiciousAfter` | 2090/01/01 | NoEndTime reports ends after this that are not in OpenEndValues |

Pass `policy:` to a rule to use a different interpretation there.

## Performance

- A referenced table's "key → row" index is built once per validation for each (table, key column); every row looks it up in O(1).
- The index is shared across rules and tables: `Reference` and `PeriodWithinReference` in MstGacha and `Reference` in MstGachaLot that all use `(MstEvent e) => e.Id` scan MstEvent once.
  `e => e.Id` and `(MstEvent e) => e.Id` share the index, since the key column is taken from the lambda text.
- Table-wide results (duplicates, overlaps, gaps, sums) are computed once per validation.
- Rebuilding the database rebuilds the indexes and results; stale results are never used.
- Passing rows allocate nothing in row rules: no lambdas are created per row, and names and messages are built only on failure.
  Table-wide and reference rules allocate only what MasterMemory's `GetTableSet()` / `GetReferenceSet()` themselves allocate, once per row. (Both are covered by tests.)

Benchmarks (`benchmarks/MstValidation.Benchmarks`, BenchmarkDotNet ShortRun, Intel Core i7-14700K, .NET 8; time of `Validate()` with a fresh database each iteration):

| Benchmark (100,000 rows) | Mean | Allocated |
|---|---:|---:|
| No rules (baseline) | 1.9 ms | 6.1 MB |
| Hand-written `v.Validate(x => 1 <= x.Hp && x.Hp <= 99999, ...)` | 2.2 ms | 6.1 MB |
| `MinMax(x => x.Hp, 1, 99999)` | 4.1 ms | 6.1 MB |
| MasterMemory `GetReferenceSet().Exists(...)` | 3,248 ms | 8,758 MB |
| `Reference(...)` | 32 ms | 11.5 MB |
| Three reference rules sharing one index | 15 ms | 11.5 MB |
| MasterMemory `Unique(...)` | 6.5 ms | 11.9 MB |
| `UniqueKey(x => (x.ParentId, x.Level))` | 25 ms | 16.4 MB |
| Level table: sequence + start value + increasing | 47 ms | 27.8 MB |

`Exists` scans the referenced table on every row, so its time grows with rows × referenced rows; `Reference` grows with rows only.
These are ShortRun numbers (3 iterations), so treat the small ones as rough.

With the sample tables in `samples/Sample` (`perf`), validating 200,000 level rows with six rules (reference, composite unique, sequence, start value, increasing, range) takes about 0.5 seconds.

```bash
dotnet run -c Release --project benchmarks/MstValidation.Benchmarks -- --filter '*'
```

## Notes

- **Write as many table-wide rules as you like.** The rules in this package do not use `IValidator.CallOnce()`.
  `CallOnce()` returns true only for its first call in a validation, so if you write `if (v.CallOnce())` twice yourself, the second is skipped silently.
  Put MasterMemory's own `Unique` and the like in a single `TableRules`.
- **Reference-based period rules do nothing when the parent is missing.** `Reference` reports that, so one mistake is not reported twice.
- **Do not capture variables in selectors.** Table-wide results are cached per lambda; a capturing lambda is a new one on every row and defeats the cache.
- **`IsDateTimeFormat` and `IsBoolText` are for string columns.** `DateTime` and `bool` columns are already converted before `IValidator` sees them.
- **`TmpRichText` is stricter than TextMeshPro.** TextMeshPro renders an unclosed `<b>`; this rule reports it.
- The current row is obtained by passing a capturing predicate to `IValidator.Validate`, because `IValidator` has no public API for it.
  This is verified with MasterMemory 3.0.1, 3.0.4 and 4.0.0; run the tests when you upgrade MasterMemory.

## Build and test

```bash
dotnet test                                     # unit tests (MasterMemory 4.0.0)
dotnet test -p:MasterMemoryVersion=3.0.4        # unit tests against another MasterMemory
dotnet pack src/MstValidation -c Release        # writes artifacts/MstValidation.<version>.nupkg
```

## Sample

`samples/Sample` uses the package as a NuGet package (with `../artifacts` as a local feed).
It validates events, gachas, gacha lots, characters and character levels that contain deliberate mistakes.

```bash
dotnet pack src/MstValidation -c Release
cd samples/Sample
dotnet run | sed '/^\s*$/d' > actual.txt && diff expected.txt actual.txt && echo OK
dotnet run -- ja                     # Japanese messages (compare with expected.ja.txt)
dotnet run -c Release -- perf        # time 200,000 rows
```

## License

MIT
