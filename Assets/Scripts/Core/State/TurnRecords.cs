using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectS.Core.State
{
    /// <summary>턴 기록: 현재 진영과 턴 수. 변경 절차의 소유자는 TurnManager 다.</summary>
    public sealed class TurnRecord
    {
        public Team ActiveTeam { get; internal set; } = Team.Neutral;
        public int TurnNumber { get; internal set; }

        internal TurnRecord Clone() => new TurnRecord { ActiveTeam = ActiveTeam, TurnNumber = TurnNumber };
    }

    public readonly struct TallyKey : IEquatable<TallyKey>
    {
        public readonly Team Team;
        public readonly string Name;

        public TallyKey(Team team, string name)
        {
            Team = team;
            Name = name ?? throw new ArgumentNullException(nameof(name));
        }

        public bool Equals(TallyKey other) => Team == other.Team && Name == other.Name;
        public override bool Equals(object obj) => obj is TallyKey other && Equals(other);
        public override int GetHashCode() => ((int)Team * 397) ^ Name.GetHashCode();
        public override string ToString() => $"{Team}.{Name}";
    }

    /// <summary>
    /// 전투 집계 기록: 진영 단위 집계 (예: 이번 턴에 사용한 카드 수). 턴 단위 집계는 턴 시작 시 초기화한다.
    /// 변경 절차의 소유자는 TurnManager 다.
    /// </summary>
    public sealed class TallyRecord
    {
        private readonly Dictionary<TallyKey, int> counts;

        internal TallyRecord()
        {
            counts = new Dictionary<TallyKey, int>();
        }

        private TallyRecord(TallyRecord source)
        {
            counts = new Dictionary<TallyKey, int>(source.counts);
        }

        internal TallyRecord Clone() => new TallyRecord(this);

        public int Get(TallyKey key) => counts.TryGetValue(key, out var n) ? n : 0;

        public IEnumerable<KeyValuePair<TallyKey, int>> All => counts.OrderBy(p => p.Key.ToString());

        internal void Set(TallyKey key, int value) => counts[key] = value;
    }

    /// <summary>
    /// 발견한 적 패시브 하나 (설계서 6.3). 유닛 ID 가 아니라 적 정의 ID 로 적는다 [잠정] —
    /// 같은 종류의 적이면 한 번 발견한 패시브가 모두 보이고, 다음 시도에서 유닛 ID 가 달라져도 이어진다.
    /// </summary>
    public readonly struct PassiveDiscoveryKey : IEquatable<PassiveDiscoveryKey>, IComparable<PassiveDiscoveryKey>
    {
        public readonly string UnitDefinitionId;
        public readonly string PassiveId;

        public PassiveDiscoveryKey(string unitDefinitionId, string passiveId)
        {
            UnitDefinitionId = unitDefinitionId ?? throw new ArgumentNullException(nameof(unitDefinitionId));
            PassiveId = passiveId ?? throw new ArgumentNullException(nameof(passiveId));
        }

        public bool Equals(PassiveDiscoveryKey other) => UnitDefinitionId == other.UnitDefinitionId && PassiveId == other.PassiveId;
        public override bool Equals(object obj) => obj is PassiveDiscoveryKey other && Equals(other);
        public override int GetHashCode() => ((UnitDefinitionId?.GetHashCode() ?? 0) * 397) ^ (PassiveId?.GetHashCode() ?? 0);
        public int CompareTo(PassiveDiscoveryKey other) => string.CompareOrdinal(ToString(), other.ToString());
        public override string ToString() => $"{UnitDefinitionId}/{PassiveId}";
    }

    /// <summary>
    /// 발견 기록: 이번 전투에서 발견된 숨김 요소의 ID (설계서 6.2)와 적 패시브 (6.3). 변경 절차의 소유자는 VisibilitySystem 이다.
    /// 이전 시도의 발견은 저장 데이터(전투 밖)에 있고, 전투 시작 시 BattleSetup 으로 넘겨받는다.
    /// </summary>
    public sealed class DiscoveryRecord
    {
        private readonly HashSet<MapObjectId> discovered;
        private readonly HashSet<PassiveDiscoveryKey> passives;

        internal DiscoveryRecord()
        {
            discovered = new HashSet<MapObjectId>();
            passives = new HashSet<PassiveDiscoveryKey>();
        }

        private DiscoveryRecord(DiscoveryRecord source)
        {
            discovered = new HashSet<MapObjectId>(source.discovered);
            passives = new HashSet<PassiveDiscoveryKey>(source.passives);
        }

        internal DiscoveryRecord Clone() => new DiscoveryRecord(this);

        public bool IsDiscovered(MapObjectId id) => discovered.Contains(id);

        public IEnumerable<MapObjectId> All => discovered.OrderBy(id => id);

        internal bool Add(MapObjectId id) => discovered.Add(id);

        public bool IsDiscovered(PassiveDiscoveryKey key) => passives.Contains(key);

        public IEnumerable<PassiveDiscoveryKey> Passives => passives.OrderBy(k => k);

        internal bool Add(PassiveDiscoveryKey key) => passives.Add(key);
    }
}
