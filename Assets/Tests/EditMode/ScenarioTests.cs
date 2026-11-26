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

        [Test, Ignore("이동 행동, 덫, 관측 장부의 숨김 요소 제거, 발견 기록이 필요")]
        public void B_TrapTriggersDuringMove() { }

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

        [Test, Ignore("이동 행동과 덫이 필요 (입력 승인 정책·예약 유지는 PipelineTests 에서 부분 확인)")]
        public void E_InputDuringPlayback() { }

        [Test, Ignore("적 이동 재생 묶음(7.3)이 필요")]
        public void F_EnemyMoveBatch() { }

        [Test, Ignore("관측 장부의 미발견 패시브 제거가 필요 (반응 연쇄 미리보기는 ReactionAndStatTests 에서 부분 확인)")]
        public void G_PassiveChainAndPreview() { }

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
