using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>드로우·패 한도와 경유지 이동 (CLAUDE.md 「v3 반영 전 변경」 2026-12-01).</summary>
    public sealed class DrawAndWaypointTests
    {
        private static GridCoord C(int x, int y) => new GridCoord(x, y);

        private static UnitStats Stats(int move = 6) => new UnitStats(Fixed.FromInt(10), Fixed.FromInt(3), Fixed.Zero, 3, move);

        private static void Run(ActionManager manager)
        {
            for (int i = 0; i < 20 && !manager.Scheduler.IsIdle; i++) manager.Update();
        }

        [Test]
        public void FirstTurnDrawsToInitialHand_LaterTurnsDrawTwoUpToLimit_TurnEndDiscardsOldestOverLimit()
        {
            var setup = new BattleSetup(4, 2);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            setup.AddUnit("enemy", Team.Enemy, Stats(), C(3, 1));
            for (int i = 0; i < 20; i++) setup.AddCard("x", a, CardZone.Deck);
            setup.SetResource(TestBattle.PlayerSp, 0);
            setup.SetTurn(Team.Player, 1);
            var state = setup.Build();
            var rules = new BattleRules(NumberRules.Default, MovementRules.Default, CardCancelDestination.Hand, new TurnRules(10, 5, 2, 6));
            var manager = new ActionManager(state, new SeededRandom(1), null, null, null, rules);

            Assert.IsTrue(manager.Submit(TurnActions.StartRequest(Team.Player, rules)).Accepted);
            Run(manager);
            var hand = state.Cards.Zone(CardZone.Hand);
            Assert.AreEqual(5, hand.Count, "첫 턴은 5장까지");
            var firstDrawn = hand.Take(2).ToList();

            // 턴 2: 5 + 2 = 7 이 아니라 패 한도 6 까지만 뽑는다 (2026-12-03)
            Assert.IsTrue(manager.EndTurn(Team.Player).Accepted);
            Run(manager);
            Assert.IsTrue(manager.EndTurn(Team.Enemy).Accepted);
            Run(manager);
            Assert.AreEqual(6, state.Cards.Zone(CardZone.Hand).Count, "턴 시작 드로우는 패 한도까지만");

            // 카드 효과로 뽑으면 한도를 넘을 수 있다 → 턴 종료 때 넘는 장수만큼 가장 먼저 뽑은 카드부터 버린다
            var draw = new SkillActionDefinition("추가 지원", new SkillDefinition(null, new SkillEffect[] { new DrawCardsEffect(1) }), rules);
            Assert.IsTrue(manager.Submit(SkillActionDefinition.Request(draw, UnitId.None, Team.Player, new TargetRef[0], ActionSource.Player)).Accepted);
            Run(manager);
            Assert.AreEqual(7, state.Cards.Zone(CardZone.Hand).Count, "카드 효과로는 한도를 넘는다");

            Assert.IsTrue(manager.EndTurn(Team.Player).Accepted);
            Run(manager);
            hand = state.Cards.Zone(CardZone.Hand);
            Assert.AreEqual(6, hand.Count, "턴 종료 때 한도 6장으로");
            Assert.IsFalse(hand.Contains(firstDrawn[0]), "먼저 뽑은 카드부터 버린다");
            Assert.IsTrue(hand.Contains(firstDrawn[1]));
            Assert.IsTrue(state.Cards.Zone(CardZone.Discard).Contains(firstDrawn[0]));
        }

        [Test]
        public void Waypoints_ShortestLegsInClickOrder_BudgetCountsWholePath()
        {
            var setup = new BattleSetup(6, 3);
            var a = setup.AddUnit("ally", Team.Player, Stats(move: 6), C(0, 1));
            var b = setup.AddUnit("ally", Team.Player, Stats(), C(2, 0));
            setup.SetTurn(Team.Player, 1);
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));
            var move = new MoveActionDefinition();
            var projected = manager.Project(Team.Player);

            // (0,1) → 경유지 (2,0)(아군 칸, 지나가기만) → (3,1)
            var path = move.SuggestPathVia(projected, a, new[] { C(2, 0), C(3, 1) });
            Assert.IsNotNull(path);
            Assert.AreEqual(C(2, 0), path[path.IndexOf(C(2, 0))], "경유지를 지난다");
            Assert.AreEqual(C(3, 1), path.Last());
            Assert.AreEqual(5, path.Count, "구간마다 최단: 3칸 + 2칸");

            Assert.IsNull(move.SuggestPathVia(projected, a, new[] { C(5, 0), C(0, 2) }), "전체 길이가 예산 6 을 넘으면 없다");
            Assert.IsNull(move.SuggestPathVia(projected, a, new[] { C(3, 1), C(2, 0) }), "아군 칸에는 멈출 수 없다");

            var after = move.ReachableAfter(projected, a, C(2, 0), 3);
            Assert.IsTrue(after.ContainsKey(C(3, 1)) && after[C(3, 1)] == 2);
            Assert.IsFalse(after.Keys.Any(c => c.ManhattanDistance(C(2, 0)) > 3), "남은 예산 3 안");

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, path)).Accepted);
            Run(manager);
            Assert.IsTrue(state.Grid.TryGetPosition(a, out var at) && at == C(3, 1));
            Assert.IsTrue(state.Grid.TryGetPosition(b, out var bAt) && bAt == C(2, 0), "지나간 아군은 그대로");
        }
    }
}
