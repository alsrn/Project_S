using System;
using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 턴 기록의 소유 로직 (설계서 1.2, 7.2). 턴 종료·시작 처리는 주체 없는 시스템 행동(TurnActions)이 Queue 를 거쳐
    /// 그 사본 계산 안에서 이 함수들을 부른다. 반응 지점의 '행동한 쪽'은 그 시스템 행동의 진영이다 (12.5).
    /// 문 1: EndTurn (턴 종료 반응 → 진영 교대), StartTurn (이동 횟수·예산 다시 채움 → SP 채움 → 드로우 → 턴 시작 반응).
    /// 문 2: WriteTurn.
    /// 턴 수는 플레이어 턴이 시작될 때 1 늘어난다.
    /// TODO(설계서 2.2): 턴 단위 집계 초기화 — 첫 집계가 생길 때.
    /// </summary>
    public static class TurnManager
    {
        public static Team Opponent(Team team) => team == Team.Player ? Team.Enemy : Team.Player;

        // ---------------- 문 1 ----------------

        public static void EndTurn(RuleContext ctx, Team team, BattleRules rules = null)
        {
            var turn = ctx.State.Turn;
            PassiveRunner.OnTurnEnd(ctx, team, turn.TurnNumber);

            // 패 한도: 플레이어 턴이 끝날 때 넘는 장수만큼 먼저 뽑은 카드부터 버린다 (CLAUDE.md 「v3 반영 전 변경」)
            if (team == Team.Player) CardSystem.DiscardExcess(ctx, (rules ?? BattleRules.Default).Turn.HandLimit);

            var next = Opponent(team);
            int number = next == Team.Player ? turn.TurnNumber + 1 : turn.TurnNumber;
            ctx.Emit(new TurnChanged(turn.ActiveTeam, next, turn.TurnNumber, number));
        }

        /// <summary>
        /// 턴 시작 처리 (7.2). 그 진영의 전장에 있는 유닛마다 이동 횟수와 이동 예산을 한 턴 값으로 다시 채운다 (전투 초기화와 같은 계산식).
        /// 플레이어 턴이면 SP 를 최대치로 채우고 카드를 뽑는다 — 첫 턴은 첫 패 장수까지, 그 뒤로는 턴당 장수, 둘 다 패 한도까지만 (TurnRules).
        /// 드로우는 예상 계산에 반영하지 않는다 (5.2).
        /// </summary>
        public static void StartTurn(RuleContext ctx, Team team, BattleRules rules)
        {
            var state = ctx.State;
            foreach (var unit in state.Units.All.Where(u => u.Team == team && !u.IsDefeated && state.Grid.IsOnGrid(u.Id)).ToList())
            {
                SetCurrent(ctx, ResourceKey.ForUnit(ResourceKind.MoveCount, unit.Id), ResourceSystem.TurnMoveCount);
                SetCurrent(ctx, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit.Id),
                    ResourceSystem.TurnMoveBudget(state, ctx.Passives, rules.Numbers, team, unit.Id));
            }

            if (team == Team.Player)
            {
                SetCurrent(ctx, ResourceKey.ForTeam(ResourceKind.Sp, team), rules.Turn.SpMax);
                // 턴 시작 드로우는 패 한도까지만 (2026-12-03): 패가 이미 한도면 뽑지 않고, 한도까지 남은 만큼만 뽑는다.
                // 카드 효과로 뽑는 것은 한도를 넘길 수 있다 (턴 종료 때 DiscardExcess).
                int hand = state.Cards.Zone(CardZone.Hand).Count;
                int draw = state.Turn.TurnNumber <= 1 ? rules.Turn.InitialHand - hand : rules.Turn.DrawPerTurn;
                draw = Math.Min(draw, rules.Turn.HandLimit - hand);
                if (draw > 0 && ctx.Mode != RuleMode.Projection) CardSystem.Draw(ctx, draw);
            }

            PassiveRunner.OnTurnStart(ctx, team, state.Turn.TurnNumber);
        }

        /// <summary>자원의 현재량을 값으로 맞춘다 (변화량으로 기록). 예약량은 그대로 둔다.</summary>
        private static void SetCurrent(RuleContext ctx, ResourceKey key, int value)
        {
            if (!ctx.State.Resources.Has(key)) return;
            int delta = value - ctx.State.Resources.Get(key).Current;
            if (delta != 0) ctx.Emit(new ResourceChanged(key, delta, 0));
        }

        // ---------------- 문 2 ----------------

        internal static bool WriteTurn(BattleState state, TurnChanged change, out string mismatch)
        {
            var turn = state.Turn;
            if (turn.ActiveTeam != change.TeamBefore || turn.TurnNumber != change.NumberBefore)
            {
                mismatch = $"이전 값 불일치 (장부 {turn.ActiveTeam} {turn.TurnNumber}, 기록 {change.TeamBefore} {change.NumberBefore})";
                return false;
            }

            turn.ActiveTeam = change.TeamAfter;
            turn.TurnNumber = change.NumberAfter;
            mismatch = null;
            return true;
        }
    }
}
