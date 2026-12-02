using System;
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
    ///   2. 배치 순서대로, 그 적의 기술을 우선순위대로 보며 지금 쓸 수 있는 첫 기술로 범위 안의 플레이어 유닛 하나를 공격한다.
    ///      대상 고르기(AiTargeting): 무작위(기본, 2026-12-01 [임시 — 게임디자인 결정에 따라 바뀔 수 있음]) 또는 HP 가 가장 낮은 유닛.
    ///      무작위는 가중치 무작위다: 탱커는 TankWeight, 나머지는 1 (탱커 우선 공격, 2026-12-03 [임시값]).
    ///      무작위는 생성할 때 받은 무작위 원천(시드 고정)만 쓴다 (절대 규칙 9).
    ///      (랩터: 돌진 → 재사용 대기 중이면 내려 찍기, CLAUDE.md 「v3 반영 전 변경」).
    ///   3. 턴 종료.
    /// 다가가기 판단은 첫 번째 기술(우선순위가 가장 높은 기술)의 사거리로 한다.
    /// </summary>
    public enum AiTargeting
    {
        /// <summary>범위 안 플레이어 유닛 중 무작위 (탱커는 가중치 TankWeight).</summary>
        Random,
        /// <summary>범위 안 플레이어 유닛 중 HP 가 가장 낮은 유닛 (같으면 배치 순서).</summary>
        LowestHp,
    }

    public sealed class SimpleEnemyAI
    {
        private readonly Func<UnitId, IReadOnlyList<SkillActionDefinition>> skillsOf;
        private readonly MoveActionDefinition move;
        private readonly IRandomSource random;

        public AiTargeting Targeting { get; }

        /// <summary>무작위 대상 고르기에서 탱커의 가중치 (나머지는 1). 기본 2 [임시값].</summary>
        public int TankWeight { get; set; } = DefaultTankWeight;

        public const int DefaultTankWeight = 2;

        /// <summary>모든 적이 같은 기술 하나를 쓴다.</summary>
        public SimpleEnemyAI(SkillActionDefinition attack, BattleRules rules = null)
            : this(_ => new[] { attack }, rules)
        {
        }

        /// <param name="skillsOf">적 유닛의 기술, 우선순위 순서 (높은 것부터).</param>
        /// <param name="random">대상 무작위 고르기용. 없으면 HP 가 가장 낮은 유닛을 고른다.</param>
        public SimpleEnemyAI(Func<UnitId, IReadOnlyList<SkillActionDefinition>> skillsOf, BattleRules rules = null, IRandomSource random = null)
        {
            this.skillsOf = skillsOf;
            this.random = random;
            Targeting = random != null ? AiTargeting.Random : AiTargeting.LowestHp;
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
                if (!IsActive(projected, enemy) || Skills(enemy).Any(s => TargetsInRange(projected, enemy, s).Any())) continue;

                var path = PlanApproach(projected, enemy);
                if (path == null) continue;
                if (manager.Submit(MoveActionDefinition.Request(enemy, Team.Enemy, path, manager.Rules, ActionSource.Enemy)).Accepted)
                    submitted++;
            }

            foreach (var enemy in enemies)
            {
                var projected = manager.Project(Team.Enemy);
                if (!IsActive(projected, enemy)) continue;
                foreach (var skill in Skills(enemy))
                {
                    var target = PickTarget(projected.State, TargetsInRange(projected, enemy, skill).ToList());
                    if (!target.IsValid) continue;
                    if (manager.Submit(SkillActionDefinition.Request(skill, enemy, Team.Enemy, new[] { TargetRef.ForUnit(target) })).Accepted)
                    {
                        submitted++;
                        break;
                    }
                }
            }

            manager.EndTurn(Team.Enemy);
            return submitted;
        }

        private UnitId PickTarget(BattleState state, IReadOnlyList<UnitId> candidates)
        {
            if (candidates.Count == 0) return UnitId.None;
            if (Targeting != AiTargeting.Random) return candidates[0];

            // 가중치 무작위: 후보 순서(HP 낮은 순)대로 가중치 칸을 이어 붙이고 한 번 뽑는다
            var weights = candidates.Select(c => Weight(state, c)).ToList();
            int roll = random.Range(weights.Sum());
            for (int i = 0; i < candidates.Count; i++)
            {
                if (roll < weights[i]) return candidates[i];
                roll -= weights[i];
            }

            return candidates[candidates.Count - 1];
        }

        /// <summary>대상 가중치: 탱커는 TankWeight(최소 1), 나머지는 1.</summary>
        public int Weight(BattleState state, UnitId unit) =>
            state.Units.TryGet(unit, out var u) && u.BaseStats.Role == UnitRole.Tank ? Math.Max(1, TankWeight) : 1;

        private static bool IsActive(ProjectedState projected, UnitId enemy) =>
            projected.State.Units.TryGet(enemy, out var u) && !u.IsDefeated && projected.State.Grid.IsOnGrid(enemy);

        private IReadOnlyList<SkillActionDefinition> Skills(UnitId enemy) =>
            skillsOf(enemy) ?? Array.Empty<SkillActionDefinition>();

        /// <summary>
        /// 그 기술로 지금 칠 수 있는 플레이어 유닛 (사거리·재사용 대기 등 판정 전부). HP 낮은 순, 같으면 배치 순서.
        /// 다가갈지는 '쓸 수 있는 기술이 하나라도 닿는지'로 정한다 — 재사용 대기가 없는 기본 기술을 두는 것이 전제다.
        /// </summary>
        private static IEnumerable<UnitId> TargetsInRange(ProjectedState projected, UnitId enemy, SkillActionDefinition skill) =>
            projected.State.Units.InDeployOrder(Team.Player)
                .Where(p => !p.IsDefeated)
                .Where(p => ActionValidator.Validate(projected,
                    SkillActionDefinition.Request(skill, enemy, Team.Enemy, new[] { TargetRef.ForUnit(p.Id) })).IsOk)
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
