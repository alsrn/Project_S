using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectS.Core.State
{
    public enum ResourceKind
    {
        /// <summary>진영 공용 자원</summary>
        Sp,
        /// <summary>유닛별·턴별 이동 횟수 (설계서 8.2)</summary>
        MoveCount,
        /// <summary>유닛별·턴별 이동 예산 (칸 수)</summary>
        MoveBudget,
    }

    /// <summary>자원 칸 하나의 주소. 공용 자원은 진영, 전용 자원은 유닛으로 구분한다.</summary>
    public readonly struct ResourceKey : IEquatable<ResourceKey>
    {
        public readonly ResourceKind Kind;
        public readonly Team Team;
        public readonly UnitId Unit;

        private ResourceKey(ResourceKind kind, Team team, UnitId unit)
        {
            Kind = kind;
            Team = team;
            Unit = unit;
        }

        public static ResourceKey ForTeam(ResourceKind kind, Team team) => new ResourceKey(kind, team, UnitId.None);
        public static ResourceKey ForUnit(ResourceKind kind, UnitId unit) => new ResourceKey(kind, Team.Neutral, unit);

        public bool Equals(ResourceKey other) => Kind == other.Kind && Team == other.Team && Unit == other.Unit;
        public override bool Equals(object obj) => obj is ResourceKey other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 397) ^ ((int)Team * 31) ^ Unit.GetHashCode();
        public override string ToString() => Unit.IsValid ? $"{Kind}[{Unit}]" : $"{Kind}[{Team}]";
    }

    /// <summary>
    /// 현재량과 예약량. 쓸 수 있는 양 = 현재량 − 예약량.
    /// 예약은 Commit 시 원본에 바로 적용되므로 예상 장부에도 그대로 보인다 (설계서 9.1).
    /// TODO: 카드 비용·이동 예산이 소수점 수정을 받게 되면(12.4) 정수 자원과의 변환 규칙을 정한다.
    /// </summary>
    public readonly struct ResourceAmount
    {
        public readonly int Current;
        public readonly int Reserved;

        public ResourceAmount(int current, int reserved)
        {
            Current = current;
            Reserved = reserved;
        }

        public int Available => Current - Reserved;

        public override string ToString() => $"{Current} (예약 {Reserved})";
    }

    /// <summary>자원 기록. 변경 절차의 소유자는 ResourceSystem 이다.</summary>
    public sealed class ResourceRecord
    {
        private readonly Dictionary<ResourceKey, ResourceAmount> amounts;

        internal ResourceRecord()
        {
            amounts = new Dictionary<ResourceKey, ResourceAmount>();
        }

        private ResourceRecord(ResourceRecord source)
        {
            amounts = new Dictionary<ResourceKey, ResourceAmount>(source.amounts);
        }

        internal ResourceRecord Clone() => new ResourceRecord(this);

        public bool Has(ResourceKey key) => amounts.ContainsKey(key);

        public ResourceAmount Get(ResourceKey key) => amounts.TryGetValue(key, out var amount) ? amount : default;

        public IEnumerable<KeyValuePair<ResourceKey, ResourceAmount>> All => amounts.OrderBy(p => p.Key.ToString());

        internal void Set(ResourceKey key, ResourceAmount amount) => amounts[key] = amount;
    }
}
