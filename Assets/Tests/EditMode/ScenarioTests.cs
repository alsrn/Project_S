using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 설계서 13장 핵심 동작 시나리오 A~G. 기능이 붙는 대로 Ignore 를 풀고 채운다.
    /// 각 사례는 디버그 패널(CoreDebugPanel)에도 버튼으로 추가한다.
    /// </summary>
    public sealed class ScenarioTests
    {
        private static UnitStats Stats(int hp = 10, int attack = 3) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(attack), Fixed.Zero, 3, 4);

        private static GridCoord C(int x, int y) => new GridCoord(x, y);

        private static CardActionDefinition Basic() =>
            new CardActionDefinition(new CardDefinition("basic", "기본 공격", 0, Fixed.FromPercent(100)));

        /// <summary>13.1: 벽 파괴가 예상되는 공격을 예약하면, 그 예상 장부에서 벽 너머 이동을 계획·Commit 할 수 있다.</summary>
        [Test]
        public void A_AttackWall_ThenMoveBeyond()
        {
            var setup = new BattleSetup(5, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var wall = setup.AddMapObject("wall", Fixed.FromInt(3), C(1, 0));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var move = new MoveActionDefinition();
            var path = new[] { C(1, 0), C(2, 0), C(3, 0) };

            Assert.IsFalse(move.Reachable(manager.Project(Team.Player), a).ContainsKey(C(3, 0)), "벽이 있으면 너머로 못 간다");

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(Basic(), cardId, a, Team.Player,
                TargetRef.ForMapObject(wall))).Accepted);
            var projected = manager.Project(Team.Player);
            Assert.IsTrue(projected.State.MapObjects.Get(wall).IsDestroyed, "예상 장부: 벽 파괴");
            Assert.IsTrue(projected.State.Grid.GetOccupant(C(1, 0)).IsEmpty, "예상 장부: 점유 해제");
            Assert.IsTrue(move.Reachable(projected, a).ContainsKey(C(3, 0)), "벽 너머 목적지를 고를 수 있다");
            CollectionAssert.AreEqual(path, move.SuggestPath(projected, a, C(3, 0)));

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, path)).Accepted, "최초 Validate 는 예상 장부 기준");
            Assert.AreEqual(3, state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveBudget, a)).Reserved, "경로 길이만큼 예약");

            manager.Update();
            Assert.IsFalse(state.MapObjects.Get(wall).IsDestroyed, "공격 반영 시점 전까지 원본은 그대로");

            presenter.FinishAll();
            manager.Update();
            Assert.IsTrue(state.MapObjects.Get(wall).IsDestroyed, "공격의 경계에서 벽 파괴 반영");
            Assert.AreEqual(ActionStatus.Playing, manager.Scheduler.Playing?.Status, "이동은 원본으로 Revalidate 를 통과해 재생 중");

            presenter.FinishAll();
            manager.Update();
            Assert.IsTrue(state.Grid.TryGetPosition(a, out var end) && end == C(3, 0));
        }

        /// <summary>13.2: 숨겨진 덫은 예상에 드러나지 않고, 실제 계산에서 발동해 이동 중단·예산 0·후속 취소·발견이 경계에서 한 번에 반영된다.</summary>
        [Test]
        public void B_TrapTriggersDuringMove()
        {
            var setup = new BattleSetup(5, 2);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20), C(4, 1));
            var trap = setup.AddTrap(C(2, 0));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, new[] { C(1, 0), C(2, 0), C(3, 0) })).Accepted);
            var projected = manager.Project(Team.Player);
            Assert.IsTrue(projected.State.Grid.TryGetPosition(a, out var expected) && expected == C(3, 0), "예상에서 덫은 발동하지 않는다");
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(Basic(), cardId, a, Team.Player, e)).Accepted);
            var followUp = manager.Scheduler.Queued[1];

            manager.Update();
            var changes = presenter.Bundles.Single().Changes;
            Assert.IsTrue(changes.OfType<MapObjectDiscovered>().Any(), "사본 계산에서 발동·발견 확정");
            Assert.IsFalse(state.Discovery.IsDiscovered(trap), "덫 연출 전에는 원본에 드러나지 않는다");
            Assert.IsFalse(manager.Observe(Team.Player).State.MapObjects.TryGet(trap, out _), "UI 에도 드러나지 않는다");
            Assert.AreEqual(ActionStatus.Queued, followUp.Status, "Queue 아이콘도 경계 전에는 그대로 (4.3)");

            presenter.FinishAll();
            manager.Update();

            Assert.IsTrue(state.Grid.TryGetPosition(a, out var stop) && stop == C(2, 0), "덫 칸에서 멈춤, 진행한 칸은 유지");
            Assert.AreEqual(new ResourceAmount(0, 0), state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveCount, a)), "이동 횟수 소모");
            Assert.AreEqual(0, ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveBudget, a)), "덫이면 예산 0");
            Assert.AreEqual(ActionStatus.Cancelled, followUp.Status, "같은 Actor 후속 취소");
            Assert.IsTrue(state.Discovery.IsDiscovered(trap));
            Assert.IsTrue(manager.Observe(Team.Player).State.MapObjects.TryGet(trap, out _), "다시 계산한 관측 장부에 덫이 나타난다");
        }

        /// <summary>13.3: 예상은 치명타 미발동 기준. 실제 치명타로 대상이 먼저 쓰러지면 후속 공격은 Revalidate 실패, 다른 행동은 그대로.</summary>
        [Test]
        public void C_UnexpectedCritical()
        {
            var b = TestBattle.Create(enemyHp: 6, allyPassives: new[] { "crit" });
            var passives = new PassiveCatalog(new PassiveBehavior[] { new CritPassive("crit", 50, 3) });
            var presenter = new ManualPresenter();
            var manager = new ActionManager(b.State, new AlwaysRandom(), passives, presenter);

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 3)).Accepted);
            Assert.AreEqual(Fixed.FromInt(3), manager.Project(Team.Player).State.Units.Get(b.Enemy1).Hp, "치명타 미발동 기준");
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 1)).Accepted, "생존 예상이라 후속 공격 예약 가능");
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, damage: 1)).Accepted);
            var followUp = manager.Scheduler.Queued[1];
            var other = manager.Scheduler.Queued[2];

            for (int i = 0; i < 10 && !manager.Scheduler.IsIdle; i++)
            {
                manager.Update();
                presenter.FinishAll();
            }

            manager.Update();
            Assert.IsTrue(b.Unit(b.Enemy1).IsDefeated, "실제 치명타로 먼저 쓰러짐");
            Assert.AreEqual(ActionStatus.Failed, followUp.Status, "필수 대상이 없어 실행 전 실패");
            Assert.AreEqual(ActionStatus.Completed, other.Status, "이동 실패가 아니므로 다른 행동은 일괄 취소하지 않는다");
        }

        /// <summary>13.4: 예상 위치를 기준으로 카드의 범위·최초 Validate, 원본 위치는 경계에서 바뀌고 카드 차례에 원본으로 Revalidate.</summary>
        [Test]
        public void D_CardAfterProjectedMove()
        {
            var setup = new BattleSetup(8, 4);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(2, 3));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20), C(6, 3));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var card = Basic();

            Assert.IsFalse(manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player, e)).Accepted, "지금 위치에서는 범위 밖");

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, new[] { C(3, 3), C(4, 3), C(5, 3) })).Accepted);
            Assert.IsTrue(card.AttackArea(manager.Project(Team.Player), Team.Player, a).Contains(C(6, 3)), "범위 표시는 예상 위치 (5,3) 기준");
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player, e)).Accepted, "최초 Validate 도 예상 위치 기준");

            manager.Update();
            Assert.IsTrue(state.Grid.TryGetPosition(a, out var during) && during == C(2, 3), "이동 연출 중에도 원본은 (2,3)");

            presenter.FinishAll();
            manager.Update();
            Assert.IsTrue(state.Grid.TryGetPosition(a, out var after) && after == C(5, 3), "경계에서 (5,3) 반영");

            presenter.FinishAll();
            manager.Update();
            Assert.AreEqual(Fixed.FromInt(17), state.Units.Get(e).Hp, "카드는 원본 위치 (5,3) 로 Revalidate 통과");
        }

        /// <summary>13.5: 이동 연출 중 카드 요청은 승인(공개 정보 기준 예상), 이동 요청은 거부. 경계에서 덫·취소가 한 번에, 카드 SP 예약은 유지.</summary>
        [Test]
        public void E_InputDuringPlayback()
        {
            var setup = new BattleSetup(6, 3);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var b = setup.AddUnit("ally", Team.Player, Stats(), C(0, 2));
            var c = setup.AddUnit("ally", Team.Player, Stats(), C(5, 2));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20), C(1, 2));
            setup.AddTrap(C(2, 0));
            var aCard = setup.AddCard("basic", a, CardZone.Hand);
            var bCard = setup.AddCard("basic", b, CardZone.Hand);
            setup.SetResource(TestBattle.PlayerSp, 5);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var card = new CardActionDefinition(new CardDefinition("basic", "기본 공격", 2, Fixed.FromPercent(100)));

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, new[] { C(1, 0), C(2, 0), C(3, 0) })).Accepted);
            Assert.IsFalse(manager.Submit(CardActionDefinition.Request(card, aCard, a, Team.Player, e)).Accepted,
                "확인용: 예상 위치 (3,0) 에서 E 는 범위 밖");
            manager.Update();
            Assert.IsTrue(manager.Scheduler.IsPlayerMovePlaying, "A 이동 연출 중 (사본 계산상 A 는 덫에서 멈춤)");

            Assert.IsTrue(manager.Project(Team.Player).State.Grid.TryGetPosition(a, out var expected) && expected == C(3, 0),
                "재생 중인 이동도 공개 정보 기준으로 다시 예상 — 목적지 도착 (5.1)");
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, bCard, b, Team.Player, e)).Accepted, "B 카드 승인 (4.5)");
            Assert.AreEqual(2, state.Resources.Get(TestBattle.PlayerSp).Reserved, "SP 는 원본에 즉시 예약");

            int rejectedBefore = manager.RejectedMovesWhilePlaying;
            var cMove = manager.Submit(MoveActionDefinition.Request(c, Team.Player, new[] { C(4, 2) }));
            Assert.IsFalse(cMove.Accepted, "C 이동 거부 (플레이어 유닛 이동 연출 중)");
            Assert.IsNotNull(cMove.Reason);
            Assert.AreEqual(rejectedBefore + 1, manager.RejectedMovesWhilePlaying, "거부 로그");

            presenter.FinishAll();
            manager.Update();

            Assert.IsTrue(state.Grid.TryGetPosition(a, out var stop) && stop == C(2, 0), "A 의 위치·덫이 경계에서 반영");
            Assert.AreEqual(2, state.Resources.Get(TestBattle.PlayerSp).Reserved, "A 반영 뒤에도 B 카드의 SP 예약은 그대로 (변화량 기록)");
        }

        /// <summary>
        /// 13.6: 연속된 적 이동은 재생 묶음 하나. 묶음 사본 위에서 직렬로 Revalidate·계산하므로 두 번째 적은 첫 번째 적의 결과 위에서 계산되고,
        /// 원본 반영은 묶음 전체의 경계에서 한 번에 한다. 묶음 안의 한 적이 막혀도 나머지는 계속 계산한다.
        /// </summary>
        [Test]
        public void F_EnemyMoveBatch()
        {
            var setup = new BattleSetup(6, 3);
            setup.AddUnit("ally", Team.Player, Stats(), C(0, 1));
            var e1 = setup.AddUnit("enemy", Team.Enemy, Stats(), C(4, 0));
            var e2 = setup.AddUnit("enemy", Team.Enemy, Stats(), C(5, 1));
            setup.SetTurn(Team.Enemy, 1);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);

            // E2 의 도착 칸 (4,0) 은 원본에서는 E1 이 서 있다 — 묶음 사본에서 E1 이 먼저 비켜야 멈출 수 있다
            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(e1, Team.Enemy, new[] { C(4, 1) }, source: ActionSource.Enemy)).Accepted);
            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(e2, Team.Enemy, new[] { C(5, 0), C(4, 0) }, source: ActionSource.Enemy)).Accepted);
            var queued = manager.Scheduler.Queued.ToList();

            manager.Update();

            CollectionAssert.AreEqual(new[] { queued[0], queued[1] }, manager.Scheduler.PlayingGroup.ToList(), "E1·E2 가 한 묶음으로 동시에 재생");
            Assert.AreEqual(2, presenter.Started, "묶음의 연출이 함께 시작");
            Assert.IsTrue(state.Grid.TryGetPosition(e1, out var e1Now) && e1Now == C(4, 0), "재생 중에는 원본 그대로");

            presenter.FinishAll();
            manager.Update();

            Assert.IsTrue(state.Grid.TryGetPosition(e1, out var e1End) && e1End == C(4, 1));
            Assert.IsTrue(state.Grid.TryGetPosition(e2, out var e2End) && e2End == C(4, 0), "묶음 사본 위에서 직렬 계산 — E1 이 비운 칸에 멈춤");
            Assert.AreEqual(ActionStatus.Completed, queued[0].Status);
            Assert.AreEqual(ActionStatus.Completed, queued[1].Status);
        }

        [Test]
        public void F_EnemyMoveBatch_FailedMemberDoesNotStopTheRest()
        {
            var setup = new BattleSetup(6, 3);
            setup.AddUnit("ally", Team.Player, Stats(), C(0, 1));
            var e1 = setup.AddUnit("enemy", Team.Enemy, Stats(), C(5, 0));
            var e2 = setup.AddUnit("enemy", Team.Enemy, Stats(), C(5, 2));
            var wallSpot = C(4, 0);
            setup.SetTurn(Team.Enemy, 1);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(e1, Team.Enemy, new[] { wallSpot }, source: ActionSource.Enemy)).Accepted);
            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(e2, Team.Enemy, new[] { C(4, 2) }, source: ActionSource.Enemy)).Accepted);
            var queued = manager.Scheduler.Queued.ToList();
            var player = state.Units.InDeployOrder(Team.Player).First().Id;
            state.Grid.RemoveUnit(player);
            state.Grid.PlaceUnit(player, wallSpot); // 원본에서 E1 의 도착 칸이 막혔다

            manager.Update();
            Assert.AreEqual(ActionStatus.Failed, queued[0].Status, "E1 은 묶음 사본에서 Revalidate 실패");
            CollectionAssert.AreEqual(new[] { queued[1] }, manager.Scheduler.PlayingGroup.ToList(), "나머지는 계속");

            presenter.FinishAll();
            manager.Update();
            Assert.IsTrue(state.Grid.TryGetPosition(e2, out var end) && end == C(4, 2));
        }

        /// <summary>
        /// 13.7: 가시(피해를 받은 후 공격자에게 2) 를 가진 적 B, HP 2 인 아군 A.
        /// 발견 전: 예상에 가시가 없어 A 의 후속 요청이 승인되고, 실제로 A 가 쓰러져 후속 요청은 Revalidate 에서 실패한다. 첫 발동으로 발견.
        /// 발견 후 (다음 시도): 예상에 가시 연쇄가 반영되어 A 의 후속 요청이 최초 Validate 에서 거부된다.
        /// </summary>
        [Test]
        public void G_PassiveChainAndPreview()
        {
            var passives = new PassiveCatalog(new PassiveBehavior[] { new ThornsPassive("thorns", 2) });

            // 발견 전
            var b = TestBattle.Create(allyHp: 2, enemyHp: 10, enemyPassives: new[] { "thorns" }, enemyPassivesDiscovered: false);
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter, passives);

            CollectionAssert.DoesNotContain(manager.Observe(Team.Player).State.Units.Get(b.Enemy1).PassiveIds, "thorns",
                "발견하지 않은 적 패시브는 관측 장부에 없다");
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 1)).Accepted);
            Assert.IsFalse(manager.Project(Team.Player).State.Units.Get(b.Ally1).IsDefeated, "미리보기에 가시가 드러나지 않는다");
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, damage: 1)).Accepted, "생존 예상이라 후속 요청 승인");
            var followUp = manager.Scheduler.Queued[1];

            for (int i = 0; i < 10 && !manager.Scheduler.IsIdle; i++)
            {
                manager.Update();
                presenter.FinishAll();
            }

            manager.Update();
            Assert.IsTrue(b.Unit(b.Ally1).IsDefeated, "실제 계산에서는 가시가 발동");
            Assert.AreEqual(ActionStatus.Failed, followUp.Status, "남은 행동은 Revalidate 에서 실패");
            Assert.AreEqual(Fixed.FromInt(10), b.Unit(b.Enemy2).Hp);
            CollectionAssert.AreEqual(new[] { new PassiveDiscoveryKey("enemy", "thorns") }, manager.DiscoveredPassives.ToArray(),
                "첫 발동으로 발견");
            CollectionAssert.Contains(manager.Observe(Team.Player).State.Units.Get(b.Enemy1).PassiveIds, "thorns");

            // 발견 후 — 발견 기록을 다음 시도로 넘긴다 (덫과 같은 방식)
            var setup = new BattleSetup(8, 8);
            var a = setup.AddUnit("ally", Team.Player, TestBattle.Stats(2), new GridCoord(1, 6));
            var e1 = setup.AddUnit("enemy", Team.Enemy, TestBattle.Stats(10), new GridCoord(1, 1), new[] { "thorns" });
            var e2 = setup.AddUnit("enemy", Team.Enemy, TestBattle.Stats(10), new GridCoord(2, 1), new[] { "thorns" });
            foreach (var key in manager.DiscoveredPassives) setup.MarkDiscovered(key);
            setup.SetTurn(Team.Player, 1);
            var retry = new ActionManager(setup.Build(), new SeededRandom(7), passives, new ManualPresenter());

            Assert.IsTrue(retry.Submit(TestBattle.Strike(a, e1, damage: 1)).Accepted);
            Assert.IsTrue(retry.Project(Team.Player).State.Units.Get(a).IsDefeated, "발견된 패시브는 예상에 반영 (같은 코드)");
            Assert.IsFalse(retry.Submit(TestBattle.Strike(a, e2, damage: 1)).Accepted, "예상상 쓰러진 Actor 의 후속 요청은 거부");
        }

        /// <summary>치명타 대역: 확률 chance% 로 같은 대상에게 추가 피해. 추가 피해는 출처 없음이라 다시 반응하지 않는다.</summary>
        private sealed class CritPassive : PassiveBehavior
        {
            private readonly Fixed chance;
            private readonly Fixed bonus;

            public CritPassive(string id, int chancePercent, int bonus)
            {
                Id = id;
                chance = Fixed.FromPercent(chancePercent);
                this.bonus = Fixed.FromInt(bonus);
            }

            public override string Id { get; }

            public override void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent damage)
            {
                if (damage.Attacker != owner || !ctx.Random.Roll(chance)) return;
                UnitState.ApplyDamage(ctx, damage.Target, bonus, new DamageInfo(UnitId.None));
            }
        }
    }
}
