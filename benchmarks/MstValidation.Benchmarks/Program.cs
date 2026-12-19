// Compares MstValidation rules with no rules, hand-written checks, and MasterMemory's own features.
//
//   dotnet run -c Release --project benchmarks/MstValidation.Benchmarks -- --filter '*'
//   dotnet run -c Release --project benchmarks/MstValidation.Benchmarks -- --filter '*Reference*'
//
// Only MemoryDatabase.Validate() is measured. The database is rebuilt for every iteration (IterationSetup),
// so one-time work such as building reference indexes is included in the measurement.
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using MasterMemory;
using MessagePack;
using MstValidation;
using MstValidation.Benchmarks;

BenchmarkSwitcher.FromAssembly(typeof(Rules).Assembly).Run(args);

namespace MstValidation.Benchmarks
{
    // the rule under test is plugged in per benchmark
    public static class Rules
    {
        public static Action<IValidator<Child>> Child = _ => { };
    }

    [MemoryTable("parent"), MessagePackObject(true)]
    public record Parent
    {
        [PrimaryKey] public int Id { get; set; }
        public DateTime StartAt { get; set; }
        public DateTime EndAt { get; set; }
    }

    [MemoryTable("child"), MessagePackObject(true)]
    public record Child : IValidatable<Child>
    {
        [PrimaryKey] public int Id { get; set; }
        public int ParentId { get; set; }
        public int Level { get; set; }
        public int Hp { get; set; }
        public long Exp { get; set; }

        void IValidatable<Child>.Validate(IValidator<Child> v) => Rules.Child(v);
    }

    public abstract class BenchBase
    {
        /// <summary>Rows in the child table. The parent table always has 1000 rows.</summary>
        [Params(10_000, 100_000)]
        public int Rows;

        const int Parents = 1000;
        byte[] _bin = Array.Empty<byte>();
        MemoryDatabase _db = null!;

        [GlobalSetup]
        public void GlobalSetup()
        {
            var parents = Enumerable.Range(1, Parents)
                .Select(i => new Parent { Id = i, StartAt = new DateTime(2026, 1, 1), EndAt = new DateTime(2027, 1, 1) })
                .ToArray();
            var perParent = Rows / Parents;
            var children = Enumerable.Range(0, Rows).Select(i => new Child
            {
                Id = i + 1,
                ParentId = i / perParent + 1,
                Level = i % perParent + 1,
                Hp = 100,
                Exp = (i % perParent) * 100L,
            }).ToArray();
            _bin = new DatabaseBuilder().Append(parents).Append(children).Build();
        }

        [IterationSetup]
        public void IterationSetup() => _db = new MemoryDatabase(_bin);

        protected int Validate(Action<IValidator<Child>> rule)
        {
            Rules.Child = rule;
            return _db.Validate().FailedResults.Count;
        }
    }

    /// <summary>Row rules: overhead compared with a hand-written v.Validate.</summary>
    [MemoryDiagnoser]
    public class RowRuleBench : BenchBase
    {
        [Benchmark(Baseline = true)]
        public int NoRules() => Validate(_ => { });

        [Benchmark]
        public int HandWritten_Range() => Validate(v => v.Validate(x => 1 <= x.Hp && x.Hp <= 99999, "Hp must be in 1..99999"));

        [Benchmark]
        public int MstValidation_MinMax() => Validate(v => v.MinMax(x => x.Hp, 1, 99999));
    }

    /// <summary>References: MasterMemory's Exists versus Reference, which reuses an index.</summary>
    [MemoryDiagnoser]
    public class ReferenceBench : BenchBase
    {
        [Benchmark(Baseline = true)]
        public int MasterMemory_Exists() =>
            Validate(v => v.GetReferenceSet<Parent>().Exists(x => x.ParentId, p => p.Id));

        [Benchmark]
        public int MstValidation_Reference() => Validate(v => v.Reference(x => x.ParentId, (Parent p) => p.Id));

        [Benchmark]
        public int MstValidation_ThreeReferenceRules_SharedIndex() => Validate(v =>
        {
            v.Reference(x => x.ParentId, (Parent p) => p.Id);
            v.Reference(x => x.ParentId, (Parent p) => p.Id, optional: true);
            v.GetReferenceIndex((Parent p) => p.Id);
        });
    }

    /// <summary>Table-wide rules: MasterMemory's Unique versus UniqueKey.</summary>
    [MemoryDiagnoser]
    public class TableWideBench : BenchBase
    {
        [Benchmark(Baseline = true)]
        public int MasterMemory_Unique() => Validate(v => v.TableRules(set => set.Unique(x => (x.ParentId, x.Level), "duplicated")));

        [Benchmark]
        public int MstValidation_UniqueKey() => Validate(v => v.UniqueKey(x => (x.ParentId, x.Level)));

        [Benchmark]
        public int MstValidation_LevelTable_ThreeRules() => Validate(v =>
        {
            v.SequenceCoverageInGroup(x => x.ParentId, x => x.Level);
            v.StartValueInGroup(x => x.ParentId, x => x.Level, x => x.Exp, 0L);
            v.IncreasingInGroup(x => x.ParentId, x => x.Level, x => x.Exp);
        });
    }
}
