using MasterMemory;
using MessagePack;
using MstValidation;

namespace Sample;

public enum Rarity { N = 1, R = 2, SR = 3, SSR = 4 }

// Events (parent). Written like a generated table: no IHasPeriod, the period columns are registered in Program.cs.
[MemoryTable("mst_event"), MessagePackObject(true)]
public partial record MstEvent
{
    [PrimaryKey] public int Id { get; set; }
    public string Name { get; set; } = "";
    public DateTime StartAt { get; set; }
    public DateTime? EndAt { get; set; }                 // null = open-ended
    public string BannerUrl { get; set; } = "";
}

// The hand-written half of MstEvent: only the validation.
public partial record MstEvent : IValidatable<MstEvent>
{
    void IValidatable<MstEvent>.Validate(IValidator<MstEvent> v)
    {
        v.NotEmpty(x => x.Name);
        v.Period();
        v.NoEndTime();
        v.Url(x => x.BannerUrl);
    }
}

// Gachas (children of events)
[MemoryTable("mst_gacha"), MessagePackObject(true)]
public record MstGacha : IValidatable<MstGacha>, IHasPeriod
{
    [PrimaryKey] public int Id { get; set; }
    public int EventId { get; set; }                      // 0 = permanent (not part of an event)
    public int SlotId { get; set; }                       // slot on the gacha screen
    public string Description { get; set; } = "";
    public DateTime StartAt { get; set; }
    public DateTime EndAt { get; set; }

    TimeRange IHasPeriod.Period => new(StartAt, EndAt);

    void IValidatable<MstGacha>.Validate(IValidator<MstGacha> v)
    {
        v.Period();
        v.Reference(x => x.EventId, (MstEvent e) => e.Id, optional: true);
        v.PeriodWithinReference(x => x.EventId, (MstEvent e) => e.Id);
        v.PeriodNotOverlappingInGroup(x => x.SlotId);
        v.MaxLength(x => x.Description, 40);
        v.TmpRichText(x => x.Description, allowed: GameText.Tags);
    }
}

// Gacha lots (weights add up to 10000 per gacha)
[MemoryTable("mst_gacha_lot"), MessagePackObject(true)]
public record MstGachaLot : IValidatable<MstGachaLot>
{
    [PrimaryKey] public int Id { get; set; }
    public int GachaId { get; set; }
    public int CharacterId { get; set; }
    public int Weight { get; set; }

    void IValidatable<MstGachaLot>.Validate(IValidator<MstGachaLot> v)
    {
        v.Reference(x => x.GachaId, (MstGacha g) => g.Id);
        v.Reference(x => x.CharacterId, (MstCharacter c) => c.Id);
        v.Positive(x => x.Weight);
        v.UniqueKey(x => (x.GachaId, x.CharacterId));
        v.SumInGroup(x => x.GachaId, x => x.Weight, 10000);
    }
}

[MemoryTable("mst_character"), MessagePackObject(true)]
public record MstCharacter : IValidatable<MstCharacter>
{
    [PrimaryKey] public int Id { get; set; }
    public string Name { get; set; } = "";
    public Rarity Rarity { get; set; }

    void IValidatable<MstCharacter>.Validate(IValidator<MstCharacter> v)
    {
        v.NotEmpty(x => x.Name);
        v.MaxLength(x => x.Name, 20);
        v.NoRichTextTags(x => x.Name);       // names must not be decorated
        v.IsDefinedEnum(x => x.Rarity);
        v.UniqueKey(x => x.Name);
    }
}

// Per-level character stats (levels 1..N exist for each character)
[MemoryTable("mst_character_level"), MessagePackObject(true)]
public record MstCharacterLevel : IValidatable<MstCharacterLevel>
{
    [PrimaryKey] public int Id { get; set; }
    public int CharacterId { get; set; }
    public int Level { get; set; }
    public int Hp { get; set; }
    public long RequiredExp { get; set; }

    void IValidatable<MstCharacterLevel>.Validate(IValidator<MstCharacterLevel> v)
    {
        v.Reference(x => x.CharacterId, (MstCharacter c) => c.Id);
        v.UniqueKey(x => (x.CharacterId, x.Level));
        v.SequenceCoverageInGroup(x => x.CharacterId, x => x.Level);                    // levels 1..N exist
        v.StartValueInGroup(x => x.CharacterId, x => x.Level, x => x.RequiredExp, 0L);  // required exp at level 1 is 0
        v.IncreasingInGroup(x => x.CharacterId, x => x.Level, x => x.RequiredExp);      // grows with level
        v.MinMax(x => x.Hp, 1, 99999);
    }
}

// Project-wide conventions (kept in the project, not in the package)
public static class GameText
{
    // TextMeshPro tags allowed in descriptions
    public static readonly string[] Tags = { "b", "i", "color", "size", "br", "sprite" };
}
