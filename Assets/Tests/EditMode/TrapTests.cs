using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 덫과 발견 기록 (설계서 6.2, 8.2, 8.3, 부록 A-8). 숨김 → 발동(플레이어 유닛만) → 이동 예산 0·중단 → 발견 → 발동한 덫은 남지만 작동 안 함.
    /// </summary>
    public sealed class TrapTests
    {
        private static UnitStats Stats(int hp = 10, int move = 4) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(3), Fixed.Zero, 3, move);

        private static GridCoord C(int x, int y) => new GridCoord(x, y);

        private static GridCoord[] Path(params (int x, int y)[] steps) => steps.Select(s => C(s.x, s.y)).ToArray();

        private static void RunToEnd(ActionManager manager, ManualPresenter presenter)
        {
            for (int i = 0; i < 20 && !manager.Scheduler.IsIdle; i++)
            {
                manager.Update();
                presenter.FinishAll();
            }

            manager.Update();
        }

        [Test]
        public void HiddenTrap_IsAbsentFromPlayerObservation_ButPresentInOriginal()
        {
            var setup = new BattleSetup(4, 1);
            setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var trap = setup.AddTrap(C(2, 0));
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));

            var observed = manager.Observe(Team.Player).State;
            Assert.IsFalse(observed.MapObjects.TryGet(trap, out _), "존재째로 숨긴다 (6.2)");
            CollectionAssert.IsEmpty(observed.Grid.MapObjectsAt(C(2, 0)));
            Assert.IsTrue(state.MapObjects.TryGet(trap, out _));
            Assert.IsTrue(state.Grid.GetOccupant(C(2, 0)).IsEmpty, "덫은 칸을 점유하지 않는다");
        }

        [Test]
        public void EnemyUnit_DoesNotTriggerTrap()
        {
            var setup = new BattleSetup(4, 1);
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(), C(0, 0));
            var trap = setup.AddTrap(C(1, 0));
            setup.SetTurn(Team.Enemy, 1);
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(e, Team.Enemy, Path((1, 0), (2, 0)), source: ActionSource.Enemy)).Accepted);
            manager.Update();

            Assert.IsTrue(state.Grid.TryGetPosition(e, out var pos) && pos == C(2, 0), "적은 덫을 무시한다");
            Assert.IsFalse(state.MapObjects.Get(trap).IsTriggered);
            Assert.IsFalse(state.Discovery.IsDiscovered(trap));
        }

        [Test]
        public void TriggeredTrap_StaysVisible_DoesNotTriggerAgain_TileIsPassable()
        {
            var setup = new BattleSetup(5, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var trap = setup.AddTrap(C(1, 0));
            var a2 = setup.AddUnit("ally", Team.Player, Stats(), C(4, 0));
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a1, Team.Player, Path((1, 0), (2, 0)))).Accepted);
            manager.Update();
            Assert.IsTrue(state.Grid.TryGetPosition(a1, out var stop) && stop == C(1, 0), "덫 칸에서 멈춘다");
            Assert.IsTrue(state.MapObjects.Get(trap).IsTriggered);

            var observed = manager.Observe(Team.Player).State;
            Assert.IsTrue(observed.MapObjects.TryGet(trap, out var seen) && seen.IsTriggered, "발견 뒤에는 관측 장부에 나타난다");
            CollectionAssert.Contains(manager.DiscoveredMapObjects.ToList(), trap, "저장 계층에 넘길 발견 기록");

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a2, Team.Player, Path((3, 0), (2, 0)))).Accepted);
            manager.Update();
            Assert.IsTrue(state.Grid.TryGetPosition(a2, out var a2Pos) && a2Pos == C(2, 0));

            var setup2 = new BattleSetup(5, 1);
            var walker = setup2.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var spent = setup2.AddTrap(C(1, 0));
            var state2 = setup2.Build();
            state2.MapObjects.Get(spent).IsTriggered = true;
            state2.Discovery.Add(spent);
            var manager2 = new ActionManager(state2, new SeededRandom(1));
            Assert.IsTrue(manager2.Submit(MoveActionDefinition.Request(walker, Team.Player, Path((1, 0), (2, 0)))).Accepted);
            manager2.Update();
            Assert.IsTrue(state2.Grid.TryGetPosition(walker, out var w) && w == C(2, 0), "발동한 덫은 다시 작동하지 않고 지나갈 수 있다");
        }

        [Test]
        public void TrapDiscoveredInPreviousAttempt_IsVisible_AndItsTriggerIsProjected()
        {
            var setup = new BattleSetup(5, 2);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20), C(3, 1));
            var trap = setup.AddTrap(C(1, 0));
            setup.MarkDiscovered(trap);
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));
            manager.HoldQueue = true;

            Assert.IsTrue(manager.Observe(Team.Player).State.MapObjects.TryGet(trap, out _), "이전 시도의 발견은 처음부터 공개");
            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, Path((1, 0), (2, 0), (3, 0)))).Accepted,
                "발견된 덫 칸도 지나갈 수 있는 칸으로 판정");

            var projected = manager.Project(Team.Player);
            Assert.IsTrue(projected.State.Grid.TryGetPosition(a, out var pos) && pos == C(1, 0), "공개된 덫이라 예상에서도 그 칸에서 멈춘다");
            Assert.AreEqual(0, ResourceSystem.Available(projected.State, ResourceKey.ForUnit(ResourceKind.MoveBudget, a)));
            Assert.IsFalse(manager.Submit(CardActionDefinition.Request(
                new CardActionDefinition(new CardDefinition("basic", "기본 공격", 0, Fixed.FromPercent(100))), cardId, a, Team.Player, e)).Accepted,
                "예상 위치 (1,0) 에서 E 는 범위 밖");
        }

        [Test]
        public void CardPathMove_OntoTrap_StopsUnit_InterruptsCard_BudgetZero()
        {
            var setup = new BattleSetup(6, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var a2 = setup.AddUnit("ally", Team.Player, Stats(), C(1, 0));
            var trap = setup.AddTrap(C(3, 0));
            var cardId = setup.AddCard("shove", a1, CardZone.Hand);
            var deckCard = setup.AddCard("x", a1, CardZone.Deck);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var shove = new CardActionDefinition(new CardDefinition("shove", "밀기", 0, new SkillDefinition(
                new[]
                {
                    new TargetStep(TargetChoice.Unit, TeamRelation.Any, RangeBasis.CasterAttackArea),
                    new TargetStep(TargetChoice.Path, distance: 3, fromStep: 0),
                },
                new SkillEffect[] { new MoveAlongPathEffect(0, 1), new DrawCardsEffect(1) })));

            var request = CardActionDefinition.Request(shove, cardId, a1, Team.Player,
                new[] { TargetRef.ForUnit(a2) }.Concat(Path((2, 0), (3, 0), (4, 0)).Select(TargetRef.ForTile)));
            Assert.IsTrue(manager.Submit(request).Accepted);
            RunToEnd(manager, presenter);

            Assert.IsTrue(state.Grid.TryGetPosition(a2, out var pos) && pos == C(3, 0), "덫 칸에서 멈춘다");
            Assert.AreEqual(0, ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveBudget, a2)), "그 유닛의 이동 예산 0 (8.2)");
            Assert.IsTrue(state.Discovery.IsDiscovered(trap));
            Assert.AreEqual(CardZone.Deck, state.Cards.TryGetZone(deckCard, out var zone) ? zone : CardZone.Hand,
                "카드 행동이 중단되어 뒤의 효과(뽑기)는 실행되지 않는다");
            Assert.AreEqual(CardZone.Discard, state.Cards.TryGetZone(cardId, out var used) ? used : CardZone.Hand, "카드는 소모");
        }
    }
}
