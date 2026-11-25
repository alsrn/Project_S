using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Display;

namespace ProjectS.Core.Tests
{
    /// <summary>UI 표시 창구와 수치 정수화 규칙 (설계서 4.3, 4.4, 12.4, 부록 A-4).</summary>
    public sealed class DisplayTests
    {
        [Test]
        public void Window_ReturnsOriginalValue_ChangesOnlyAtBoundary_ProjectedShowsPending()
        {
            var b = TestBattle.Create(enemyHp: 10, sp: 10);
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter);
            var display = new BattleDisplay(manager);

            manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 4, cost: 2));
            manager.Update(); // 사본 계산 완료, 재생 중

            var during = display.Snapshot(Team.Player);
            Assert.IsTrue(during.TryGetUnit(b.Enemy1, out var enemy));
            Assert.AreEqual(10, enemy.Hp, "경계 전에는 원본 값 (4.3 표)");
            Assert.AreEqual(6, enemy.ProjectedHp, "예상 값은 예약된 행동을 가정");
            Assert.IsTrue(enemy.HasPendingChange);
            var sp = during.GetResource(TestBattle.PlayerSp);
            Assert.AreEqual(10, sp.Current);
            Assert.AreEqual(8, sp.Available, "예약분은 Commit 때 잡혀 있다");

            presenter.FinishAll();
            manager.Update();

            var after = display.Snapshot(Team.Player);
            after.TryGetUnit(b.Enemy1, out enemy);
            Assert.AreEqual(6, enemy.Hp, "경계에서 바뀐다");
            Assert.IsFalse(enemy.HasPendingChange);
            Assert.AreEqual(8, after.GetResource(TestBattle.PlayerSp).Current);
        }

        [Test]
        public void Window_AppliesDisplayRounding_InOnePlace()
        {
            var b = TestBattle.Create(enemyHp: 10);
            var manager = b.Manager();
            manager.Submit(new ActionRequest(new DebugStrikeAction(Fixed.FromRaw(250), 0),
                new ActionArgs(ActionSource.Player, Team.Player, b.Ally1,
                    new[] { TargetRef.ForUnit(b.Enemy1) })));
            manager.Update(); // 실제 HP 7.50

            new BattleDisplay(manager).Snapshot(Team.Player).TryGetUnit(b.Enemy1, out var floor);
            new BattleDisplay(manager, new NumberRules(RoundingMode.HalfAwayFromZero, RoundingMode.Floor))
                .Snapshot(Team.Player).TryGetUnit(b.Enemy1, out var nearest);

            Assert.AreEqual(Fixed.FromRaw(750), b.Unit(b.Enemy1).Hp, "내부는 소수점 유지");
            Assert.AreEqual(7, floor.Hp, "기본 표기는 버림");
            Assert.AreEqual(8, nearest.Hp, "표기 방식은 설정값으로 바꾼다");
        }

        [Test]
        public void Window_HidesUnobservedInformation_SameAsObservedLedger()
        {
            var b = TestBattle.Create();
            var manager = b.Manager();
            var snapshot = new BattleDisplay(manager).Snapshot(Team.Player);

            Assert.AreEqual(manager.Observe(Team.Player).State.Units.Count, snapshot.Units.Count,
                "창구의 현재 값은 그 진영의 관측 장부에서 온다 (6.1)");
        }

        [TestCase(250, RoundingMode.Floor, 2)]
        [TestCase(250, RoundingMode.Ceiling, 3)]
        [TestCase(250, RoundingMode.TowardZero, 2)]
        [TestCase(250, RoundingMode.HalfAwayFromZero, 3)]
        [TestCase(249, RoundingMode.HalfAwayFromZero, 2)]
        [TestCase(-150, RoundingMode.Floor, -2)]
        [TestCase(-150, RoundingMode.Ceiling, -1)]
        [TestCase(-150, RoundingMode.TowardZero, -1)]
        [TestCase(-150, RoundingMode.HalfAwayFromZero, -2)]
        [TestCase(300, RoundingMode.Ceiling, 3)]
        public void Fixed_ToLong_FollowsRoundingMode(long raw, RoundingMode mode, long expected)
        {
            Assert.AreEqual(expected, Fixed.FromRaw(raw).ToLong(mode));
        }

        [Test]
        public void ResourceAmount_FloorsByDefault_AndNeverGoesBelowZero()
        {
            var rules = NumberRules.Default;
            Assert.AreEqual(2, rules.ToResourceAmount(Fixed.FromRaw(290)), "카드 비용 2.9 → 2");
            Assert.AreEqual(0, rules.ToResourceAmount(Fixed.FromRaw(-150)), "하한 0 — 음수 비용은 쓰지 않는다");

            var ceiling = new NumberRules(RoundingMode.Floor, RoundingMode.Ceiling);
            Assert.AreEqual(3, ceiling.ToResourceAmount(Fixed.FromRaw(210)), "방식은 설정값으로 바꾼다");
        }
    }
}
