using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    public enum StageResult
    {
        None,
        Victory,
        Defeat,
    }

    /// <summary>스테이지 판정 결과. 결과가 정해지면 바뀌지 않는다.</summary>
    public sealed class StageOutcome
    {
        public static readonly StageOutcome Undecided = new StageOutcome(StageResult.None, null);

        public StageResult Result { get; }
        public string Reason { get; }

        public StageOutcome(StageResult result, string reason)
        {
            Result = result;
            Reason = reason;
        }

        public bool IsDecided => Result != StageResult.None;

        public override string ToString() => IsDecided ? $"{Result} ({Reason})" : "진행 중";
    }

    /// <summary>
    /// 스테이지 종료 조건 설정값 (1.2). 스테이지 정의에서 받는다.
    /// TurnLimit: 이 턴 수의 적 턴이 끝나면(다음 플레이어 턴이 시작되면) 패배. 0 이면 제한 없음.
    /// </summary>
    public sealed class StageRules
    {
        public static readonly StageRules Annihilation = new StageRules(0);

        public int TurnLimit { get; }

        public StageRules(int turnLimit)
        {
            TurnLimit = turnLimit < 0 ? 0 : turnLimit;
        }
    }

    /// <summary>
    /// 승리·패배 판정 (설계서 1.2 StageRuleEvaluator, 10.3). 원본 반영 직후 장부와 방금 반영한 변화를 읽기만 한다.
    /// 결과에 따른 단계 전환은 진행 단계 소유자(StageFlowController)가 한다.
    /// - 적 전멸 → 승리, 아군 전멸 → 패배. 전멸 = 그 진영 유닛 전원이 쓰러진 상태.
    /// - 동시 전멸 (CLAUDE.md 「v3 반영 전 변경」): 결과 묶음에 적힌 사망 순서에서 먼저 전멸한 진영이 패배한다.
    ///   TODO(B-2 광역 효과): 같은 효과 한 번이 양 진영의 마지막 유닛을 함께 쓰러뜨린 경우는 플레이어 승리 — 효과 단위 구분이 생길 때 넣는다.
    ///   TODO('시전 시 사망' 효과가 생길 때): 시전자 사망을 연쇄 맨 끝으로 미루는 규칙은 그 효과를 만들 때 넣는다.
    /// - 턴 제한: 제한 턴의 적 턴이 끝나 다음 플레이어 턴으로 넘어가면 패배.
    /// </summary>
    public static class StageRuleEvaluator
    {
        public static StageOutcome Evaluate(BattleState state, IReadOnlyList<StateChange> applied, StageRules rules)
        {
            var wiped = FirstWipedTeam(state, applied);
            if (wiped.HasValue)
                return wiped.Value == Team.Enemy
                    ? new StageOutcome(StageResult.Victory, "적 전멸")
                    : new StageOutcome(StageResult.Defeat, "아군 전멸");

            if (rules.TurnLimit > 0)
                foreach (var turn in applied.OfType<TurnChanged>())
                    if (turn.TeamAfter == Team.Player && turn.NumberAfter > rules.TurnLimit)
                        return new StageOutcome(StageResult.Defeat, $"턴 제한 {rules.TurnLimit}턴 초과");

            return StageOutcome.Undecided;
        }

        /// <summary>
        /// 지금 전멸한 진영 중 먼저 전멸한 진영. 반영 전 생존 수를 거꾸로 세어 두고, 변화 순서대로 줄여 가며 먼저 0 이 된 진영을 찾는다.
        /// 이번 변화로 전멸한 진영이 없으면 null.
        /// </summary>
        private static Team? FirstWipedTeam(BattleState state, IReadOnlyList<StateChange> applied)
        {
            var alive = new Dictionary<Team, int> { [Team.Player] = 0, [Team.Enemy] = 0 };
            var hasUnits = new HashSet<Team>();
            foreach (var unit in state.Units.All)
            {
                if (!alive.ContainsKey(unit.Team)) continue;
                hasUnits.Add(unit.Team);
                if (!unit.IsDefeated) alive[unit.Team]++;
            }

            var defeats = applied.OfType<UnitDefeatedChanged>()
                .Where(c => !c.Before && c.After && state.Units.TryGet(c.Unit, out _))
                .ToList();
            foreach (var d in defeats)
            {
                var team = state.Units.Get(d.Unit).Team;
                if (alive.ContainsKey(team)) alive[team]++;
            }

            foreach (var d in defeats)
            {
                var team = state.Units.Get(d.Unit).Team;
                if (!alive.ContainsKey(team)) continue;
                if (--alive[team] == 0 && hasUnits.Contains(team)) return team;
            }

            return null;
        }
    }
}
