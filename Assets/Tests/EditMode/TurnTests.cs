using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>턴 흐름 (설계서 4.5, 7.2), 적 관측 장부 (6.3), 임시 적 AI (7.1) — 부록 A-9.</summary>
    public sealed class TurnTests
    {
        private static UnitStats Stats(int hp = 10, int attack = 3, int move = 4) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(attack), Fixed.Zero, 3, move);

        private static GridCoord C(int x, int y) => new GridCoord(x, y);

        private static void RunToEnd(ActionManager manager, ManualPresenter presenter)
        {
            for (int i = 0; i < 30 && !manager.Scheduler.IsIdle; i++)
            {
                manager.Update();
                presenter.FinishAll();
            }

            manager.Update();
        }

        private static ResourceAmount Res(BattleState state, ResourceKind kind, UnitId unit) =>
            state.Resources.Get(ResourceKey.ForUnit(kind, unit));

        [Test]
        public void EndTurn_IsQueueMarker_LocksFurtherRequests_SwitchesTeam()
        {
            var b = TestBattle.Create(sp: 10);
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter);

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 2)).Accepted);
            Assert.IsTrue(manager.EndTurn(Team.Player).Accepted);
            CollectionAssert.AreEqual(new[] { "시험 타격", "턴 종료", "턴 시작" }, manager.Scheduler.Queued.Select(a => a.Definition.Name).ToArray(),
                "앞선 행동 뒤의 종료 표식 (4.5)");

            var late = manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 1));
            Assert.IsFalse(late.Accepted, "턴 종료 뒤의 요청은 예상 장부 기준으로 이미 상대 턴 — 거부 (턴 잠금)");
            Assert.IsFalse(manager.EndTurn(Team.Player).Accepted, "턴 종료를 두 번 넣을 수 없다");

            RunToEnd(manager, presenter);
            Assert.AreEqual(Fixed.FromInt(8), b.Unit(b.Enemy1).Hp, "앞선 행동이 먼저 끝난다");
            Assert.AreEqual(Team.Enemy, b.State.Turn.ActiveTeam);
            Assert.AreEqual(1, b.State.Turn.TurnNumber, "턴 수는 플레이어 턴이 시작될 때 는다");
        }

        [Test]
        public void TurnStart_RefillsMoveResources_PlayerGetsSpMaxAndDrawsToHandSize_DrawNotProjected()
        {
            var setup = new BattleSetup(6, 2);
            var a = setup.AddUnit("ally", Team.Player, Stats(move: 3), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(move: 2), C(5, 1));
            setup.AddCard("x", a, CardZone.Hand);
            for (int i = 0; i < 6; i++) setup.AddCard("x", a, CardZone.Deck);
            setup.SetResource(TestBattle.PlayerSp, 4);
            setup.SetTurn(Team.Player, 1);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, new[] { C(1, 0), C(2, 0) })).Accepted);
            Assert.IsTrue(manager.EndTurn(Team.Player).Accepted);
            RunToEnd(manager, presenter);
            Assert.AreEqual(new ResourceAmount(0, 0), Res(state, ResourceKind.MoveCount, a), "플레이어 턴이 끝나도 아군 자원은 그대로");

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(e, Team.Enemy, new[] { C(4, 1) }, source: ActionSource.Enemy)).Accepted);
            Assert.IsTrue(manager.EndTurn(Team.Enemy).Accepted);
            var projected = manager.Project(Team.Player).State;
            Assert.AreEqual(1, projected.Cards.Zone(CardZone.Hand).Count, "턴 시작 드로우는 예상 장부에 반영하지 않는다 (5.2)");
            Assert.AreEqual(10, projected.Resources.Get(TestBattle.PlayerSp).Current, "SP 는 공개·결정적이라 예상에 반영");

            RunToEnd(manager, presenter);
            Assert.AreEqual(Team.Player, state.Turn.ActiveTeam);
            Assert.AreEqual(2, state.Turn.TurnNumber);
            Assert.AreEqual(new ResourceAmount(1, 0), Res(state, ResourceKind.MoveCount, a), "이동 횟수 다시 채움");
            Assert.AreEqual(new ResourceAmount(3, 0), Res(state, ResourceKind.MoveBudget, a), "이동 예산 다시 채움 (초기화와 같은 계산식)");
            Assert.AreEqual(new ResourceAmount(10, 0), state.Resources.Get(TestBattle.PlayerSp), "SP 최대치 [임시값]");
            Assert.AreEqual(3, state.Cards.Zone(CardZone.Hand).Count, "2턴부터는 턴마다 2장 (1 + 2)");
            Assert.AreEqual(new ResourceAmount(0, 0), Res(state, ResourceKind.MoveCount, e), "적 턴에 쓴 적 자원은 적 턴 시작에 다시 채운다");
        }

        [Test]
        public void TurnRules_AreSettings()
        {
            var rules = new BattleRules(NumberRules.Default, MovementRules.Default, CardCancelDestination.Hand, new TurnRules(3, 2));
            var setup = new BattleSetup(3, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            for (int i = 0; i < 4; i++) setup.AddCard("x", a, CardZone.Deck);
            setup.SetResource(TestBattle.PlayerSp, 0);
            setup.SetTurn(Team.Enemy, 1);
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1), null, null, null, rules);

            Assert.IsTrue(manager.EndTurn(Team.Enemy).Accepted);
            manager.Update();
            Assert.AreEqual(3, state.Resources.Get(TestBattle.PlayerSp).Current);
            Assert.AreEqual(2, state.Cards.Zone(CardZone.Hand).Count);
        }

        [Test]
        public void EnemyObservation_ExcludesPlayerCardZones()
        {
            var setup = new BattleSetup(3, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            setup.AddCard("x", a, CardZone.Hand);
            setup.AddCard("x", a, CardZone.Deck);
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));

            var enemyView = manager.Observe(Team.Enemy).State;
            foreach (CardZone zone in System.Enum.GetValues(typeof(CardZone)))
                CollectionAssert.IsEmpty(enemyView.Cards.Zone(zone), $"적 관측 장부에는 {zone} 가 없다 (6.3)");
            Assert.AreEqual(1, manager.Observe(Team.Player).State.Cards.Zone(CardZone.Hand).Count);
        }

        [Test]
        public void SimpleEnemyAI_ApproachesInOneBatch_AttacksInRange_EndsTurn()
        {
            var setup = new BattleSetup(8, 3);
            var a = setup.AddUnit("ally", Team.Player, Stats(hp: 20), C(0, 1));
            var near = setup.AddUnit("enemy", Team.Enemy, Stats(attack: 4), C(1, 1));
            var far1 = setup.AddUnit("enemy", Team.Enemy, Stats(move: 3), C(6, 0));
            var far2 = setup.AddUnit("enemy", Team.Enemy, Stats(move: 3), C(7, 2));
            setup.SetTurn(Team.Enemy, 1);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var ai = new SimpleEnemyAI(new SkillActionDefinition("기본 공격", SkillDefinition.BasicAttack(Fixed.FromPercent(100))));

            int submitted = ai.TakeTurn(manager);

            var names = manager.Scheduler.Queued.Select(q => $"{q.Definition.Name}:{q.Args.Actor}").ToList();
            Assert.AreEqual(3, submitted, $"이동 2 + 공격 1 — {string.Join(", ", names)}");
            Assert.AreEqual("턴 종료", manager.Scheduler.Queued[3].Definition.Name, "마지막에 턴 종료");

            manager.Update();
            Assert.AreEqual(2, manager.Scheduler.PlayingGroup.Count, "연속된 적 이동은 재생 묶음 하나 (7.3)");

            RunToEnd(manager, presenter);
            Assert.AreEqual(Fixed.FromInt(16), state.Units.Get(a).Hp, "범위 안의 적만 공격");
            Assert.Less(state.Grid.TryGetPosition(far1, out var p1) ? p1.ManhattanDistance(C(0, 1)) : 99, 7, "가까워졌다");
            Assert.Less(state.Grid.TryGetPosition(far2, out var p2) ? p2.ManhattanDistance(C(0, 1)) : 99, 8, "가까워졌다");
            Assert.AreEqual(Team.Player, state.Turn.ActiveTeam, "턴 종료까지 진행");
            Assert.IsTrue(state.Grid.TryGetPosition(near, out var stay) && stay == C(1, 1), "범위 안의 적은 움직이지 않는다");
        }

        /// <summary>적 AI 대상 무작위 (2026-12-01 [임시]): 범위 안 대상 중에서만, 시드마다 다른 대상이 나올 수 있다. 무작위 원천이 없으면 HP 최저.</summary>
        [Test]
        public void SimpleEnemyAI_RandomTargeting_PicksAmongTargetsInRange()
        {
            var hit = new HashSet<string>();
            for (ulong seed = 1; seed <= 24; seed++)
            {
                var setup = new BattleSetup(6, 3);
                var weak = setup.AddUnit("weak", Team.Player, Stats(hp: 10), C(0, 0));
                var strong = setup.AddUnit("strong", Team.Player, Stats(hp: 30), C(2, 0));
                var outside = setup.AddUnit("outside", Team.Player, Stats(hp: 5), C(5, 2));
                setup.AddUnit("enemy", Team.Enemy, Stats(attack: 4, move: 0), C(1, 0));
                setup.SetTurn(Team.Enemy, 1);
                var state = setup.Build();
                var manager = new ActionManager(state, new SeededRandom(1), null, new ManualPresenter());
                var skill = new SkillActionDefinition("기본 공격", SkillDefinition.BasicAttack(Fixed.FromPercent(100)));
                var ai = new SimpleEnemyAI(_ => new[] { skill }, null, new SeededRandom(seed));
                Assert.AreEqual(AiTargeting.Random, ai.Targeting);

                ai.TakeTurn(manager);
                var target = manager.Scheduler.Queued.First(q => q.Definition.Name == "기본 공격").Args.Targets[0].Unit;
                Assert.AreNotEqual(outside, target, "범위 밖은 고르지 않는다");
                hit.Add(target == weak ? "weak" : target == strong ? "strong" : "?");
            }

            CollectionAssert.AreEquivalent(new[] { "weak", "strong" }, hit, "시드에 따라 두 대상 모두 나온다");
            Assert.AreEqual(AiTargeting.LowestHp, new SimpleEnemyAI(_ => null).Targeting);
        }

        /// <summary>탱커 우선 공격 (2026-12-03 [임시값]): 범위 안 탱커는 가중치 2, 나머지 1 — 여러 시드에서 탱커가 더 자주 맞는다.</summary>
        [Test]
        public void SimpleEnemyAI_TankWeighted_TankPickedMoreOften()
        {
            int tankHits = 0, dealerHits = 0;
            for (ulong seed = 1; seed <= 120; seed++)
            {
                var setup = new BattleSetup(6, 3);
                var dealer = setup.AddUnit("dealer", Team.Player, Stats(hp: 30), C(0, 0));
                var tank = setup.AddUnit("tank", Team.Player,
                    new UnitStats(Fixed.FromInt(30), Fixed.FromInt(3), Fixed.Zero, 3, 4, role: UnitRole.Tank), C(2, 0));
                setup.AddUnit("enemy", Team.Enemy, Stats(attack: 4, move: 0), C(1, 0));
                setup.SetTurn(Team.Enemy, 1);
                var state = setup.Build();
                var manager = new ActionManager(state, new SeededRandom(1), null, new ManualPresenter());
                var skill = new SkillActionDefinition("기본 공격", SkillDefinition.BasicAttack(Fixed.FromPercent(100)));
                var ai = new SimpleEnemyAI(_ => new[] { skill }, null, new SeededRandom(seed));
                Assert.AreEqual(2, ai.Weight(state, tank));
                Assert.AreEqual(1, ai.Weight(state, dealer));

                ai.TakeTurn(manager);
                var target = manager.Scheduler.Queued.First(q => q.Definition.Name == "기본 공격").Args.Targets[0].Unit;
                if (target == tank) tankHits++;
                else if (target == dealer) dealerHits++;
            }

            Assert.AreEqual(120, tankHits + dealerHits);
            Assert.Greater(dealerHits, 0, "탱커가 아니어도 맞을 수 있다 (가중치일 뿐)");
            Assert.Greater(tankHits, dealerHits, $"탱커가 더 자주 맞는다 (탱커 {tankHits}, 딜러 {dealerHits}, 기대 2:1)");
        }
    }
}
