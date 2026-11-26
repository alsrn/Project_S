using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 스킬 정의: 대상 조건 단계와 효과 목록 (설계서 4.1, 4.6). 카드 뽑기, 고정 피해, 공용 카드, 지정 이동, 적 스킬.
    /// </summary>
    public sealed class SkillTests
    {
        private static UnitStats Stats(int hp = 10, int attack = 3, int defense = 0, int area = 3, int move = 4) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(attack), Fixed.FromInt(defense), area, move);

        private static GridCoord C(int x, int y) => new GridCoord(x, y);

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

        private static CardActionDefinition Card(string id, SkillDefinition skill, int sp = 0) =>
            new CardActionDefinition(new CardDefinition(id, id, sp, skill));

        private static SkillDefinition Draw(int count) => new SkillDefinition(null, new SkillEffect[] { new DrawCardsEffect(count) });

        private static SkillDefinition Bolt(int damage) => new SkillDefinition(
            new[] { new TargetStep(TargetChoice.UnitOrMapObject, TeamRelation.Enemy, RangeBasis.None) },
            new SkillEffect[] { new FixedDamageEffect(0, Fixed.FromInt(damage)) });

        private static SkillDefinition Shove(int distance) => new SkillDefinition(
            new[]
            {
                new TargetStep(TargetChoice.Unit, TeamRelation.Any, RangeBasis.CasterAttackArea),
                new TargetStep(TargetChoice.Path, distance: distance, fromStep: 0),
            },
            new SkillEffect[] { new MoveAlongPathEffect(0, 1) });

        private static SkillDefinition Blink(int distance) => new SkillDefinition(
            new[]
            {
                new TargetStep(TargetChoice.Unit, TeamRelation.Self),
                new TargetStep(TargetChoice.Tile, range: RangeBasis.FromStepUnit, distance: distance, fromStep: 0),
            },
            new SkillEffect[] { new TeleportEffect(0, 1) });

        // ---------------- 카드 뽑기 ----------------

        [Test]
        public void Draw_TakesTopOfDeck_NotReflectedInProjection()
        {
            var setup = new BattleSetup(3, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var drawCard = setup.AddCard("draw", a, CardZone.Hand);
            var top = setup.AddCard("x", a, CardZone.Deck);
            var second = setup.AddCard("x", a, CardZone.Deck);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(Card("draw", Draw(1)), drawCard, a, Team.Player,
                Array.Empty<TargetRef>())).Accepted, "대상 단계가 없는 카드");
            Assert.IsFalse(manager.Project(Team.Player).State.Cards.Zone(CardZone.Hand).Contains(top),
                "드로우는 예상 장부에 반영하지 않는다 (5.2)");

            RunToEnd(manager, presenter);

            CollectionAssert.AreEqual(new[] { top }, state.Cards.Zone(CardZone.Hand), "덱 맨 위를 뽑는다");
            CollectionAssert.AreEqual(new[] { second }, state.Cards.Zone(CardZone.Deck));
            Assert.AreEqual(CardZone.Discard, ZoneOf(state, drawCard));
        }

        [Test]
        public void Draw_EmptyDeck_ShufflesDiscardWithContextRandom_Door2ReproducesOrder()
        {
            var setup = new BattleSetup(3, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var drawCard = setup.AddCard("draw", a, CardZone.Hand);
            var discarded = Enumerable.Range(0, 5).Select(_ => setup.AddCard("x", a, CardZone.Discard)).ToList();
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(3), null, presenter);

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(Card("draw", Draw(2)), drawCard, a, Team.Player,
                Array.Empty<TargetRef>())).Accepted);
            manager.Update();

            var shuffled = presenter.Bundles.Single().Changes.OfType<CardMoved>()
                .Where(m => m.From == CardZone.Discard && m.To == CardZone.Deck).Select(m => m.Card).ToList();
            CollectionAssert.AreEquivalent(discarded, shuffled, "버린 더미 전체를 섞어 덱으로");

            presenter.FinishAll();
            manager.Update();

            CollectionAssert.AreEqual(shuffled.Take(2), state.Cards.Zone(CardZone.Hand), "섞은 순서의 맨 위 2장");
            CollectionAssert.AreEqual(shuffled.Skip(2), state.Cards.Zone(CardZone.Deck), "문 2 는 기록된 순서를 그대로 재현");
            CollectionAssert.AreEqual(new[] { drawCard }, state.Cards.Zone(CardZone.Discard), "사용한 카드는 섞은 뒤 버려진다");
        }

        [Test]
        public void Draw_DeckAndDiscardEmpty_DrawsNothing()
        {
            var setup = new BattleSetup(3, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var drawCard = setup.AddCard("draw", a, CardZone.Hand);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);

            manager.Submit(CardActionDefinition.Request(Card("draw", Draw(3)), drawCard, a, Team.Player, Array.Empty<TargetRef>()));
            RunToEnd(manager, presenter);

            CollectionAssert.IsEmpty(state.Cards.Zone(CardZone.Hand));
            Assert.AreEqual(CardZone.Discard, ZoneOf(state, drawCard), "사용한 카드는 효과가 끝난 뒤 버린 더미로 가므로 섞이지 않는다");
        }

        // ---------------- 고정 피해와 공용 카드 ----------------

        [Test]
        public void SharedCard_NoCaster_NoRange_FixedDamageIgnoresDefense()
        {
            var setup = new BattleSetup(8, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 10, defense: 1), C(7, 0));
            var shared = setup.AddCard("bolt", UnitId.None, CardZone.Hand);
            setup.SetResource(TestBattle.PlayerSp, 3);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var bolt = Card("bolt", Bolt(3), sp: 2);

            Assert.IsFalse(manager.Submit(CardActionDefinition.Request(bolt, shared, a, Team.Player, e)).Accepted,
                "공용 카드는 시전자 없이 쓴다");
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(bolt, shared, UnitId.None, Team.Player, e)).Accepted,
                "사거리 조건이 없어 맵 끝의 적도 지정할 수 있다");

            RunToEnd(manager, presenter);
            Assert.AreEqual(Fixed.FromInt(7), state.Units.Get(e).Hp, "고정 피해는 방어력을 빼지 않는다 (CLAUDE.md 「v3 반영 전 변경」)");
            Assert.AreEqual(new ResourceAmount(1, 0), state.Resources.Get(TestBattle.PlayerSp));
        }

        [Test]
        public void SharedCard_WithCasterRangeStep_IsRejected()
        {
            var setup = new BattleSetup(3, 1);
            setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(), C(1, 0));
            var shared = setup.AddCard("basic", UnitId.None, CardZone.Hand);
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));
            var basic = new CardActionDefinition(new CardDefinition("basic", "기본 공격", 0, Fixed.FromPercent(100)));

            var result = manager.Submit(CardActionDefinition.Request(basic, shared, UnitId.None, Team.Player, e));
            Assert.IsFalse(result.Accepted);
            StringAssert.Contains("시전자", result.Reason);
        }

        [Test]
        public void EffectsRunInOrder_DamageThenDraw_SecondDamageOnDefeatedTargetDoesNothing()
        {
            var setup = new BattleSetup(3, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 3), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(hp: 3), C(1, 0));
            var cardId = setup.AddCard("combo", a, CardZone.Hand);
            var deckCard = setup.AddCard("x", a, CardZone.Deck);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var combo = Card("combo", new SkillDefinition(
                new[] { TargetStep.EnemyOrWallInAttackArea() },
                new SkillEffect[]
                {
                    new CoefficientDamageEffect(0, Fixed.FromPercent(100)),
                    new FixedDamageEffect(0, Fixed.FromInt(5)),
                    new DrawCardsEffect(1),
                }));

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(combo, cardId, a, Team.Player, e)).Accepted);
            manager.Update();
            var hpChanges = presenter.Bundles.Single().Changes.OfType<UnitHpChanged>().Where(c => c.Unit == e).ToList();
            presenter.FinishAll();
            manager.Update();

            Assert.AreEqual(1, hpChanges.Count, "쓰러진 대상에게 두 번째 피해는 적히지 않는다");
            Assert.IsTrue(state.Units.Get(e).IsDefeated);
            CollectionAssert.AreEqual(new[] { deckCard }, state.Cards.Zone(CardZone.Hand), "피해 뒤 뽑기까지 순서대로");
        }

        // ---------------- 지정 이동 ----------------

        [Test]
        public void MoveAlongPath_MovesChosenUnit_WithoutUsingItsMoveResources_TileReactionsRun()
        {
            var setup = new BattleSetup(6, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var a2 = setup.AddUnit("ally", Team.Player, Stats(), C(1, 0));
            var cardId = setup.AddCard("shove", a1, CardZone.Hand);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var shove = Card("shove", Shove(3));
            var path = new[] { C(2, 0), C(3, 0), C(4, 0) };

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(shove, cardId, a1, Team.Player,
                new[] { TargetRef.ForUnit(a2) }.Concat(path.Select(TargetRef.ForTile)))).Accepted);
            manager.Update();
            var steps = presenter.Bundles.Single().Changes.OfType<UnitPositionChanged>().Select(c => c.To).ToList();
            presenter.FinishAll();
            manager.Update();

            CollectionAssert.AreEqual(path.Select(c => (GridCoord?)c), steps, "칸마다 기록 (8.3)");
            Assert.IsTrue(state.Grid.TryGetPosition(a2, out var end) && end == C(4, 0));
            Assert.AreEqual(new ResourceAmount(1, 0), state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveCount, a2)), "이동 횟수 그대로");
            Assert.AreEqual(new ResourceAmount(4, 0), state.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveBudget, a2)), "이동 예산 그대로");
        }

        [Test]
        public void MoveAlongPath_TooLongOrBlocked_IsRejected_SameRulesAsMove()
        {
            var setup = new BattleSetup(6, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var a2 = setup.AddUnit("ally", Team.Player, Stats(), C(1, 0));
            setup.AddMapObject("wall", Fixed.FromInt(5), C(3, 0));
            var cardId = setup.AddCard("shove", a1, CardZone.Hand);
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));

            ActionRequest Request(SkillDefinition skill, params (int x, int y)[] path) =>
                CardActionDefinition.Request(Card("shove", skill), cardId, a1, Team.Player,
                    new[] { TargetRef.ForUnit(a2) }.Concat(path.Select(p => TargetRef.ForTile(C(p.x, p.y)))));

            var tooLong = manager.Submit(Request(Shove(1), (2, 0), (1, 0)));
            Assert.IsFalse(tooLong.Accepted);
            StringAssert.Contains("최대 1칸", tooLong.Reason);
            Assert.IsFalse(manager.Submit(Request(Shove(3), (2, 0), (3, 0))).Accepted, "벽은 지나갈 수 없다");
            Assert.IsFalse(manager.Submit(Request(Shove(3), (0, 0))).Accepted, "아군 칸에는 멈출 수 없다");
        }

        [Test]
        public void Teleport_ToEmptyTileWithinDistance_OnlyArrivalTileEntered()
        {
            var setup = new BattleSetup(6, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            setup.AddUnit("enemy", Team.Enemy, Stats(), C(1, 0));
            var cardId = setup.AddCard("blink", a, CardZone.Hand);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var blink = Card("blink", Blink(3));

            ActionRequest Request(GridCoord to) =>
                CardActionDefinition.Request(blink, cardId, a, Team.Player, new[] { TargetRef.ForUnit(a), TargetRef.ForTile(to) });

            Assert.IsFalse(manager.Submit(Request(C(4, 0))).Accepted, "거리 3 밖");
            Assert.IsFalse(manager.Submit(Request(C(1, 0))).Accepted, "적이 있는 칸에는 멈출 수 없다");
            Assert.IsTrue(manager.Submit(Request(C(3, 0))).Accepted, "적을 건너뛰어 빈 칸으로");

            manager.Update();
            var moves = presenter.Bundles.Single().Changes.OfType<UnitPositionChanged>().ToList();
            Assert.AreEqual(1, moves.Count, "경로 없이 한 번에 옮긴다");
            RunToEnd(manager, presenter);
            Assert.IsTrue(state.Grid.TryGetPosition(a, out var end) && end == C(3, 0));
        }

        [Test]
        public void PartialCheck_ValidatesChosenStepsOnly_ForCandidateDisplay()
        {
            var setup = new BattleSetup(6, 1);
            var a1 = setup.AddUnit("ally", Team.Player, Stats(), C(0, 0));
            var a2 = setup.AddUnit("ally", Team.Player, Stats(), C(1, 0));
            var far = setup.AddUnit("ally", Team.Player, Stats(), C(5, 0));
            var cardId = setup.AddCard("shove", a1, CardZone.Hand);
            var manager = new ActionManager(setup.Build(), new SeededRandom(1));
            var shove = Card("shove", Shove(3));
            var projected = manager.Project(Team.Player);

            Assert.IsTrue(shove.CheckPartial(projected, cardId, a1, Team.Player, new[] { TargetRef.ForUnit(a2) }).IsOk);
            Assert.IsFalse(shove.CheckPartial(projected, cardId, a1, Team.Player, new[] { TargetRef.ForUnit(far) }).IsOk, "범위 밖 유닛");
            CollectionAssert.AreEqual(new[] { C(2, 0), C(3, 0) },
                shove.SuggestPath(projected, Team.Player, a1, new[] { TargetRef.ForUnit(a2) }, C(3, 0)));
            CollectionAssert.Contains(shove.StepRange(projected, Team.Player, a1, new[] { TargetRef.ForUnit(a2) }), C(4, 0),
                "경로 단계의 범위는 고른 유닛에서 최대 길이까지");
        }

        // ---------------- 적 스킬 ----------------

        [Test]
        public void EnemySkill_UsesSameSkillDefinition_WithoutCard()
        {
            var setup = new BattleSetup(4, 1);
            var a = setup.AddUnit("ally", Team.Player, Stats(hp: 10, defense: 1), C(0, 0));
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(attack: 4), C(1, 0));
            var far = setup.AddUnit("ally", Team.Player, Stats(), C(3, 0));
            setup.SetTurn(Team.Enemy, 1);
            var state = setup.Build();
            var presenter = new ManualPresenter();
            var manager = new ActionManager(state, new SeededRandom(1), null, presenter);
            var claw = new SkillActionDefinition("할퀴기", SkillDefinition.BasicAttack(Fixed.FromPercent(150)));

            Assert.IsFalse(manager.Submit(SkillActionDefinition.Request(claw, e, Team.Enemy, new[] { TargetRef.ForUnit(far) })).Accepted,
                "공격 범위는 카드와 같은 판정");
            Assert.IsTrue(manager.Submit(SkillActionDefinition.Request(claw, e, Team.Enemy, new[] { TargetRef.ForUnit(a) })).Accepted);

            RunToEnd(manager, presenter);
            Assert.AreEqual(Fixed.FromInt(5), state.Units.Get(a).Hp, "4 × 1.5 − 1 = 5, 카드와 같은 계산식");
        }

        // ---------------- 정의 검사 ----------------

        [Test]
        public void InvalidSkillDefinitions_AreRejectedAtCreation()
        {
            Assert.Throws<ArgumentException>(() => new SkillDefinition(null, new SkillEffect[] { new FixedDamageEffect(0, Fixed.One) }),
                "없는 단계를 가리키는 효과");
            Assert.Throws<ArgumentException>(() => new SkillDefinition(
                new[] { new TargetStep(TargetChoice.Path, distance: 2, fromStep: 0), new TargetStep(TargetChoice.Unit) },
                new SkillEffect[] { new DrawCardsEffect(1) }), "경로 단계는 마지막");
            Assert.Throws<ArgumentException>(() => new SkillDefinition(
                new[] { new TargetStep(TargetChoice.Tile) },
                new SkillEffect[] { new MoveAlongPathEffect(0, 1) }), "경로 이동은 유닛·경로 단계가 필요");
            Assert.Throws<ArgumentException>(() => new SkillDefinition(new TargetStep[0], new SkillEffect[0]), "효과가 없음");
        }
    }
}
