using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Passives
{
    /// <summary>
    /// 반응 지점 (설계서 12.3). 규칙 코드의 정해진 위치에서만 호출된다.
    /// 해당 패시브를 정해진 순서(12.5)로 하나씩 호출하고, 끝날 때까지 기다린 뒤 돌아간다.
    /// 알림 구독과 달리 누가, 어떤 순서로 반응하는지 보장한다. 모든 호출은 연쇄 깊이 상한(11.3)을 거친다.
    /// 반응 효과는 원인 행동의 사본 계산 안에서 즉시 처리한다 — 별도 Queue 행동을 만들지 않는다 (11.2).
    /// </summary>
    public static class PassiveRunner
    {
        public static void AfterDamageDealt(RuleContext ctx, DamageEvent damage)
        {
            if (!damage.Attacker.IsValid) return;
            Invoke(ctx, "피해를 준 후", new[] { damage.Attacker }, false,
                (p, owner) => p.AfterDamageDealt(ctx, owner, damage));
        }

        /// <summary>피해를 받은 유닛의 패시브, 그다음 그 유닛의 상태이상(반격 등).</summary>
        public static void AfterDamageTaken(RuleContext ctx, DamageEvent damage)
        {
            Invoke(ctx, "피해를 받은 후", new[] { damage.Target }, false,
                (p, owner) => p.AfterDamageTaken(ctx, owner, damage));
            StatusDamageTaken(ctx, damage);
        }

        /// <summary>
        /// '피격 후': 공격자가 있는 공격에 맞고 살아남았다 — 피해량(0, 보호막이 다 막음 포함)과 상관없다.
        /// 맞은 유닛의 패시브, 그다음 상태이상(반격 등). Amount 는 보호막 전의 들어온 피해량.
        /// </summary>
        public static void AfterHit(RuleContext ctx, DamageEvent hit)
        {
            Invoke(ctx, "피격 후", new[] { hit.Target }, false, (p, owner) => p.AfterHit(ctx, owner, hit));
            StatusReaction(ctx, "피격 후 (상태이상)", hit, (b, s) => b.AfterHit(ctx, hit.Target, s, hit));
        }

        private static void StatusDamageTaken(RuleContext ctx, DamageEvent damage) =>
            StatusReaction(ctx, "피해를 받은 후 (상태이상)", damage, (b, s) => b.AfterDamageTaken(ctx, damage.Target, s, damage));

        private static void StatusReaction(RuleContext ctx, string reactionPoint, DamageEvent e, Action<StatusBehavior, StatusRecord> call)
        {
            if (ctx.Passives.IsEmpty || !ctx.State.Units.TryGet(e.Target, out var unit) || unit.IsDefeated) return;
            if (!ctx.TryEnterReaction(reactionPoint)) return;

            try
            {
                foreach (var status in unit.Statuses.ToList())
                {
                    if (unit.IsDefeated) break;
                    if (ctx.Passives.TryGetStatus(status.StatusId, out var behavior)) call(behavior, status);
                }
            }
            finally
            {
                ctx.ExitReaction();
            }
        }

        /// <summary>사망한 유닛 자신("사망 시 폭발")과 다른 유닛 모두가 받는다.</summary>
        public static void OnDefeated(RuleContext ctx, UnitId defeated, UnitId cause) =>
            Invoke(ctx, "사망", AllUnits(ctx), true,
                (p, owner) => p.OnDefeated(ctx, owner, defeated, cause));

        public static void BeforeAction(RuleContext ctx, ActionEvent action) =>
            Invoke(ctx, "행동 실행 전", AllUnits(ctx), false, (p, owner) => p.BeforeAction(ctx, owner, action));

        public static void AfterAction(RuleContext ctx, ActionEvent action) =>
            Invoke(ctx, "행동 실행 후", AllUnits(ctx), false, (p, owner) => p.AfterAction(ctx, owner, action));

        /// <summary>턴 시작: 상태이상(지속 피해·남은 턴)이 먼저, 그다음 패시브 (7.2).</summary>
        public static void OnTurnStart(RuleContext ctx, Team team, int turnNumber)
        {
            StatusTurnStart(ctx, team, turnNumber);
            Invoke(ctx, "턴 시작", AllUnits(ctx), false, (p, owner) => p.OnTurnStart(ctx, owner, team, turnNumber));
        }

        public static void OnTurnEnd(RuleContext ctx, Team team, int turnNumber) =>
            Invoke(ctx, "턴 종료", AllUnits(ctx), false, (p, owner) => p.OnTurnEnd(ctx, owner, team, turnNumber));

        public static void OnTileEntered(RuleContext ctx, UnitId mover, GridCoord coord) =>
            Invoke(ctx, "칸 진입", AllUnits(ctx), false, (p, owner) => p.OnTileEntered(ctx, owner, mover, coord));

        /// <summary>
        /// 동시 발동 순서 (설계서 12.5) [잠정 · 디자인 확인]:
        /// 행동한 쪽 진영 먼저, 그다음 대상 쪽 진영. 진영 안에서는 배치 순서.
        /// 이 순서 규칙은 이 함수 하나에만 있다 (StatCalculator 도 이 함수를 쓴다).
        /// </summary>
        public static IEnumerable<UnitRecord> InReactionOrder(BattleState state, Team actingTeam, IEnumerable<UnitId> holders)
        {
            var records = new List<UnitRecord>();
            foreach (var id in holders.Distinct())
                if (state.Units.TryGet(id, out var unit)) records.Add(unit);

            return records
                .OrderBy(u => u.Team == actingTeam ? 0 : u.Team == Team.Neutral ? 2 : 1)
                .ThenBy(u => u.DeployOrder)
                .ThenBy(u => u.Id);
        }

        private static IEnumerable<UnitId> AllUnits(RuleContext ctx) => ctx.State.Units.All.Select(u => u.Id).ToList();

        /// <summary>상태이상을 가진 유닛을 동시 발동 순서(12.5)로, 유닛 안에서는 붙은 순서로 호출한다.</summary>
        private static void StatusTurnStart(RuleContext ctx, Team team, int turnNumber)
        {
            if (ctx.Passives.IsEmpty) return;
            if (!ctx.TryEnterReaction("턴 시작 (상태이상)")) return;

            try
            {
                foreach (var unit in InReactionOrder(ctx.State, ctx.ActingTeam, AllUnits(ctx)).ToList())
                foreach (var status in unit.Statuses.ToList())
                {
                    if (unit.IsDefeated) break;
                    if (ctx.Passives.TryGetStatus(status.StatusId, out var behavior))
                        behavior.OnTurnStart(ctx, unit.Id, status, team, turnNumber);
                    else ctx.Log.Warning($"[상태이상] {unit} 의 상태이상 '{status.StatusId}' 가 카탈로그에 없습니다");
                }
            }
            finally
            {
                ctx.ExitReaction();
            }
        }

        private static void Invoke(RuleContext ctx, string reactionPoint, IEnumerable<UnitId> holders, bool includeDefeated,
            Action<PassiveBehavior, UnitId> call)
        {
            if (ctx.Passives.IsEmpty) return;
            if (!ctx.TryEnterReaction(reactionPoint)) return;

            try
            {
                foreach (var unit in InReactionOrder(ctx.State, ctx.ActingTeam, holders).ToList())
                {
                    if (unit.IsDefeated && !includeDefeated) continue;
                    foreach (var passiveId in unit.PassiveIds.ToList())
                    {
                        if (!ctx.Passives.TryGet(passiveId, out var passive))
                        {
                            ctx.Log.Warning($"[패시브] {unit} 의 패시브 '{passiveId}' 가 카탈로그에 없습니다");
                            continue;
                        }

                        // 장부를 바꿨으면 발동이다 — 적 패시브의 발견 조건 (6.3)
                        int before = ctx.Bundle.Changes.Count;
                        call(passive, unit.Id);
                        if (ctx.Bundle.Changes.Count > before) VisibilitySystem.DiscoverPassive(ctx, unit.Id, passiveId);
                    }
                }
            }
            finally
            {
                ctx.ExitReaction();
            }
        }
    }
}
