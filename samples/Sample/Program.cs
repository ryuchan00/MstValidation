// Loads MstValidation as a NuGet package and validates master data with deliberate mistakes.
//   dotnet run            # English messages
//   dotnet run -- ja      # Japanese messages
//   dotnet run -c Release -- perf    # time a validation of 200,000 rows
using System.Diagnostics;
using MasterMemory;
using MstValidation;
using Sample;

// Decide the period interpretation once per project (here the defaults are just spelled out).
PeriodPolicy.Default = new PeriodPolicy
{
    EndInclusive = false,                          // [start, end)
    OpenEndValues = new[] { DateTime.MaxValue },   // null and MaxValue mean open-ended
};

// Period columns of tables that do not implement IHasPeriod (e.g. generated tables).
PeriodColumns.Register<MstEvent>(x => x.StartAt, x => x.EndAt);

if (args.Contains("ja")) ValidationMessages.Language = MessageLanguage.Japanese;
if (args.Contains("perf")) { Perf(); return; }

var d = (int day) => new DateTime(2026, 12, 1).AddDays(day);

var events = new[]
{
    new MstEvent { Id = 1, Name = "Winter event", StartAt = d(0), EndAt = d(14), BannerUrl = "https://cdn.example.com/e1.png" },
    new MstEvent { Id = 2, Name = "Permanent",       StartAt = d(0), EndAt = null,  BannerUrl = "http://cdn.example.com/e2.png" },
    new MstEvent { Id = 3, Name = "New year",       StartAt = d(31), EndAt = new DateTime(2099, 12, 31), BannerUrl = "cdn.example.com/e3.png" }, // open-end written differently, invalid URL
};
var gachas = new[]
{
    new MstGacha { Id = 1, EventId = 1, SlotId = 1, StartAt = d(0), EndAt = d(7),  Description = "<color=#ff0000>Limited</color> gacha" },
    new MstGacha { Id = 2, EventId = 1, SlotId = 1, StartAt = d(7), EndAt = d(14), Description = "Second half<br>gacha" },            // only touches the previous one → OK
    new MstGacha { Id = 3, EventId = 1, SlotId = 1, StartAt = d(10), EndAt = d(20), Description = "<b>bold is not closed" },     // overlap, outside the parent, tag
    new MstGacha { Id = 4, EventId = 0, SlotId = 2, StartAt = d(0), EndAt = d(90), Description = "Permanent gacha" },               // no reference → OK
    new MstGacha { Id = 5, EventId = 9, SlotId = 3, StartAt = d(0), EndAt = d(5),  Description = "Missing event" },       // broken reference
};
var characters = new[]
{
    new MstCharacter { Id = 1, Name = "Hero",   Rarity = Rarity.SSR },
    new MstCharacter { Id = 4, Name = "<b>Warrior</b>", Rarity = Rarity.N },     // tag in the name
    new MstCharacter { Id = 2, Name = "Wizard", Rarity = (Rarity)9 },              // undefined enum value
    new MstCharacter { Id = 3, Name = "Hero",   Rarity = Rarity.R },                // duplicate name
};
var lots = new[]
{
    new MstGachaLot { Id = 1, GachaId = 1, CharacterId = 1, Weight = 3000 },
    new MstGachaLot { Id = 2, GachaId = 1, CharacterId = 2, Weight = 7000 },
    new MstGachaLot { Id = 3, GachaId = 2, CharacterId = 1, Weight = 5000 },
    new MstGachaLot { Id = 4, GachaId = 2, CharacterId = 1, Weight = 4000 },   // duplicate, sum 9000
    new MstGachaLot { Id = 5, GachaId = 3, CharacterId = 99, Weight = 10000 }, // broken character reference
};
var levels = new[]
{
    new MstCharacterLevel { Id = 1, CharacterId = 1, Level = 1, Hp = 100, RequiredExp = 0 },
    new MstCharacterLevel { Id = 2, CharacterId = 1, Level = 2, Hp = 120, RequiredExp = 100 },
    new MstCharacterLevel { Id = 3, CharacterId = 1, Level = 4, Hp = 160, RequiredExp = 80 },   // level 3 missing, exp went down
    new MstCharacterLevel { Id = 4, CharacterId = 2, Level = 1, Hp = 0, RequiredExp = 10 },     // Hp out of range, level 1 exp is not 0
};

var bin = new DatabaseBuilder()
    .Append(events).Append(gachas).Append(characters).Append(lots).Append(levels)
    .Build();
var result = new MemoryDatabase(bin).Validate();
Console.WriteLine(result.IsValidationFailed ? result.FormatFailedResults() : "OK");

static void Perf()
{
    const int Characters = 2000, LevelsPerCharacter = 100;   // 200,000 level rows
    var chars = Enumerable.Range(1, Characters).Select(i => new MstCharacter { Id = i, Name = $"c{i}", Rarity = Rarity.N }).ToArray();
    var levels = Enumerable.Range(0, Characters * LevelsPerCharacter).Select(i => new MstCharacterLevel
    {
        Id = i + 1, CharacterId = i / LevelsPerCharacter + 1, Level = i % LevelsPerCharacter + 1, Hp = 100,
        RequiredExp = (i % LevelsPerCharacter) * 100L,
    }).ToArray();

    var bin = new DatabaseBuilder().Append(chars).Append(levels).Build();
    var sw = Stopwatch.StartNew();
    var result = new MemoryDatabase(bin).Validate();
    Console.WriteLine($"{levels.Length:N0} rows (reference, composite unique, sequence, start value, increasing, range): {sw.ElapsedMilliseconds} ms, {result.FailedResults.Count} errors");
}
