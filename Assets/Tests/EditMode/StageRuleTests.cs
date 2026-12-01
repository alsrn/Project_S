using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>승리·패배 판정 (설계서 1.2 StageRuleEvaluator, 10.3, CLAUDE.md 동시 전멸) — B-1.</summary>
    public sealed class StageRuleTests
    {
        /// <summary>대상들에게 적힌 순서대로 큰 피해를 준다 — 사망 순서를 테스트가 정한다.</summary>
        private sealed class OrderedKillAction : ActionDefinition
        {
            public override string Name => "순서 처치";
            public override ActionCategory Category => ActionCategory.Card;
            public override Judgement Judge(JudgeContext context, ActionArgs args) => Judgement.Ok;

            public override void Execute(RuleContext ctx, ActionArgs args)
            {
                foreach (var target in args.Targets)
                    UnitState.ApplyDamage(ctx, target.Unit, Fixed.FromInt(1000), new DamageInfo(args.Actor));
            }
        }

        private static ActionManager Manager(BattleState state, StageRules stage) =>
            new ActionManager(state, new SeededRandom(3), null, null, null, null, stage);

        private static void Run(ActionManager manager)
        {
            for (int i = 0; i < 20 && !manager.Scheduler.IsIdle && !manager.IsShutdown; i++) manager.Update();
        }

        [Test]
        public void LastEnemyDefeated_Victory_StopsBattle()
        {
            var b = TestBattle.Create(enemyHp: 5);
            var manager = Manager(b.State, new StageRules(10));

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, 10)).Accepted);
            Run(manager);
            Assert.IsFalse(manager.Outcome.IsDecided, "적이 하나 남았다");

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, 10)).Accepted);
            Run(manager);

            Assert.AreEqual(StageResult.Victory, manager.Outcome.Result);
            Assert.IsTrue(manager.IsShutdown, "판정이 나면 전투를 끝낸다");
            Assert.IsFalse(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, 1)).Accepted);
        }

        [Test]
        public void SimultaneousWipe_FirstWipedTeamLoses()
        {
            foreach (bool enemyFirst in new[] { true, false })
            {
                var setup = new BattleSetup(4, 4);
                var ally = setup.AddUnit("ally", Team.Player, TestBattle.Stats(10), new GridCoord(0, 0));
                var enemy = setup.AddUnit("enemy", Team.Enemy, TestBattle.Stats(10), new GridCoord(3, 3));
                setup.SetTurn(Team.Neutral, 1);
                var manager = Manager(setup.Build(), new StageRules(10));

                var order = enemyFirst ? new[] { enemy, ally } : new[] { ally, enemy };
                var request = new ActionRequest(new OrderedKillAction(),
                    new ActionArgs(ActionSource.Player, Team.Player, ally, order.Select(TargetRef.ForUnit)));
                Assert.IsTrue(manager.Submit(request).Accepted);
                Run(manager);

                Assert.AreEqual(enemyFirst ? StageResult.Victory : StageResult.Defeat, manager.Outcome.Result,
                    "결과 묶음의 사망 순서에서 먼저 전멸한 진영이 패배");
            }
        }

        [Test]
        public void AllAlliesDefeated_Defeat()
        {
            var b = TestBattle.Create(allyHp: 5);
            var manager = Manager(b.State, new StageRules(10));
            var request = new ActionRequest(new OrderedKillAction(),
                new ActionArgs(ActionSource.Player, Team.Player, b.Ally1, new[] { TargetRef.ForUnit(b.Ally1), TargetRef.ForUnit(b.Ally2) }));
            Assert.IsTrue(manager.Submit(request).Accepted);
            Run(manager);

            Assert.AreEqual(StageResult.Defeat, manager.Outcome.Result);
            StringAssert.Contains("아군 전멸", manager.Outcome.Reason);
        }

        [Test]
        public void TurnLimit_DefeatWhenNextPlayerTurnWouldExceedLimit()
        {
            var b = TestBattle.Create();
            var manager = Manager(b.State, new StageRules(1));

            Assert.IsTrue(manager.EndTurn(Team.Player).Accepted);
            Run(manager);
            Assert.IsFalse(manager.Outcome.IsDecided, "1턴의 적 턴은 아직 제한 안이다");
            Assert.AreEqual(Team.Enemy, b.State.Turn.ActiveTeam);

            Assert.IsTrue(manager.EndTurn(Team.Enemy).Accepted);
            Run(manager);
            Assert.AreEqual(StageResult.Defeat, manager.Outcome.Result);
            Assert.AreEqual(2, b.State.Turn.TurnNumber, "턴 종료가 반영된 시점에 판정한다");
            Assert.IsTrue(manager.IsShutdown, "뒤의 턴 시작은 실행하지 않는다");
            Assert.AreEqual(0, manager.Scheduler.Queued.Count);
        }

        [Test]
        public void WithoutStageRules_NoJudgement()
        {
            var b = TestBattle.Create(enemyHp: 1);
            var manager = b.Manager();
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, 5)).Accepted);
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, 5)).Accepted);
            Run(manager);
            Assert.IsFalse(manager.Outcome.IsDecided);
            Assert.IsFalse(manager.IsShutdown);
        }
    }
}
