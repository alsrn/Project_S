using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectS.Core.State
{
    /// <summary>
    /// 유닛의 기본 능력치. 전투 시작 시 정의에서 옮겨 적는 값이다 (불변).
    /// 최종 수치는 StatCalculator 가 이 기본값에 패시브·상태이상의 수정값을 모아 낸다 (설계서 12.4).
    /// MoveBudget: 턴당 이동 칸 수. 캐릭터 정의에 적힌 상수 기본값 (CLAUDE.md 「v3 반영 전 변경」).
    /// AttackAreaSize: 공격 범위 N — 자기 칸을 가운데에 둔 N×N 정사각형의 한 변.
    /// </summary>
    public readonly struct UnitStats
    {
        public readonly Fixed MaxHp;
        public readonly Fixed Attack;
        public readonly Fixed Defense;
        public readonly int AttackAreaSize;
        public readonly int MoveBudget;

        /// <summary>적 등급 (일반·정예·보스). 등급에 따라 다르게 듣는 효과가 쓴다 (서류처리 등). 아군은 일반.</summary>
        public readonly UnitGrade Grade;

        /// <summary>역할군 (딜러·탱커·서포터). 적 AI 의 대상 고르기가 쓴다 (탱커 가중치). 적은 기본값(딜러).</summary>
        public readonly UnitRole Role;

        public UnitStats(Fixed maxHp, Fixed attack, Fixed defense, int attackAreaSize, int moveBudget, UnitGrade grade = UnitGrade.Normal,
            UnitRole role = UnitRole.Dealer)
        {
            Grade = grade;
            Role = role;
            if (attackAreaSize < 1) throw new ArgumentOutOfRangeException(nameof(attackAreaSize), "공격 범위는 1 이상");
            if (moveBudget < 0) throw new ArgumentOutOfRangeException(nameof(moveBudget), "이동 칸 수는 0 이상");
            MaxHp = maxHp;
            Attack = attack;
            Defense = defense;
            AttackAreaSize = attackAreaSize;
            MoveBudget = moveBudget;
        }
    }

    /// <summary>적 등급 (CLAUDE.md 「v3 반영 전 변경」).</summary>
    public enum UnitGrade
    {
        Normal,
        Elite,
        Boss,
    }

    /// <summary>역할군 (CLAUDE.md 「v3 반영 전 변경」). 지금은 세 가지뿐이다.</summary>
    public enum UnitRole
    {
        Dealer,
        Tank,
        Supporter,
    }

    /// <summary>
    /// 상태이상 하나. 다른 유닛에게 남기는 표식도 상태이상으로 두고 출처 유닛 ID 를 적는다 (설계서 12.2).
    /// 한 유닛 안에서 (StatusId, Source) 가 같은 상태이상은 하나뿐이다 — 출처가 다르면 따로 센다.
    /// 값 타입이라 복사해도 공유되지 않는다. 바뀔 때는 새 값으로 교체한다 (UnitState.SetStatus).
    /// 지속 턴이 줄어드는 시점과 수정값은 상태이상 클래스(StatusBehavior)가 정한다.
    /// </summary>
    public readonly struct StatusRecord : IEquatable<StatusRecord>
    {
        public readonly string StatusId;
        public readonly UnitId Source;
        public readonly int RemainingTurns;
        public readonly int Stacks;

        /// <summary>양을 가진 상태이상의 남은 양 (보호막의 남은 흡수량). 쓰지 않으면 0.</summary>
        public readonly Fixed Amount;

        public StatusRecord(string statusId, UnitId source, int remainingTurns, int stacks = 1, Fixed amount = default)
        {
            StatusId = statusId ?? throw new ArgumentNullException(nameof(statusId));
            Source = source;
            RemainingTurns = remainingTurns;
            Stacks = stacks;
            Amount = amount;
        }

        public bool SameSlot(string statusId, UnitId source) => StatusId == statusId && Source == source;

        /// <summary>남은 턴만 바꾼 값 (스택·양은 그대로).</summary>
        public StatusRecord WithTurns(int remainingTurns) => new StatusRecord(StatusId, Source, remainingTurns, Stacks, Amount);

        /// <summary>양만 바꾼 값.</summary>
        public StatusRecord WithAmount(Fixed amount) => new StatusRecord(StatusId, Source, RemainingTurns, Stacks, amount);

        public bool Equals(StatusRecord other) =>
            StatusId == other.StatusId && Source == other.Source && RemainingTurns == other.RemainingTurns && Stacks == other.Stacks &&
            Amount == other.Amount;
        public override bool Equals(object obj) => obj is StatusRecord other && Equals(other);
        public override int GetHashCode() =>
            (StatusId?.GetHashCode() ?? 0) ^ (Source.GetHashCode() * 397) ^ (RemainingTurns * 31) ^ Stacks ^ (Amount.GetHashCode() * 17);
        public override string ToString() =>
            $"{StatusId}x{Stacks}{(Amount != Fixed.Zero ? $"[{Amount}]" : "")}({RemainingTurns}, from {Source})";
    }

    public enum PassiveValueKind
    {
        Number,
        Flag,
        Text,
    }

    /// <summary>
    /// 패시브 상태 칸의 값 (설계서 12.2). 숫자·참거짓·짧은 문자열 같은 단순 값만 담는다.
    /// 목록이나 객체 참조를 담지 않는다 — 장부 복사 때 얕은 복사 버그를 막기 위해서다.
    /// </summary>
    public readonly struct PassiveValue : IEquatable<PassiveValue>
    {
        public readonly PassiveValueKind Kind;
        public readonly Fixed Number;
        public readonly bool Flag;
        public readonly string Text;

        private PassiveValue(PassiveValueKind kind, Fixed number, bool flag, string text)
        {
            Kind = kind;
            Number = number;
            Flag = flag;
            Text = text;
        }

        public static PassiveValue OfNumber(Fixed value) => new PassiveValue(PassiveValueKind.Number, value, false, null);
        public static PassiveValue OfFlag(bool value) => new PassiveValue(PassiveValueKind.Flag, Fixed.Zero, value, null);
        public static PassiveValue OfText(string value) => new PassiveValue(PassiveValueKind.Text, Fixed.Zero, false, value);

        public bool Equals(PassiveValue other) =>
            Kind == other.Kind && Number == other.Number && Flag == other.Flag && Text == other.Text;
        public override bool Equals(object obj) => obj is PassiveValue other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 397) ^ Number.GetHashCode() ^ (Text?.GetHashCode() ?? 0);
        public override string ToString() => Kind switch
        {
            PassiveValueKind.Number => Number.ToString(),
            PassiveValueKind.Flag => Flag.ToString(),
            _ => Text ?? "",
        };
    }

    /// <summary>
    /// 유닛 기록 하나: HP·능력치·상태이상·소속 진영·패시브 상태 칸. 변경 절차의 소유자는 UnitState 다.
    /// 위치는 여기 없다 — 격자 기록(GridRecord)이 위치의 원본이다.
    /// </summary>
    public sealed class UnitRecord
    {
        private readonly List<StatusRecord> statuses;
        private readonly List<string> passiveIds;
        private readonly Dictionary<string, PassiveValue> passiveSlots;

        public UnitId Id { get; }
        public string DefinitionId { get; }
        public Team Team { get; }

        /// <summary>진영 안의 배치 순서 (설계서 12.5). 아군은 파티 슬롯 순서, 적은 스테이지 설정 순서.</summary>
        public int DeployOrder { get; }

        public UnitStats BaseStats { get; }
        public Fixed Hp { get; internal set; }
        public bool IsDefeated { get; internal set; }

        public IReadOnlyList<StatusRecord> Statuses => statuses;

        /// <summary>이 유닛이 가진 패시브의 ID. 패시브와 캐릭터의 연결 방식은 [미정] (설계서 12.1).</summary>
        public IReadOnlyList<string> PassiveIds => passiveIds;

        public IReadOnlyDictionary<string, PassiveValue> PassiveSlots => passiveSlots;

        internal UnitRecord(UnitId id, string definitionId, Team team, int deployOrder, UnitStats baseStats,
            IEnumerable<string> passiveIds)
        {
            Id = id;
            DefinitionId = definitionId ?? throw new ArgumentNullException(nameof(definitionId));
            Team = team;
            DeployOrder = deployOrder;
            BaseStats = baseStats;
            Hp = baseStats.MaxHp;
            statuses = new List<StatusRecord>();
            this.passiveIds = passiveIds?.ToList() ?? new List<string>();
            passiveSlots = new Dictionary<string, PassiveValue>();
        }

        private UnitRecord(UnitRecord source)
        {
            Id = source.Id;
            DefinitionId = source.DefinitionId;
            Team = source.Team;
            DeployOrder = source.DeployOrder;
            BaseStats = source.BaseStats;
            Hp = source.Hp;
            IsDefeated = source.IsDefeated;
            statuses = new List<StatusRecord>(source.statuses);
            passiveIds = new List<string>(source.passiveIds);
            passiveSlots = new Dictionary<string, PassiveValue>(source.passiveSlots);
        }

        internal UnitRecord Clone() => new UnitRecord(this);

        internal List<StatusRecord> MutableStatuses => statuses;
        internal List<string> MutablePassiveIds => passiveIds;
        internal Dictionary<string, PassiveValue> MutablePassiveSlots => passiveSlots;

        public override string ToString() => $"{DefinitionId}#{Id}";
    }

    /// <summary>유닛 기록 전체와 유닛 ID 발급 카운터.</summary>
    public sealed class UnitsRecord
    {
        private readonly Dictionary<UnitId, UnitRecord> units;
        private int lastIssuedId;

        internal UnitsRecord()
        {
            units = new Dictionary<UnitId, UnitRecord>();
        }

        private UnitsRecord(UnitsRecord source)
        {
            units = new Dictionary<UnitId, UnitRecord>(source.units.Count);
            foreach (var pair in source.units) units.Add(pair.Key, pair.Value.Clone());
            lastIssuedId = source.lastIssuedId;
        }

        internal UnitsRecord Clone() => new UnitsRecord(this);

        public int Count => units.Count;

        public IEnumerable<UnitRecord> All => units.Values.OrderBy(u => u.Id);

        public bool TryGet(UnitId id, out UnitRecord unit) => units.TryGetValue(id, out unit);

        public UnitRecord Get(UnitId id) =>
            units.TryGetValue(id, out var unit) ? unit : throw new KeyNotFoundException($"유닛 {id} 가 장부에 없습니다");

        /// <summary>진영 안 배치 순서대로 (설계서 12.5).</summary>
        public IEnumerable<UnitRecord> InDeployOrder(Team team) =>
            units.Values.Where(u => u.Team == team).OrderBy(u => u.DeployOrder).ThenBy(u => u.Id);

        public int NextDeployOrder(Team team) =>
            units.Values.Where(u => u.Team == team).Select(u => u.DeployOrder + 1).DefaultIfEmpty(0).Max();

        internal UnitId IssueId() => new UnitId(++lastIssuedId);

        internal void Add(UnitRecord unit) => units.Add(unit.Id, unit);
    }
}
