using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Diagnostics;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 장부를 바꾸는 두 개의 문 (설계서 2.3, 2.4, 11.1, 부록 A-2).
    /// 필수 테스트: 문 2 반영 시 연쇄가 다시 일어나지 않음.
    /// </summary>
    public sealed class DoorTests
    {
        private static RuleContext Actual(BattleState state, PassiveCatalog passives = null, IBattleLog log = null) =>
            new RuleContext(state, RuleMode.Actual, new SeededRandom(1), passives, log);

        [Test]
        public void Door1_ComputesWholeChainOnCopy_OriginalUntouched()
        {
            var b = TestBattle.Create(enemyHp: 10);
            string before = StateDump.Describe(b.State);

            var ctx = Actual(b.State);
            var applied = UnitState.ApplyDamage(ctx, b.Enemy1, Fixed.FromInt(15), new DamageInfo(b.Ally1));

            Assert.AreEqual(Fixed.FromInt(10), applied, "HP 보다 큰 피해는 남은 HP 만큼만 적용");
            var copyEnemy = ctx.State.Units.Get(b.Enemy1);
            Assert.IsTrue(copyEnemy.IsDefeated);
            Assert.IsFalse(ctx.State.Grid.IsOnGrid(b.Enemy1), "사망 후 점유 해제");
            Assert.AreEqual(before, StateDump.Describe(b.State), "문 1 은 원본을 바꾸지 않는다");

            // 연쇄의 각 단계가 순서대로 결과 묶음에 기록된다
            var changes = ctx.Bundle.Changes;
            Assert.AreEqual(3, changes.Count);
            Assert.IsInstanceOf<UnitHpChanged>(changes[0]);
            Assert.AreEqual(Fixed.FromInt(-10), ((UnitHpChanged)changes[0]).Delta, "수량은 변화량으로");
            Assert.IsInstanceOf<UnitDefeatedChanged>(changes[1]);
            var moved = (UnitPositionChanged)changes[2];
            Assert.AreEqual(new GridCoord(1, 1), moved.From, "위치는 이전 값 → 새 값으로");
            Assert.IsNull(moved.To);
        }

        [Test]
        public void Door2_ReproducesCopyResult_WithoutRerunningRulesOrReactions()
        {
            var b = TestBattle.Create(enemyHp: 10, enemyPassives: new[] { "counting" });
            var counter = new CountingPassive();
            var passives = new PassiveCatalog(new PassiveBehavior[] { counter });

            var ctx = Actual(b.State, passives);
            UnitState.ApplyDamage(ctx, b.Enemy1, Fixed.FromInt(4), new DamageInfo(b.Ally1));
            UnitState.ApplyDamage(ctx, b.Enemy2, Fixed.FromInt(15), new DamageInfo(b.Ally1));
            Assert.AreEqual(1, counter.DamageTakenCalls);
            Assert.AreEqual(1, counter.DefeatedCalls);

            var log = new RecordingLog();
            int mismatches = ResultApplier.Apply(b.State, ctx.Bundle, log);

            Assert.AreEqual(0, mismatches);
            CollectionAssert.IsEmpty(log.Errors);
            Assert.AreEqual(1, counter.DamageTakenCalls, "문 2 는 반응 지점을 다시 호출하지 않는다");
            Assert.AreEqual(1, counter.DefeatedCalls, "문 2 는 사망 반응도 다시 호출하지 않는다");
            DeepGraph.AssertSameValues(ctx.State, b.State);
        }

        [Test]
        public void Door2_WritesOnlyWhatIsRecorded_NoDeathInferredFromHpZero()
        {
            var b = TestBattle.Create(enemyHp: 10);
            var bundle = new ResultBundle();
            bundle.Add(new UnitHpChanged(b.Enemy1, Fixed.FromInt(-10)));

            ResultApplier.Apply(b.State, bundle, new RecordingLog());

            var enemy = b.Unit(b.Enemy1);
            Assert.AreEqual(Fixed.Zero, enemy.Hp);
            Assert.IsFalse(enemy.IsDefeated, "사망 판정은 규칙(문 1)의 일이다");
            Assert.IsTrue(b.State.Grid.IsOnGrid(b.Enemy1), "점유 해제도 일어나지 않는다");
        }

        [Test]
        public void Door2_MismatchIsLoggedAsBug_AndSkipped()
        {
            var b = TestBattle.Create();
            var bundle = new ResultBundle();
            bundle.Add(new UnitPositionChanged(b.Ally1, new GridCoord(5, 5), new GridCoord(3, 3))); // 이전 위치가 틀림
            bundle.Add(new UnitHpChanged(b.Ally1, Fixed.FromInt(-1)));
            var log = new RecordingLog();

            int mismatches = ResultApplier.Apply(b.State, bundle, log);

            Assert.AreEqual(1, mismatches);
            Assert.AreEqual(1, log.Errors.Count);
            StringAssert.Contains("정합성 불일치", log.Errors[0]);
            Assert.IsTrue(b.State.Grid.TryGetPosition(b.Ally1, out var pos) && pos == new GridCoord(1, 6), "불일치 변화는 적지 않는다");
            Assert.AreEqual(Fixed.FromInt(9), b.Unit(b.Ally1).Hp, "나머지 변화는 적는다");
        }

        [Test]
        public void Door2_QuantityDeltas_KeepReservationsMadeDuringPlayback()
        {
            var b = TestBattle.Create(sp: 10);
            Assert.IsTrue(ResourceSystem.Reserve(b.State, TestBattle.PlayerSp, 2));

            var ctx = Actual(b.State);
            ResourceSystem.ConsumeReserved(ctx, TestBattle.PlayerSp, 2);

            // 재생 중에 새 요청이 원본에 3 을 더 예약했다
            Assert.IsTrue(ResourceSystem.Reserve(b.State, TestBattle.PlayerSp, 3));
            ResultApplier.Apply(b.State, ctx.Bundle, new RecordingLog());

            var sp = b.State.Resources.Get(TestBattle.PlayerSp);
            Assert.AreEqual(8, sp.Current);
            Assert.AreEqual(3, sp.Reserved, "최종값이 아니라 변화량으로 적으므로 새 예약이 살아 있다");
        }

        [Test]
        public void Reservation_IsPlainProcedure_NoOverdraft()
        {
            var b = TestBattle.Create(sp: 3);
            Assert.IsTrue(ResourceSystem.Reserve(b.State, TestBattle.PlayerSp, 2));
            Assert.IsFalse(ResourceSystem.Reserve(b.State, TestBattle.PlayerSp, 2), "이미 예약한 SP 는 다음 요청에서 쓸 수 없다");
            ResourceSystem.Release(b.State, TestBattle.PlayerSp, 2);
            Assert.AreEqual(3, ResourceSystem.Available(b.State, TestBattle.PlayerSp));
        }

        [Test]
        public void ResultBundle_ChangesAreOrdered()
        {
            var b = TestBattle.Create(enemyHp: 3);
            var ctx = Actual(b.State);
            UnitState.ApplyDamage(ctx, b.Enemy1, Fixed.FromInt(1), new DamageInfo(b.Ally1));
            UnitState.ApplyDamage(ctx, b.Enemy2, Fixed.FromInt(2), new DamageInfo(b.Ally1));

            var hp = ctx.Bundle.Changes.OfType<UnitHpChanged>().ToList();
            Assert.AreEqual(b.Enemy1, hp[0].Unit);
            Assert.AreEqual(b.Enemy2, hp[1].Unit);
        }
    }
}
