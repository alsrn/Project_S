using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Display;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>이동(칸별 처리, 이동 횟수·예산)과 간단한 카드 공격 (설계서 8장, 9장, 4.6, 12.4, 부록 A-5).</summary>
    public sealed class MoveAndCardTests
    {
        private static UnitStats Stats(int hp = 10, int attack = 3, int defense = 0, int area = 3, int move = 4) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(attack), Fixed.FromInt(defense), area, move);

        private static GridCoord C(int x, int y) => new GridCoord(x, y);

        private static List<GridCoord> Path(params (int x, int y)[] steps) => steps.Select(s => C(s.x, s.y)).ToList();

        private static ProjectS.Core.Visibility.ProjectedState Projected(ActionManager manager) => manager.Project(Team.Player);

        private static CardDefinition Basic(int sp = 1, int coefficientPercent = 100) =>
            new CardDefinition("basic", "기본 공격", sp, Fixed.FromPercent(coefficientPercent));

        // ---------------- 닿을 수 있는 칸 ----------------

        [Test]
        public void Reachable_IsDerivedFromMoveBudget()
        {
            var setup = new BattleSetup(8, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(move: 3), C(0, 0));
            var state = setup.Build();

            var reach = GridSystem.Reachable(state, a, 3, MovementRules.Default);

            CollectionAssert.AreEquivalent(new[] { C(1, 0), C(2, 0), C(3, 0) }, reach.Keys);
            Assert.AreEqual(3, reach[C(3, 0)]);
        }

        [Test]
        public void Reachable_PassesThroughAlly_ButCannotStopThere_EnemyAndWallBlock()
        {
            var setup = new BattleSetup(6, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            setup.AddUnit("ally", Team.Player, Stats(), C(1, 0));
            setup.AddUnit("enemy", Team.Enemy, Stats(), C(3, 0));
            var state = setup.Build();

            var reach = GridSystem.Reachable(state, a1, 5, MovementRules.Default);

            CollectionAssert.AreEquivalent(new[] { C(2, 0) }, reach.Keys, "아군 칸은 지나가되 멈출 수 없고, 적 칸에서 막힌다");

            var wallSetup = new BattleSetup(4, 1);
            var a = wallSetup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            wallSetup.AddMapObject("wall", Fixed.FromInt(5), C(1, 0));
            CollectionAssert.IsEmpty(GridSystem.Reachable(wallSetup.Build(), a, 5, MovementRules.Default).Keys, "벽은 지나갈 수 없다");
        }

        [Test]
        public void PassRules_AreSettings_NotHardcoded()
        {
            var setup = new BattleSetup(4, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            setup.AddUnit("enemy", Team.Enemy, Stats(), C(1, 0));
            var state = setup.Build();

            var enemyPassable = new MovementRules(PassRule.Pass, PassRule.Pass);
            var allyBlocked = new MovementRules(PassRule.Block, PassRule.Block);

            CollectionAssert.AreEquivalent(new[] { C(2, 0), C(3, 0) }, GridSystem.Reachable(state, a1, 3, enemyPassable).Keys);
            CollectionAssert.IsEmpty(GridSystem.Reachable(state, a1, 3, allyBlocked).Keys);
        }

        [Test]
        public void Build_FillsMoveCountAndBudget_ThroughStatCalculatorAndRounding()
        {
            var setup = new BattleSetup(4, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(move: 3), C(0, 0), new[] { "x1.5" });
            var passives = new PassiveCatalog(new PassiveBehavior[] { new MoveBudgetPassive("x1.5", Fixed.FromPercent(150)) });

            var state = setup.Build(passives);

            Assert.AreEqual(1, state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveCount, a)).Current);
            Assert.AreEqual(4, state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveBudget, a)).Current, "3 × 1.5 = 4.5 → 버림 4");
        }

        // ---------------- 이동 ----------------

        [Test]
        public void Move_ReservesCountAndPathLength_RunsTileByTile_PassingAllyKeepsItsTile()
        {
            var setup = new BattleSetup(6, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(move: 4), C(0, 0));
            var a2 = setup.AddUnit("ally", Team.Player, Stats(), C(1, 0));
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var log = new RecordingLog();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter, log);
            var countKey = ResourceKey.ForUnit(ResourceKind.MoveCount, a1);
            var budgetKey = ResourceKey.ForUnit(ResourceKind.MoveBudget, a1);

            var result = manager.Submit(MoveActionDefinition.Request(a1, Team.Player, Path((1, 0), (2, 0), (3, 0))));
            Assert.IsTrue(result.Accepted, result.Reason);
            Assert.AreEqual(1, state.Resources.Get(countKey).Reserved, "이동 횟수 1 예약 (9.3)");
            Assert.AreEqual(3, state.Resources.Get(budgetKey).Reserved, "경로 길이만큼 이동 예산 예약");

            manager.Update();
            var moves = presenter.Bundles[0].Changes.OfType<UnitPositionChanged>().ToList();
            Assert.AreEqual(3, moves.Count, "결과 묶음에 칸별 기록 (8.3)");
            Assert.IsTrue(moves[0].IsPassing, "아군 칸은 지나가는 중으로 적힌다");
            Assert.IsTrue(state.Grid.TryGetPosition(a1, out var before) && before == C(0, 0), "경계 전에는 원본 그대로");

            presenter.FinishAll();
            manager.Update();

            Assert.IsTrue(state.Grid.TryGetPosition(a1, out var after) && after == C(3, 0));
            Assert.AreEqual(OccupantRef.ForUnit(a2), state.Grid.GetOccupant(C(1, 0)), "지나간 아군은 자기 칸을 그대로 차지한다");
            Assert.AreEqual(new ResourceAmount(0, 0), state.Resources.Get(countKey));
            Assert.AreEqual(new ResourceAmount(1, 0), state.Resources.Get(budgetKey));
            CollectionAssert.IsEmpty(log.Errors, "문 2 반영에 불일치가 없다");
        }

        [Test]
        public void Move_LongerThanBudget_IsRejectedByReservation()
        {
            var b = Line(move: 2);
            var result = b.Manager.Submit(MoveActionDefinition.Request(b.Ally, Team.Player, Path((1, 0), (2, 0), (3, 0))));

            Assert.IsFalse(result.Accepted);
            StringAssert.Contains("MoveBudget", result.Reason);
            Assert.AreEqual(0, b.State.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveCount, b.Ally)).Reserved, "부분 예약도 남지 않는다");
        }

        [Test]
        public void Move_InvalidPaths_AreRejected()
        {
            var setup = new BattleSetup(6, 2);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(move: 5), C(0, 0));
            setup.AddUnit("ally", Team.Player, Stats(), C(2, 0));
            setup.AddUnit("enemy", Team.Enemy, Stats(), C(0, 1));
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));

            Assert.IsFalse(manager.Submit(MoveActionDefinition.Request(a1, Team.Player, Path((1, 0), (3, 0)))).Accepted, "끊긴 경로");
            Assert.IsFalse(manager.Submit(MoveActionDefinition.Request(a1, Team.Player, Path((1, 0), (2, 0)))).Accepted, "아군 칸에서 멈춤");
            Assert.IsFalse(manager.Submit(MoveActionDefinition.Request(a1, Team.Player, Path((0, 1), (1, 1)))).Accepted, "적 칸 통과");
            Assert.IsFalse(manager.Submit(MoveActionDefinition.Request(a1, Team.Player, Path((1, 1), (1, 0)))).Accepted, "대각선");
            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a1, Team.Player, Path((1, 0), (2, 0), (3, 0)))).Accepted, "아군을 지나 빈 칸");
        }

        [Test]
        public void SecondMoveInSameTurn_IsRejected_OneMovePerTurn()
        {
            var b = Line(move: 4);
            Assert.IsTrue(b.Manager.Submit(MoveActionDefinition.Request(b.Ally, Team.Player, Path((1, 0)))).Accepted);
            b.Manager.Update();

            var second = b.Manager.Submit(MoveActionDefinition.Request(b.Ally, Team.Player, Path((2, 0))));
            Assert.IsFalse(second.Accepted);
            StringAssert.Contains("MoveCount", second.Reason);
            CollectionAssert.IsEmpty(new MoveActionDefinition().Reachable(Projected(b.Manager), b.Ally).Keys, "후보 표시도 비어 있다");
        }

        [Test]
        public void TileEnteredReaction_RunsOnEveryTile_InOrder()
        {
            var setup = new BattleSetup(5, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(move: 3), C(0, 0), new[] { "tiles" });
            var tiles = new TileLogPassive();
            var manager = new ActionManager(setup.Build(), new SeededRandom(1), new PassiveCatalog(new PassiveBehavior[] { tiles }));

            manager.Submit(MoveActionDefinition.Request(a, Team.Player, Path((1, 0), (2, 0), (3, 0))));
            tiles.Entered.Clear(); // 최초 Validate 의 예상 계산에서도 같은 코드가 돈다
            manager.Update();

            CollectionAssert.AreEqual(new[] { C(1, 0), C(2, 0), C(3, 0) }, tiles.Entered);
        }

        [Test]
        public void MoveRevalidateFailure_ReturnsCountAndBudget_AndCardGoesBackToHand()
        {
            var setup = new BattleSetup(6, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(move: 4), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(), C(4, 0));
            var blocker = setup.AddUnit("enemy", Team.Enemy, Stats());
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            setup.SetResource(TestBattle.PlayerSp, 5);
            var state = setup.Build();
            var manager = new ActionManager(state, new SeededRandom(1));
            var card = new CardActionDefinition(Basic(sp: 2));

            Assert.IsTrue(manager.Submit(MoveActionDefinition.Request(a, Team.Player, Path((1, 0), (2, 0), (3, 0)))).Accepted);
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player, e)).Accepted,
                "예상 장부 기준으로는 이동 후 사거리 안 (13.4)");
            Assert.AreEqual(CardZone.Reserved, ZoneOf(state, cardId));

            state.Grid.PlaceUnit(blocker, C(2, 0)); // 실행 전에 경로가 막혔다 (원본 기준)
            manager.Update();

            Assert.AreEqual(new ResourceAmount(1, 0), state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveCount, a)), "이동 횟수 반환 [잠정]");
            Assert.AreEqual(new ResourceAmount(4, 0), state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveBudget, a)), "이동 예산 반환 [잠정]");
            Assert.AreEqual(CardZone.Hand, ZoneOf(state, cardId), "같은 Actor 연쇄 취소로 카드는 패로 복귀 [잠정]");
            Assert.AreEqual(new ResourceAmount(5, 0), state.Resources.Get(TestBattle.PlayerSp));
        }

        // ---------------- 카드 ----------------

        [Test]
        public void Card_MovesHandToReservedToDiscard_DamageIsAttackTimesCoefficientMinusDefense()
        {
            var setup = new BattleSetup(4, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 4), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 20, defense: 1), C(1, 0));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            setup.SetResource(TestBattle.PlayerSp, 3);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var card = new CardActionDefinition(Basic(sp: 2, coefficientPercent: 150));

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player, e)).Accepted);
            Assert.AreEqual(CardZone.Reserved, ZoneOf(state, cardId), "Commit 때 패 → 예약 구역 (9.2)");
            Assert.AreEqual(2, state.Resources.Get(TestBattle.PlayerSp).Reserved);
            Assert.IsFalse(manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player, e)).Accepted, "같은 카드를 두 번 예약할 수 없다");

            manager.Update();
            presenter.FinishAll();
            manager.Update();

            Assert.AreEqual(Fixed.FromInt(15), state.Units.Get(e).Hp, "4 × 1.5 − 1 = 5");
            Assert.AreEqual(CardZone.Discard, ZoneOf(state, cardId));
            Assert.AreEqual(new ResourceAmount(1, 0), state.Resources.Get(TestBattle.PlayerSp));
        }

        [Test]
        public void Card_OutsideAttackArea_IsRejected_AreaIsNByNSquare()
        {
            var setup = new BattleSetup(5, 5);
            var a = setup.AddUnit("ally", Team.Player, Stats(area: 3), C(2, 2));
            var diagonal = setup.AddUnit("enemy", Team.Enemy, Stats(), C(3, 3));
            var far = setup.AddUnit("enemy", Team.Enemy, Stats(), C(4, 2));
            var c1 = setup.AddCard("basic", a, CardZone.Hand);
            var c2 = setup.AddCard("basic", a, CardZone.Hand);
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));
            var card = new CardActionDefinition(Basic(sp: 0));

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(card, c1, a, Team.Player, diagonal)).Accepted, "3×3 안의 대각선 칸");
            var rejected = manager.Submit(CardActionDefinition.Request(card, c2, a, Team.Player, far));
            Assert.IsFalse(rejected.Accepted);
            StringAssert.Contains("공격 범위", rejected.Reason);
        }

        [Test]
        public void DamageFloorsAtZero_WhenDefenseIsHigher()
        {
            var setup = new BattleSetup(2, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 2), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(defense: 5), C(1, 0));
            var state = setup.Build();

            Assert.AreEqual(Fixed.Zero, DamageFormula.Card(state, PassiveCatalog.Empty, Team.Player, a, e, Fixed.One));
        }

        [Test]
        public void CardDisplay_ShowsFinalDamage_WithAndWithoutTarget_SameFormulaAsExecution()
        {
            var setup = new BattleSetup(3, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 4), C(0, 0), new[] { "x1.2+3" });
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 30, defense: 2), C(1, 0));
            var cardId = setup.AddCard("basic", a, CardZone.Hand);
            var passives = new PassiveCatalog(new PassiveBehavior[]
                { new ModifierPassive("x1.2+3", Fixed.FromPercent(120), Fixed.FromInt(3)) });
            var state = setup.Build(passives);
            var manager = new ActionManager(state, new SeededRandom(1), passives);
            var card = new CardActionDefinition(Basic(sp: 0, coefficientPercent: 150), null, passives);
            var display = new BattleDisplay(manager);

            // 4 × 1.5 = 6 → × 1.2 + 3 = 10.2 → 표기 10. 대상 방어력 2 를 빼면 8.2 → 표기 8.
            Assert.AreEqual(10, display.CardDamage(Team.Player, card, a));
            Assert.AreEqual(8, display.CardDamage(Team.Player, card, a, e));

            manager.Submit(CardActionDefinition.Request(card, cardId, a, Team.Player, e));
            manager.Update();
            Assert.AreEqual(Fixed.FromRaw(2180), state.Units.Get(e).Hp, "실제 피해 8.2 — 표시와 같은 식");
        }

        // ---------------- 도움 ----------------

        private sealed class LineBattle
        {
            public BattleState State;
            public ActionManager Manager;
            public UnitId Ally;
        }

        private static LineBattle Line(int move)
        {
            var setup = new BattleSetup(6, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(move: move), C(0, 0));
            var state = setup.Build();
            return new LineBattle { State = state, Ally = a, Manager = new ActionManager(state, new SeededRandom(1)) };
        }

        private static CardZone ZoneOf(BattleState state, CardId card)
        {
            Assert.IsTrue(state.Cards.TryGetZone(card, out var zone));
            return zone;
        }

        private sealed class MoveBudgetPassive : PassiveBehavior
        {
            private readonly Fixed factor;

            public MoveBudgetPassive(string id, Fixed factor)
            {
                Id = id;
                this.factor = factor;
            }

            public override string Id { get; }

            public override void ModifyStat(BattleState state, UnitId owner, StatQuery query, StatModifiers mods)
            {
                if (query.Kind == StatKind.MoveBudget && query.Subject == owner) mods.Multiply(factor);
            }
        }

        /// <summary>칸 진입 기록. 테스트 계측용이라 예외적으로 필드를 둔다.</summary>
        private sealed class TileLogPassive : PassiveBehavior
        {
            public readonly List<GridCoord> Entered = new List<GridCoord>();
            public override string Id => "tiles";

            public override void OnTileEntered(RuleContext ctx, UnitId owner, UnitId mover, GridCoord coord)
            {
                if (owner == mover) Entered.Add(coord);
            }
        }
    }
}
