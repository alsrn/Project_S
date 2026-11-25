using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>반응 지점·연쇄 깊이 상한·동시 발동 순서·수치 계산 단계 (설계서 11.3, 12.3~12.5).</summary>
    public sealed class ReactionAndStatTests
    {
        [Test]
        public void InfiniteReactionChain_StopsAtDepthLimit_AndLogsError()
        {
            // 서로 가시를 가진 두 유닛: 반응이 끝없이 이어진다
            var b = TestBattle.Create(allyHp: 1000, enemyHp: 1000, allyPassives: new[] { "thorns" },
                enemyPassives: new[] { "thorns" });
            var passives = new PassiveCatalog(new PassiveBehavior[] { new ThornsPassive("thorns", 1) });
            var log = new RecordingLog();
            var manager = b.Manager(passives: passives, log: log);

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 1)).Accepted, "예상 계산도 멈추지 않고 끝난다");
            manager.Update();

            Assert.IsTrue(manager.Scheduler.IsIdle);
            Assert.IsTrue(log.Errors.Any(e => e.Contains("연쇄 깊이 상한")), "상한 도달은 버그로 로그");
            var totalDamage = Fixed.FromInt(2000) - b.Unit(b.Ally1).Hp - b.Unit(b.Enemy1).Hp;
            Assert.LessOrEqual(totalDamage.Raw, Fixed.FromInt(RuleContext.MaxReactionDepth * 2 + 1).Raw);
        }

        [Test]
        public void ReactionPassive_IsIncludedInProjection_SameCodeAsActual()
        {
            // 가시 2 를 가진 적을 HP 2 아군이 때리면 아군이 쓰러진다 (설계서 13.7 의 흐름)
            var b = TestBattle.Create(allyHp: 2, enemyHp: 10, enemyPassives: new[] { "thorns" });
            var passives = new PassiveCatalog(new PassiveBehavior[] { new ThornsPassive("thorns", 2) });
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter, passives);

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 1)).Accepted);

            Assert.IsTrue(manager.Project(Team.Player).State.Units.Get(b.Ally1).IsDefeated, "예상 장부에 반응 연쇄가 반영");
            Assert.IsFalse(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, damage: 1)).Accepted,
                "예상상 쓰러진 Actor 의 후속 요청은 최초 Validate 에서 거부");

            manager.Update();
            Assert.AreEqual(Fixed.FromInt(2), b.Unit(b.Ally1).Hp, "재생 중에는 원본 그대로");

            presenter.FinishAll();
            manager.Update();
            Assert.IsTrue(b.Unit(b.Ally1).IsDefeated, "실제 계산도 같은 코드로 같은 결과");
            Assert.AreEqual(Fixed.FromInt(9), b.Unit(b.Enemy1).Hp);
        }

        [Test]
        public void LethalDamage_SkipsVictimDamageTaken_OnlyDeathFires_AfterAttackerReaction()
        {
            var b = TestBattle.Create(enemyHp: 5, allyPassives: new[] { "counting" }, enemyPassives: new[] { "counting" });
            var counter = new CountingPassive();
            var ctx = new RuleContext(b.State, RuleMode.Actual, new SeededRandom(1), new PassiveCatalog(new PassiveBehavior[] { counter }),
                new RecordingLog());

            UnitState.ApplyDamage(ctx, b.Enemy1, Fixed.FromInt(5), new DamageInfo(b.Ally1));

            CollectionAssert.AreEqual(new[] { $"피해를 준 후:{b.Ally1}", $"사망:{b.Enemy1}" }, counter.Calls);
        }

        [Test]
        public void NonLethalDamage_AttackerReactionThenVictimDamageTaken()
        {
            var b = TestBattle.Create(enemyHp: 10, allyPassives: new[] { "counting" }, enemyPassives: new[] { "counting" });
            var counter = new CountingPassive();
            var ctx = new RuleContext(b.State, RuleMode.Actual, new SeededRandom(1), new PassiveCatalog(new PassiveBehavior[] { counter }),
                new RecordingLog());

            UnitState.ApplyDamage(ctx, b.Enemy1, Fixed.FromInt(4), new DamageInfo(b.Ally1));

            CollectionAssert.AreEqual(new[] { $"피해를 준 후:{b.Ally1}", $"피해를 받은 후:{b.Enemy1}" }, counter.Calls);
        }

        [Test]
        public void SimultaneousReactions_ActingTeamFirst_ThenDeployOrder()
        {
            var setup = new BattleSetup(4, 4);
            var e1 = setup.AddUnit("enemy", Team.Enemy, TestBattle.Stats(5));
            var a1 = setup.AddUnit("ally", Team.Player, TestBattle.Stats(5));
            var e2 = setup.AddUnit("enemy", Team.Enemy, TestBattle.Stats(5));
            var a2 = setup.AddUnit("ally", Team.Player, TestBattle.Stats(5));
            var state = setup.Build();

            var order = PassiveRunner.InReactionOrder(state, Team.Enemy, new[] { a2, e2, a1, e1 }).Select(u => u.Id).ToArray();

            CollectionAssert.AreEqual(new[] { e1, e2, a1, a2 }, order);
        }

        [Test]
        public void StatCalculator_MultiplyThenAdd()
        {
            var b = TestBattle.Create(allyPassives: new[] { "x1.2+3" });
            var passives = new PassiveCatalog(new PassiveBehavior[]
                { new ModifierPassive("x1.2+3", Fixed.FromPercent(120), Fixed.FromInt(3)) });

            var result = StatCalculator.Calculate(b.State, passives, Team.Player,
                new StatQuery(StatKind.Damage, b.Ally1, b.Enemy1), Fixed.FromInt(10));

            Assert.AreEqual(Fixed.FromInt(15), result, "10 × 1.2 + 3 = 15 (12.4 예시)");
        }

        [Test]
        public void StatCalculator_MultipliersCompound()
        {
            var b = TestBattle.Create(allyPassives: new[] { "x1.2", "x1.3" });
            var passives = new PassiveCatalog(new PassiveBehavior[]
            {
                new ModifierPassive("x1.2", Fixed.FromPercent(120), Fixed.Zero),
                new ModifierPassive("x1.3", Fixed.FromPercent(130), Fixed.Zero),
            });

            var result = StatCalculator.Calculate(b.State, passives, Team.Player,
                new StatQuery(StatKind.Damage, b.Ally1, b.Enemy1), Fixed.FromInt(10));

            Assert.AreEqual(Fixed.FromRaw(1560), result, "×1.2 와 ×1.3 → ×1.56");
        }

        [Test]
        public void StatCalculator_FeedsActualDamage()
        {
            var b = TestBattle.Create(enemyHp: 30, allyPassives: new[] { "x1.2+3" });
            var passives = new PassiveCatalog(new PassiveBehavior[]
                { new ModifierPassive("x1.2+3", Fixed.FromPercent(120), Fixed.FromInt(3)) });
            var manager = b.Manager(passives: passives);

            manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 10));
            manager.Update();

            Assert.AreEqual(Fixed.FromInt(15), b.Unit(b.Enemy1).Hp);
        }
    }
}
