using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 임시 적 AI (자리표시용). 적 AI 의 판단 규칙은 게임디자인 영역이라 [미정]이다 (7.1) — 파이프라인 확인용으로만 쓴다.
    /// 판단은 적 진영의 예상 장부만 보고 한다 (6.1, 6.3, CLAUDE.md 절대 규칙 7). 요청은 플레이어와 같은 파이프라인으로 제출한다 (7.1).
    /// 한 턴의 순서:
    ///   1. 배치 순서대로, 공격 범위 안에 플레이어 유닛이 없는 적은 가장 가까운 플레이어 유닛 쪽으로 이동한다 (연속된 적 이동 → 재생 묶음, 7.3).
    ///   2. 배치 순서대로, 공격 범위 안의 플레이어 유닛 중 HP 가 가장 낮은 하나를 공격한다.
    ///   3. 턴 종료.
    /// </summary>
    public sealed class SimpleEnemyAI
    {
        private readonly SkillActionDefinition attack;
        private readonly MoveActionDefinition move;

        public SimpleEnemyAI(SkillActionDefinition attack, BattleRules rules = null)
        {
            this.attack = attack;
            move = new MoveActionDefinition(rules);
        }

        /// <summary>적 턴 하나를 계획해 제출한다. 제출한 요청 수를 돌려준다 (턴 종료 제외).</summary>
        public int TakeTurn(ActionManager manager)
        {
            int submitted = 0;
            var enemies = manager.Project(Team.Enemy).State.Units.InDeployOrder(Team.Enemy).Select(u => u.Id).ToList();

            foreach (var enemy in enemies)
            {
                var projected = manager.Project(Team.Enemy);
                if (!IsActive(projected, enemy) || TargetsInRange(projected, enemy).Any()) continue;

                var path = PlanApproach(projected, enemy);
                if (path == null) continue;
                if (manager.Submit(MoveActionDefinition.Request(enemy, Team.Enemy, path, manager.Rules, ActionSource.Enemy)).Accepted)
                    submitted++;
            }

            foreach (var enemy in enemies)
            {
                var projected = manager.Project(Team.Enemy);
                if (!IsActive(projected, enemy)) continue;
                var target = TargetsInRange(projected, enemy).FirstOrDefault();
                if (!target.IsValid) continue;
                if (manager.Submit(SkillActionDefinition.Request(attack, enemy, Team.Enemy, new[] { TargetRef.ForUnit(target) })).Accepted)
                    submitted++;
            }

            manager.EndTurn(Team.Enemy);
            return submitted;
        }

        private static bool IsActive(ProjectedState projected, UnitId enemy) =>
            projected.State.Units.TryGet(enemy, out var u) && !u.IsDefeated && projected.State.Grid.IsOnGrid(enemy);

        /// <summary>공격 범위 안의 플레이어 유닛. HP 낮은 순, 같으면 배치 순서.</summary>
        private IEnumerable<UnitId> TargetsInRange(ProjectedState projected, UnitId enemy) =>
            projected.State.Units.InDeployOrder(Team.Player)
                .Where(p => !p.IsDefeated)
                .Where(p => ActionValidator.Validate(projected,
                    SkillActionDefinition.Request(attack, enemy, Team.Enemy, new[] { TargetRef.ForUnit(p.Id) })).IsOk)
                .OrderBy(p => p.Hp.Raw)
                .Select(p => p.Id);

        /// <summary>닿을 수 있는 칸 중 가장 가까운 플레이어 유닛과의 거리가 가장 짧아지는 칸으로 가는 경로. 지금보다 나아지지 않으면 null.</summary>
        private List<GridCoord> PlanApproach(ProjectedState projected, UnitId enemy)
        {
            var state = projected.State;
            if (!state.Grid.TryGetPosition(enemy, out var from)) return null;
            var players = state.Units.InDeployOrder(Team.Player)
                .Where(p => !p.IsDefeated && state.Grid.IsOnGrid(p.Id))
                .Select(p => state.Grid.TryGetPosition(p.Id, out var c) ? c : default).ToList();
            if (players.Count == 0) return null;

            int Closeness(GridCoord c) => players.Min(p => p.ManhattanDistance(c));

            var best = move.Reachable(projected, enemy)
                .OrderBy(pair => Closeness(pair.Key)).ThenBy(pair => pair.Value).ThenBy(pair => pair.Key.Y).ThenBy(pair => pair.Key.X)
                .FirstOrDefault();
            if (best.Value == 0 || Closeness(best.Key) >= Closeness(from)) return null;
            return move.SuggestPath(projected, enemy, best.Key);
        }
    }
}
