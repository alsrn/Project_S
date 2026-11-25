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
    /// 발견 기록: 이번 전투에서 발견된 숨김 요소의 ID (설계서 6.2). 변경 절차의 소유자는 VisibilitySystem 이다.
    /// 이전 시도의 발견은 저장 데이터(전투 밖)에 있고, 전투 시작 시 BattleSetup 으로 넘겨받는다.
    /// </summary>
    public sealed class DiscoveryRecord
    {
        private readonly HashSet<MapObjectId> discovered;

        internal DiscoveryRecord()
        {
            discovered = new HashSet<MapObjectId>();
        }

        private DiscoveryRecord(DiscoveryRecord source)
        {
            discovered = new HashSet<MapObjectId>(source.discovered);
        }

        internal DiscoveryRecord Clone() => new DiscoveryRecord(this);

        public bool IsDiscovered(MapObjectId id) => discovered.Contains(id);

        public IEnumerable<MapObjectId> All => discovered.OrderBy(id => id);

        internal bool Add(MapObjectId id) => discovered.Add(id);
    }
}
