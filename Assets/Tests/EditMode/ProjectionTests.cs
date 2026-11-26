using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 관측 장부·예상 장부 (설계서 5장, 6장, 부록 A-6): 예상 위치, 예상 사망과 공격 대상 예외, 벽 파괴와 점유 해제,
    /// 예상 계산의 무작위 고정, 디버그용 Queue 정지.
    /// </summary>
    public sealed class ProjectionTests
    {
        private static UnitStats Stats(int hp = 10, int attack = 3, int defense = 0, int area = 3, int move = 4) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(attack), Fixed.FromInt(defense), area, move);

        private static GridCoord C(int x, int y) => new GridCoord(x, y);

        private static List<GridCoord> Path(params (int x, int y)[] steps) => steps.Select(s => C(s.x, s.y)).ToList();

        private static CardActionDefinition Basic(int sp = 1) =>
            new CardActionDefinition(new CardDefinition("basic", "기본 공격", sp, Fixed.FromPercent(100)));

        private static CardZone ZoneOf(BattleState state, CardId card)
        {
            Assert.IsTrue(state.Cards.TryGetZone(card, out var zone));
            return zone;
        }

        private static void RunToEnd(ActionManager manager, ManualPresenter presenter)
        {
            for (int i = 0; i < 20 && !manager.Scheduler.IsIdle; i++)
            {
                manager.Update();
                presenter.FinishAll();
            }

            manager.Update();
        }

        // ---------------- 예상 위치 ----------------

        [Test]
        public void AttackArea_IsCenteredOnProjectedPosition_OriginalPositionUnchangedUntilBoundary()
        {
            var setup = new BattleSetup(6, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20), C(4, 0));
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1), null, new ManualPresenter());
            var card = Basic();

            CollectionAssert.AreEquivalent(new[] { C(0, 0), C(1, 0) }, card.AttackArea(manager.Project(Team.Player), Team.Player, a));

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, Path((1, 0), (2, 0), (3, 0)))).Accepted);

            CollectionAssert.AreEquivalent(new[] { C(2, 0), C(3, 0), C(4, 0) },
                card.AttackArea(manager.Project(Team.Player), Team.Player, a), "범위는 예상 위치 (3,0) 기준 (13.4)");
            Assert.IsTrue(state.Grid.TryGetPosition(a, out var original) && original == C(0, 0), "원본 위치는 그대로");
        }

        // ---------------- 예상 사망과 공격 대상 예외 ----------------

        [Test]
        public void ExpectedDefeatTarget_AcceptedAtFirstValidate_RejectedAtRevalidate_CardAndSpReturned()
        {
            var setup = new BattleSetup(6, 2);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(0, 0));
            var a2 = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(0, 1));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 3), C(1, 0));
            var first = setup.AddCard("basic", a1, CardZone.Hand);
            var second = setup.AddCard("basic", a2, CardZone.Hand);
            setup.SetResource(TestBattle.PlayerSp, 5);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var card = Basic(sp: 2);

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, first, a1, Team.Player, e)).Accepted);
            var projected = manager.Project(Team.Player);
            Assert.IsTrue(projected.State.Units.Get(e).IsDefeated, "예상 장부에 예상 사망이 반영된다 (5.2)");
            Assert.AreEqual(C(1, 0), projected.ExpectedDefeats[e], "쓰러지기 직전 위치를 남긴다");

            var followUp = manager.Submit(CardActionDefinition.Request(card, second, a2, Team.Player, e));
            Assert.IsTrue(followUp.Accepted, "예상으로 쓰러질 적도 최초 Validate 에서는 지정할 수 있다 (CLAUDE.md 예외)");
            Assert.AreEqual(4, state.Resources.Get(TestBattle.PlayerSp).Reserved);

            RunToEnd(manager, presenter);

            Assert.IsTrue(state.Units.Get(e).IsDefeated);
            Assert.AreEqual(CardZone.Discard, ZoneOf(state, first));
            Assert.AreEqual(CardZone.Hand, ZoneOf(state, second), "Revalidate 실패 → 카드는 패로 [잠정] (9.4)");
            Assert.AreEqual(new ResourceAmount(3, 0), state.Resources.Get(TestBattle.PlayerSp), "후속 카드의 SP 는 예약 해제");
        }

        [Test]
        public void ExpectedDefeatTarget_RangeIsMeasuredFromLastPosition_AndOccupancyIsStillReleased()
        {
            var setup = new BattleSetup(6, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(0, 0));
            var far = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(5, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 3), C(1, 0));
            var first = setup.AddCard("basic", a1, CardZone.Hand);
            var farCard = setup.AddCard("basic", far, CardZone.Hand);
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));
            var card = Basic(sp: 0);

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, first, a1, Team.Player, e)).Accepted);

            var outOfRange = manager.Submit(CardActionDefinition.Request(card, farCard, far, Team.Player, e));
            Assert.IsFalse(outOfRange.Accepted);
            StringAssert.Contains("공격 범위", outOfRange.Reason, "예상 사망 대상도 사거리는 그대로 본다");

            var reach = new MoveActionDefinition().Reachable(manager.Project(Team.Player), a1);
            Assert.IsTrue(reach.ContainsKey(C(1, 0)), "점유 해제는 예상에 그대로 반영 — 쓰러질 적의 칸으로 이동 계획 가능");
        }

        [Test]
        public void ExpectedDefeatException_IsOnlyForProjection_DefeatedInOriginalIsRejected()
        {
            var setup = new BattleSetup(4, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(), C(1, 0));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var state = setup.Build();
            state.Units.Get(e).IsDefeated = true;
            state.Grid.RemoveUnit(e);
            var manager = new ActionManager(state, new SeededRandom(1));

            Assert.IsFalse(manager.Submit(CardActionDefinition.Request(Basic(sp: 0), cardId, a, Team.Player, e)).Accepted,
                "이미 쓰러진(관측 장부에서도 쓰러진) 대상은 거부");
        }

        // ---------------- 벽 피해 → 파괴 → 점유 해제 ----------------

        [Test]
        public void WallDamage_DestroysAndReleasesTile_InOrder_OriginalUnchangedUntilBoundary()
        {
            var setup = new BattleSetup(4, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(0, 0));
            var wall = setup.AddMapObject("wall", Fixed.FromInt(3), C(1, 0));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(Basic(sp: 0), cardId, a, Team.Player,
                TargetRef.ForMapObject(wall))).Accepted);
            manager.Update();

            var changes = presenter.Bundles.Single().Changes;
            var kinds = changes.Where(c => c is MapObjectHpChanged || c is MapObjectDestroyedChanged || c is MapObjectPositionChanged)
                .Select(c => c.GetType()).ToList();
            CollectionAssert.AreEqual(new[] { typeof(MapObjectHpChanged), typeof(MapObjectDestroyedChanged), typeof(MapObjectPositionChanged) },
                kinds, "피해 → 파괴 → 점유 해제 순서 (11.1)");
            Assert.IsFalse(state.MapObjects.Get(wall).IsDestroyed, "재생 중 원본은 그대로");
            Assert.AreEqual(OccupantKind.MapObject, state.Grid.GetOccupant(C(1, 0)).Kind);

            presenter.FinishAll();
            manager.Update();

            Assert.IsTrue(state.MapObjects.Get(wall).IsDestroyed);
            Assert.AreEqual(Fixed.Zero, state.MapObjects.Get(wall).Hp);
            Assert.IsTrue(state.Grid.GetOccupant(C(1, 0)).IsEmpty, "파괴되면 칸이 빈다");
        }

        [Test]
        public void WallThatSurvivesProjection_StillBlocksMovePlanning()
        {
            var setup = new BattleSetup(4, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(0, 0));
            var wall = setup.AddMapObject("wall", Fixed.FromInt(4), C(1, 0));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(Basic(sp: 0), cardId, a, Team.Player,
                TargetRef.ForMapObject(wall))).Accepted);

            Assert.AreEqual(Fixed.One, manager.Project(Team.Player).State.MapObjects.Get(wall).Hp, "예상 HP 4 − 3 = 1");
            Assert.IsFalse(manager.Submit(MoveActionDefinition.Request(a, Team.Player, Path((1, 0), (2, 0)))).Accepted,
                "예상으로도 남는 벽은 지나갈 수 없다");
        }

        [Test]
        public void HiddenMapObject_IsRejectedWithSameReasonAsMissingTarget()
        {
            var setup = new BattleSetup(4, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var trap = setup.AddMapObject("trap", Fixed.FromInt(1), C(1, 0), isHidden: true);
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));
            var card = Basic(sp: 0);

            var hidden = manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player, TargetRef.ForMapObject(trap)));
            var missing = manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player,
                TargetRef.ForMapObject(new MapObjectId(99))));

            Assert.IsFalse(hidden.Accepted);
            Assert.AreEqual(missing.Reason, hidden.Reason, "다른 사유를 내면 숨김 요소의 존재가 드러난다 (6.2)");
        }

        // ---------------- 예상 계산의 무작위 ----------------

        [Test]
        public void Projection_AssumesChanceEffectsDoNotTrigger_ActualUsesContextRandom()
        {
            var b = TestBattle.Create(enemyHp: 10, allyPassives: new[] { "lucky" });
            var passives = new PassiveCatalog(new PassiveBehavior[] { new ChanceBonusPassive("lucky", 50, 4) });
            var presenter = new ManualPresenter();
            var manager = new ActionManager(b.State, new AlwaysRandom(), passives, presenter);

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 3)).Accepted);
            Assert.AreEqual(Fixed.FromInt(7), manager.Project(Team.Player).State.Units.Get(b.Enemy1).Hp, "확률 효과는 미발동으로 (5.2)");

            RunToEnd(manager, presenter);
            Assert.AreEqual(Fixed.FromInt(3), b.Unit(b.Enemy1).Hp, "실제 계산은 실행 맥락의 무작위를 쓴다 (5.4)");
        }

        // ---------------- 이동 실패의 같은 Actor 취소 (10.2) ----------------

        [Test]
        public void ProjectedMoveFailure_DropsSameActorFollowUpsFromProjection_OtherActorsKept()
        {
            var setup = new BattleSetup(6, 2);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(1, 0));
            var b = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(1, 1));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20), C(2, 1));
            var blocker = setup.AddUnit("enemy", Team.Enemy, Stats());
            var aCard = setup.AddCard("basic", a, CardZone.Hand);
            var bCard = setup.AddCard("basic", b, CardZone.Hand);
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));
            manager.HoldQueue = true;
            var card = Basic(sp: 0);

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, Path((2, 0), (3, 0)))).Accepted);
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, aCard, a, Team.Player, e)).Accepted, "(3,0) 에서도 E 는 범위 안");
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, bCard, b, Team.Player, e)).Accepted);
            Assert.AreEqual(Fixed.FromInt(14), manager.Project(Team.Player).State.Units.Get(e).Hp);

            state.Grid.PlaceUnit(blocker, C(2, 0)); // 원본에서 A 의 경로가 막혔다 (공개 정보)

            var projected = manager.Project(Team.Player);
            Assert.AreEqual(C(1, 0), projected.State.Grid.TryGetPosition(a, out var pos) ? pos : default, "예상에서도 이동 실패");
            Assert.AreEqual(Fixed.FromInt(17), projected.State.Units.Get(e).Hp,
                "A 의 카드는 실제로 취소될 것이므로 예상에서 뺀다 — B 의 카드만 반영 (10.2)");

            manager.HoldQueue = false;
            manager.Update();
            Assert.AreEqual(Fixed.FromInt(17), state.Units.Get(e).Hp, "실제 결과도 같다");
        }

        [Test]
        public void ProjectedMoveInterruption_DropsSameActorFollowUpsFromProjection()
        {
            var setup = new BattleSetup(6, 2);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(1, 0), new[] { "stop" });
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20), C(2, 1));
            var aCard = setup.AddCard("basic", a, CardZone.Hand);
            var state = setup.Build();
            var passives = new PassiveCatalog(new PassiveBehavior[] { new StopOnTilePassive("stop", C(2, 0)) });
            var manager = new ActionManager(state, new SeededRandom(1), passives);
            manager.HoldQueue = true;
            var card = new CardActionDefinition(new CardDefinition("basic", "기본 공격", 0, Fixed.FromPercent(100)), null, passives);

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, Path((2, 0), (3, 0)))).Accepted);
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, aCard, a, Team.Player, e)).Accepted,
                "같은 Actor 의 새 요청은 받는다 — 취소는 실행 쪽 정책이다");

            var projected = manager.Project(Team.Player);
            Assert.AreEqual(C(2, 0), projected.State.Grid.TryGetPosition(a, out var pos) ? pos : default, "공개된 반응으로 (2,0) 에서 중단");
            Assert.AreEqual(Fixed.FromInt(20), projected.State.Units.Get(e).Hp, "중단된 이동의 같은 Actor 후속은 예상에서 뺀다");
        }

        /// <summary>정해진 칸에 들어서면 이동을 중단시키는 공개 반응 (덫 대역, 숨김 아님).</summary>
        private sealed class StopOnTilePassive : PassiveBehavior
        {
            private readonly GridCoord at;

            public StopOnTilePassive(string id, GridCoord at)
            {
                Id = id;
                this.at = at;
            }

            public override string Id { get; }

            public override void OnTileEntered(RuleContext ctx, UnitId owner, UnitId mover, GridCoord coord)
            {
                if (mover == owner && coord == at) ctx.Interrupt("시험: 이 칸에서 멈춤");
            }
        }

        // ---------------- 디버그용 Queue 정지 ----------------

        [Test]
        public void HoldQueue_KeepsActionsQueued_ReleaseNextRunsOneAtATime_SameResult()
        {
            var b = TestBattle.Create(enemyHp: 10);
            var manager = b.Manager();
            manager.HoldQueue = true;

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 2, cost: 1)).Accepted);
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 3, cost: 1)).Accepted);
            manager.Update();

            Assert.AreEqual(2, manager.Scheduler.Queued.Count, "정지 중에는 앞에 아무것도 없어도 실행하지 않는다");
            Assert.AreEqual(Fixed.FromInt(10), b.Unit(b.Enemy1).Hp);
            Assert.AreEqual(2, b.State.Resources.Get(TestBattle.PlayerSp).Reserved, "예약은 Commit 때 이미 잡혀 있다");
            Assert.AreEqual(Fixed.FromInt(5), manager.Project(Team.Player).State.Units.Get(b.Enemy1).Hp, "예상 장부는 평소와 같다");

            manager.ReleaseNext();
            manager.Update();
            Assert.AreEqual(Fixed.FromInt(8), b.Unit(b.Enemy1).Hp, "하나만 실행");
            Assert.AreEqual(1, manager.Scheduler.Queued.Count);

            manager.HoldQueue = false;
            manager.Update();
            Assert.AreEqual(Fixed.FromInt(5), b.Unit(b.Enemy1).Hp, "정지를 풀면 남은 Queue 가 이어서 실행");
            Assert.IsTrue(manager.Scheduler.IsIdle);
        }

        /// <summary>확률 chance% 로 피해를 준 뒤 같은 대상에게 추가 피해. 추가 피해는 출처 없음이라 다시 반응하지 않는다.</summary>
        private sealed class ChanceBonusPassive : PassiveBehavior
        {
            private readonly Fixed chance;
            private readonly Fixed bonus;

            public ChanceBonusPassive(string id, int chancePercent, int bonus)
            {
                Id = id;
                chance = Fixed.FromPercent(chancePercent);
                this.bonus = Fixed.FromInt(bonus);
            }

            public override string Id { get; }

            public override void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent e)
            {
                if (e.Attacker != owner || !ctx.Random.Roll(chance)) return;
                UnitState.ApplyDamage(ctx, e.Target, bonus, new DamageInfo(UnitId.None));
            }
        }
    }

    /// <summary>모든 확률 판정이 발동하는 무작위 (테스트용).</summary>
    internal sealed class AlwaysRandom : IRandomSource
    {
        public bool Roll(Fixed chance) => chance > Fixed.Zero;
        public int Range(int maxExclusive) => 0;
    }
}
