# MstValidation

[English](README.md)

モバイルゲームのマスタデータ向けに、[MasterMemory](https://github.com/Cysharp/MasterMemory) の `IValidator<T>` に生やす検査ルール集。
依存は MasterMemory だけ。テーブルごとに手で書いている `v.Validate(...)` を、拡張メソッド 1 行に置き換える。

```csharp
// 起動時に 1 回：期間の列を登録する（テーブルの型は変えない）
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
        v.Period();                                                     // 開始 < 終了
        v.Reference(x => x.EventId, (MstEvent e) => e.Id, optional: true);
        v.PeriodWithinReference(x => x.EventId, (MstEvent e) => e.Id);  // イベントの期間内
        v.PeriodNotOverlappingInGroup(x => x.SlotId);                   // 同じ枠で重ならない
        v.MaxLength(x => x.Description, 40);
        v.TmpRichText(x => x.Description, allowed: AllowedTags);        // TextMeshPro のリッチテキスト
    }

    static readonly string[] AllowedTags = { "b", "color", "br" };
}
```

エラーは問題のある行に記録され、メッセージには実際の値が入る（`ValidationMessages.Language = MessageLanguage.Japanese` のとき）。

```
MstGacha - 期間 2026/12/11 00:00..2026/12/21 00:00 が MstEvent(1) の期間 2026/12/01 00:00..2026/12/15 00:00 に収まっていない, PK(Id) = 3
MstGacha - SlotId=1 の中で期間 2026/12/11 00:00..2026/12/21 00:00 が 期間 2026/12/08 00:00..2026/12/15 00:00 と重なる, PK(Id) = 3
MstGachaLot - GachaId=2 の Weight の合計が 10000 ではない (合計: 9000), PK(Id) = 3
MstCharacterLevel - CharacterId=1 の Level が 1 からの連番になっていない (抜け: 3), PK(Id) = 1
```

## 特徴

- **ゲームのマスタ向けのルールがそろっている**：参照、期間、連番、ガチャの重み、万分率、TextMeshPro のリッチテキスト、URL など。
- **速い**：参照テーブルは検証 1 回につき 1 回だけ索引を作り、行ごとには走査しない。
  大きなテーブルでは、MasterMemory 標準の `Exists` よりはるかに速い（[速度](#速度) を参照）。
- **テーブル全体のルールを何個並べてもよい**：`CallOnce()` を使わないので 2 つ目以降が黙ってスキップされることがなく、エラーは問題のある行に付く。
- **列名はラムダ式から取る**：`v.MinMax(x => x.Hp, 1, 99999)` は `Hp は 1..99999 (値: 0)` と報告する。
- **エラーメッセージを規約に合わせられる**：英語と日本語を内蔵。どのメッセージもテンプレートか関数で差し替えられる。
- **MasterMemory 3.x と 4.x に対応。**

## インストール

```bash
dotnet add package MstValidation
```

利用側のプロジェクトでも MasterMemory を直接参照する（ソースジェネレーターは利用側で動く）。

### 動作環境

- MasterMemory 3.0.1 以降（3.x と 4.x。3.0.1、3.0.4、4.0.0 でテスト済み）。3.0.0 は nuget.org から復元できない。
- netstandard2.1（.NET 6 以降、Unity 2022.3 以降）
- 列名は C# 10 の `CallerArgumentExpression` でラムダ式から取る。
  Unity（C# 9）でコンパイルされる場所で使うときは、`name:` で列名を渡す（渡さないと「(name 未指定)」になる）。
  CI や .NET のツールで検証するなら気にしなくてよい。

## ルール一覧

### 行単位

| メソッド | 検査内容 |
|---|---|
| `NotEmpty(x => x.Col)` | null・空・空白だけでない |
| `Positive(x => x.Col)` | 0 より大きい |
| `NonNegative(x => x.Col)` | 0 以上 |
| `MinMax(x => x.Col, min, max)` | min 以上 max 以下 |
| `MultipleOf(x => x.Col, n)` | n の倍数（価格が 10 の倍数など） |
| `PerMyriad(x => x.Col)` | 万分率（0 以上 10000 以下） |
| `Finite(x => x.Col)` | 有限の値（double・float の NaN と無限大を弾く） |
| `PositiveFinite(x => x.Col)` | 0 より大きい有限の値（倍率、速度など） |
| `IsDefinedEnum(x => x.Col)` | enum の定義済みの値（`(Rarity)99` などを弾く） |
| `MaxLength(x => x.Col, max)` | max 文字以内（絵文字は 1 文字） |
| `Url(x => x.Col)` | http/https の絶対 URL。`schemes:`、`allowEmpty:` で変更できる |
| `IsDateTimeFormat(x => x.Col, format)` | 文字列が日時書式に一致（string の列向け） |
| `IsBoolText(x => x.Col)` | 文字列が true/false/0/1（string の列向け） |

### テキストのタグ

| メソッド | 検査内容 |
|---|---|
| `TmpRichText(x => x.Col, allowed:)` | TextMeshPro のリッチテキストとして正しい。対応タグだけ、`<#ff0000>` の省略形、`<noparse>`、閉じなくてよい `<br>` や `<sprite>` に対応。`allowed:` でさらに絞れる |
| `NoRichTextTags(x => x.Col)` | TextMeshPro のタグが入っていない（キャラ名など装飾不可の列向け。`1 < 2` のようなタグでない `<` は問題にしない） |
| `TextTags(x => x.Col, allowed:, selfClosing:)` | タグが入れ子の順に閉じている、許可したタグだけ（任意のタグの組で使える） |

### 参照

| メソッド | 検査内容 |
|---|---|
| `Reference(x => x.FkId, (TRef r) => r.Id, optional:)` | 参照先が存在する。`optional: true` なら 0・null・空文字は「参照なし」 |
| `GetReferenceIndex((TRef r) => r.Id)` | 参照先の「キー → 行」の索引。独自ルールを書くとき用 |

### 期間

期間のルールには、テーブルの開始と終了がどの列かを 1 回だけ教える。方法は 2 つ。

- **`PeriodColumns.Register`（テーブルを変えない）**：ツールが生成するテーブル向け。
  ```csharp
  // 起動時、検証の前に 1 回
  PeriodColumns.Register<MstEvent>(x => x.StartTime, x => x.EndTime);   // EndTime は DateTime か DateTime?（null は無期限）
  ```
- **テーブルに `IHasPeriod` を明示的に実装する**：
  ```csharp
  TimeRange IHasPeriod.Period => new(StartAt, EndAt);
  ```
  明示的なインターフェイス実装は public ではないので、MessagePack はシリアライズしない。
  `[MessagePackObject(true)]` でも `[MessagePackObject]` + `[Key]` でも同じ（テストで確認している）。

両方あるときは登録を優先する。どちらも無いテーブルでルールを使うと、登録のしかたを書いた例外を投げる。

| メソッド | 検査内容 |
|---|---|
| `Period()` | 開始 < 終了（無期限は可） |
| `NoEndTime()` | 無期限の表し方が統一されている（2090 年以降で、決めた値以外をエラー） |
| `PeriodWithinReference(x => x.FkId, (TRef r) => r.Id)` | 子の期間が親の期間に収まる |
| `StartBeforeReferenceEnd(x => x.FkId, (TRef r) => r.Id)` | 子の開始が親の終了より前（子の終了は延びてよい） |
| `PeriodNotOverlapping()` | テーブル全体で期間が重ならない |
| `PeriodNotOverlappingInGroup(x => x.Group)` | グループ内で期間が重ならない |

### テーブル全体

| メソッド | 検査内容 |
|---|---|
| `UniqueKey(x => x.Col)` / `UniqueKey(x => (x.A, x.B))` | キーが重複しない。複合キーはタプル（MasterMemory 標準の `Unique` はタプルを書けない） |
| `SequenceCoverage(x => x.Seq, start:)` | 連番が start から欠けずに揃う |
| `SequenceCoverageInGroup(x => x.Group, x => x.Seq, start:)` | グループごとに連番が揃う（キャラごとの Lv 1..N など） |
| `SumInGroup(x => x.Group, x => x.Value, expected)` | グループごとの合計（ガチャの重みの合計 10000 など） |
| `StartValueInGroup(x => x.Group, x => x.Seq, x => x.Value, expected)` | グループの先頭の行の値（Lv1 の必要経験値が 0 など） |
| `IncreasingInGroup(x => x.Group, x => x.Seq, x => x.Value, strict:)` | 連番の順に値が増える（レベルが上がるほど必要経験値が増えるなど）。`strict: false` なら同じ値は可 |
| `TableRules(set => ...)` | MasterMemory 標準の `Unique`、`Sequential` などを 1 回だけまとめて実行する |

レベル表は 3 つのルールを組み合わせて検査する。

```csharp
v.SequenceCoverageInGroup(x => x.CharacterId, x => x.Level);                    // Lv 1..N が揃っている
v.StartValueInGroup(x => x.CharacterId, x => x.Level, x => x.RequiredExp, 0L);  // Lv1 の必要経験値は 0
v.IncreasingInGroup(x => x.CharacterId, x => x.Level, x => x.RequiredExp);      // レベル順に増える
```

## 設定

どちらも起動時、検証の前に 1 回だけ設定する。

### メッセージ

内蔵の言語を選ぶ：

```csharp
ValidationMessages.Language = MessageLanguage.Japanese;   // 既定は English
```

プロジェクトの規約に合わせて差し替える。メッセージごとに `MessageId` と名前付きの値がある。

```csharp
// 1 つずつテンプレートで。{{ と }} は波かっこそのもの
ValidationMessages.SetTemplate(MessageId.MinMax, "[{column}] は {min}〜{max} で入力してください (現在値: {value})");
ValidationMessages.SetTemplate(MessageId.ReferenceMissing, "{table} に ID {key} が存在しません ({column})");

// まとめて（ファイルから読み込むなど）
ValidationMessages.SetTemplates(myTemplates);

// すべて自分で組み立てる。null を返すとテンプレートか内蔵のメッセージを使う
ValidationMessages.Formatter = (id, args) => $"E{(int)id:000}: {args["column"]}";
```

- `SetTemplate` は、そのメッセージに無い名前をテンプレートが使うと例外を投げる。書き間違いは起動時に分かる。
- 使える名前は `ValidationMessages.PlaceholdersOf(id)` で取れる。`MessageId` の各メンバーのドキュメントコメントにも書いてある。
- `MessageId` の数値は今後も変えないので、エラーコードとして使える。
- `{value}` は行の値。日時は `yyyy/MM/dd HH:mm:ss`、数値はカルチャに依存しない書式で入る。

| MessageId | 使える名前 |
|---|---|
| `Empty` | column |
| `Positive`, `NonNegative`, `PerMyriad`, `Finite`, `PositiveFinite`, `BoolText` | column, value |
| `MinMax` | column, min, max, value |
| `MultipleOf` | column, divisor, value |
| `EnumUndefined` | column, enum, value |
| `MaxLength` | column, max, length, value |
| `DateTimeFormat` | column, format, value |
| `Url` | column, schemes, value |
| `InvalidTags` | column, problem, value（problem は下の 4 つのどれか） |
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
| `SequenceBroken` / `SequenceBrokenInGroup` | sequence, start, missing, below / これに group, groupKey |
| `SumMismatch` | group, groupKey, column, expected, sum |
| `StartValueMismatch` | group, groupKey, sequence, first, column, expected, value |
| `NotIncreasing` | group, groupKey, column, sequence, previousSequence, previous, currentSequence, current |

### 期間の解釈（`PeriodPolicy`）

期間系のルールはすべて `PeriodPolicy.Default` の解釈で判定する。テーブルやルールごとに解釈がずれない。

```csharp
PeriodPolicy.Default = new PeriodPolicy
{
    EndInclusive = false,                                              // [開始, 終了) の半開区間（既定）
    OpenEndValues = new[] { new DateTime(2099, 12, 31, 23, 59, 59) },  // 無期限を表す値（null は常に無期限）
    SuspiciousAfter = new DateTime(2090, 1, 1),                        // NoEndTime の判定の境目
};
```

| 設定 | 既定値 | 意味 |
|---|---|---|
| `EndInclusive` | false | false: `[開始, 終了)`。A の終了 == B の開始 は重なりではない。true: `[開始, 終了]` |
| `OpenEndValues` | `DateTime.MaxValue` | 無期限を表す終了日時。null は常に無期限 |
| `SuspiciousAfter` | 2090/01/01 | これ以降の終了日時で OpenEndValues に無いものを、NoEndTime がエラーにする |

ルールごとに別の解釈を使うときは `policy:` 引数で渡す。

## 速度

- 参照テーブルの「キー → 行」の索引は、検証 1 回につき「参照テーブル × キー列」ごとに 1 回だけ作り、各行は O(1) で引く。
- 索引は全ルール・全テーブルで共有する。MstGacha の `Reference` と `PeriodWithinReference`、MstGachaLot の `Reference` が、どれも `(MstEvent e) => e.Id` を使うなら、MstEvent の走査は 1 回だけ。
  キー列はラムダ式の文字列から取るので、`e => e.Id` と `(MstEvent e) => e.Id` は同じ索引になる。
- 重複、重なり、連番、合計などテーブル全体の判定も、検証 1 回につき 1 回だけ計算する。
- DB を作り直すと、索引と判定も作り直される（古い結果は使わない）。
- 行単位のルールは、通った行ではメモリを確保しない。行ごとにラムダ式を作らず、列名とメッセージはエラーのときだけ組み立てる。
  テーブル全体と参照のルールが行ごとに確保するのは、MasterMemory 自身の `GetTableSet()` / `GetReferenceSet()` が 1 行につき 1 回確保する分だけ（どちらもテストで確認している）。

ベンチマーク（`benchmarks/MstValidation.Benchmarks`、BenchmarkDotNet ShortRun、Intel Core i7-14700K、.NET 8。計測ごとに DB を作り直し、`Validate()` の時間を測る）：

| ベンチマーク（10 万行） | 平均時間 | 確保したメモリ |
|---|---:|---:|
| ルールなし（基準） | 1.9 ms | 6.1 MB |
| 手書きの `v.Validate(x => 1 <= x.Hp && x.Hp <= 99999, ...)` | 2.2 ms | 6.1 MB |
| `MinMax(x => x.Hp, 1, 99999)` | 4.1 ms | 6.1 MB |
| MasterMemory の `GetReferenceSet().Exists(...)` | 3,248 ms | 8,758 MB |
| `Reference(...)` | 32 ms | 11.5 MB |
| 索引を共有する参照ルール 3 つ | 15 ms | 11.5 MB |
| MasterMemory の `Unique(...)` | 6.5 ms | 11.9 MB |
| `UniqueKey(x => (x.ParentId, x.Level))` | 25 ms | 16.4 MB |
| レベル表：連番 + 開始値 + 増加 | 47 ms | 27.8 MB |

`Exists` は行ごとに参照テーブルを走査するので、時間は「行数 × 参照先の行数」に比例する。`Reference` は行数にだけ比例する。
ShortRun（3 回計測）の値なので、小さい値は目安として見ること。

`samples/Sample` のテーブル（`perf`）で、20 万行のレベル表を 6 ルール（参照、複合ユニーク、連番、開始値、増加、範囲）で検証して約 0.5 秒。

```bash
dotnet run -c Release --project benchmarks/MstValidation.Benchmarks -- --filter '*'
```

## 注意点

- **テーブル全体のルールは何個並べてもよい。** このパッケージのルールは `IValidator.CallOnce()` を使わない。
  `CallOnce()` は 1 回の検証で最初の呼び出しにしか true を返さないので、自分で `if (v.CallOnce())` を 2 か所に書くと、2 つ目が黙ってスキップされる。
  MasterMemory 標準の `Unique` などを使うときは `TableRules` 1 か所にまとめる。
- **参照系の期間ルールは、親が見つからないときは何もしない。** 参照切れは `Reference` で検査する（同じミスでエラーが 2 件出ないように）。
- **セレクターで変数をキャプチャしない。** テーブル全体の判定はラムダ式ごとにキャッシュするので、キャプチャすると行ごとに別のラムダ式になり、キャッシュが効かない。
- **`IsDateTimeFormat` と `IsBoolText` は string の列向け。** `DateTime` や `bool` の列は、IValidator に届く前に変換が済んでいる。
- **`TmpRichText` は TextMeshPro より厳しい。** TextMeshPro は `<b>` を閉じなくても表示できるが、このルールは閉じ忘れとしてエラーにする。
- 現在の行は、`IValidator.Validate` に行を捕まえる述語を渡して取り出している（`IValidator` に公開された API が無いため）。
  MasterMemory 3.0.1、3.0.4、4.0.0 で確認済み。MasterMemory を上げたらテストを回すこと。

## ビルドとテスト

```bash
dotnet test                                     # 単体テスト（MasterMemory 4.0.0）
dotnet test -p:MasterMemoryVersion=3.0.4        # 別の MasterMemory でテスト
dotnet pack src/MstValidation -c Release        # artifacts/MstValidation.<version>.nupkg を作る
```

## サンプル

`samples/Sample` は、パッケージを NuGet として（`../artifacts` をローカルのフィードにして）読み込む例。
イベント、ガチャ、ガチャの排出、キャラ、キャラのレベルのマスタに、わざと不正な値を混ぜて検証する。

```bash
dotnet pack src/MstValidation -c Release
cd samples/Sample
dotnet run | sed '/^\s*$/d' > actual.txt && diff expected.txt actual.txt && echo OK
dotnet run -- ja                     # 日本語のメッセージ（expected.ja.txt と比べる）
dotnet run -c Release -- perf        # 20 万行での検証時間
```

## ライセンス

MIT
