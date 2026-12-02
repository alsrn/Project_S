using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>공용 카드 (2026-12-03): 기절, 반격, 줄 피해, 회수·재배치, 재충전, 복제, 고른 카드 버리기, 무작위 버리기.</summary>
    public sealed class CommonCardTests
    {
        private sealed class Arena
        {
            public BattleState State;
            public UnitId A, B, E, E2;
            public ActionManager Manager;
            public readonly Dictionary<string, CardActionDefinition> Cards = new Dictionary<string, CardActionDefinition>();
            public readonly Dictionary<string, CardId> Ids = new Dictionary<string, CardId>();

            public UnitRecord Unit(UnitId id) => State.Units.Get(id);
            public CardZone ZoneOf(CardId card) => State.Cards.TryGetZone(card, out var z) ? z : (CardZone)(-1);
        }

        private static UnitStats Stats(int hp = 1000, int atk = 40, int def = 30, UnitRole role = UnitRole.Dealer) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(atk), Fixed.FromInt(def), 3, 4, role: role);

        private static CardDefinition Card(string id, SkillDefinition skill, params string[] tags) => new CardDefinition(id, id, 0, skill, tags);

        /// <summary>
        /// A(0,0) B(1,0) 아군, E(2,0) E2(5,5) 적, 벽 (2,3). 카드는 이름 순서대로 패에 넣는다 (공용 카드 = 주인 없음).
        /// extraHand 는 효과 없는 '빈 카드'를 그 장수만큼 더 넣는다 (filler0, filler1 …).
        /// </summary>
        private static Arena Create(IEnumerable<CardDefinition> cards, int extraHand = 0, IEnumerable<SkillDefinition> enemySkills = null)
        {
            var filler = Card("filler", new SkillDefinition(null, new SkillEffect[] { new RestoreSpEffect(1) }));
            var all = cards.Append(filler).ToList();
            var setup = new BattleSetup(6, 6);
            var arena = new Arena
            {
                A = setup.AddUnit("a", Team.Player, Stats(), new GridCoord(0, 0)),
                B = setup.AddUnit("b", Team.Player, Stats(), new GridCoord(1, 0)),
                E = setup.AddUnit("e", Team.Enemy, Stats(), new GridCoord(2, 0)),
                E2 = setup.AddUnit("e", Team.Enemy, Stats(), new GridCoord(5, 5)),
            };
            setup.AddMapObject("wall", Fixed.FromInt(100), new GridCoord(2, 3));
            foreach (var c in all.Where(c => c != filler)) arena.Ids[c.Id] = setup.AddCard(c.Id, UnitId.None, CardZone.Hand);
            for (int i = 0; i < extraHand; i++) arena.Ids[$"filler{i}"] = setup.AddCard("filler", UnitId.None, CardZone.Hand);
            setup.SetResource(TestBattle.PlayerSp, 10);
            setup.SetTurn(Team.Player, 1);

            var statuses = all.SelectMany(c => c.Skill.Statuses).Concat((enemySkills ?? Array.Empty<SkillDefinition>()).SelectMany(s => s.Statuses));
            var catalog = new PassiveCatalog(Array.Empty<PassiveBehavior>(), statuses);
            arena.State = setup.Build(catalog);
            var rules = new BattleRules(NumberRules.Default, MovementRules.Default, CardCancelDestination.Hand, new TurnRules(10, 0, 0),
                new CardBook(all.Select(c => (c.Id, (IEnumerable<string>)c.Tags))));
            arena.Manager = new ActionManager(arena.State, new SeededRandom(5), catalog, null, null, rules);
            foreach (var c in all) arena.Cards[c.Id] = new CardActionDefinition(c, rules, catalog);
            return arena;
        }

        private static SubmitResult Play(Arena arena, string card, params TargetRef[] targets) =>
            Play(arena, card, arena.Ids[card], targets);

        private static SubmitResult Play(Arena arena, string definition, CardId card, params TargetRef[] targets)
        {
            var result = arena.Manager.Submit(CardActionDefinition.Request(arena.Cards[definition], card, UnitId.None, Team.Player, targets));
            for (int i = 0; i < 5; i++) arena.Manager.Update();
            return result;
        }

        private static SubmitResult UseSkill(Arena arena, SkillDefinition skill, UnitId actor, Team team, params TargetRef[] targets)
        {
            var definition = new SkillActionDefinition("시험 기술", skill, arena.Manager.Rules, arena.Manager.Passives);
            var result = arena.Manager.Submit(SkillActionDefinition.Request(definition, actor, team, targets,
                team == Team.Player ? ActionSource.Player : ActionSource.Enemy));
            for (int i = 0; i < 5; i++) arena.Manager.Update();
            return result;
        }

        private static void PassTo(Arena arena, Team team)
        {
            for (int i = 0; i < 4 && arena.State.Turn.ActiveTeam != team; i++)
            {
                Assert.IsTrue(arena.Manager.EndTurn(arena.State.Turn.ActiveTeam).Accepted);
                for (int u = 0; u < 5; u++) arena.Manager.Update();
            }

            Assert.AreEqual(team, arena.State.Turn.ActiveTeam);
        }

        private static TargetStep AnyEnemy => new TargetStep(TargetChoice.Unit, TeamRelation.Enemy, RangeBasis.None);
        private static TargetStep AnyAlly => new TargetStep(TargetChoice.Unit, TeamRelation.Ally, RangeBasis.None);
        private static TargetStep HandCard => new TargetStep(TargetChoice.HandCard, TeamRelation.Any, RangeBasis.None);
        private static TargetStep EnemyInArea => new TargetStep(TargetChoice.Unit, TeamRelation.Enemy, RangeBasis.CasterAttackArea);

        [Test]
        public void Freeze_StunnedEnemyCannotMoveOrAttack_UntilPlayerTurnAfter()
        {
            var freeze = Card("freeze", new SkillDefinition(new[] { AnyEnemy },
                new SkillEffect[] { new ApplyStatusEffect(0, new StunStatus("freeze#0"), 1) }));
            var strike = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.One) });
            var arena = Create(new[] { freeze }, enemySkills: new[] { strike });

            Assert.IsTrue(Play(arena, "freeze", TargetRef.ForUnit(arena.E)).Accepted);
            PassTo(arena, Team.Enemy);
            Assert.AreEqual(0, arena.State.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveCount, arena.E)).Current, "턴 시작에 이동 횟수 0");
            var attack = UseSkill(arena, strike, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B));
            Assert.IsFalse(attack.Accepted);
            StringAssert.Contains("기절", attack.Reason);
            Assert.IsFalse(arena.Manager.Submit(MoveActionDefinition.Request(arena.E, Team.Enemy, new[] { new GridCoord(3, 0) },
                arena.Manager.Rules, ActionSource.Enemy)).Accepted, "이동도 못 한다");
            Assert.IsTrue(UseSkill(arena, strike, arena.E2, Team.Enemy, TargetRef.ForUnit(arena.B)).IsRejectedForRangeOnly(), "다른 적은 상관없다");

            PassTo(arena, Team.Player);
            Assert.AreEqual(0, arena.Unit(arena.E).Statuses.Count, "1턴: 다음 플레이어 턴 시작에 풀린다");
        }

        [Test]
        public void Counter_ReflectsAttackMinusDefense_ToAttackingEnemy()
        {
            var counter = Card("counter", new SkillDefinition(new[] { AnyAlly }, new SkillEffect[]
            {
                new ApplyStatusEffect(0, new CounterStatus("counter#0"), 1),
            }));
            var strike = new SkillDefinition(new[] { AnyEnemy }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.FromPercent(200)) });
            var arena = Create(new[] { counter }, enemySkills: new[] { strike });

            Play(arena, "counter", TargetRef.ForUnit(arena.B));
            PassTo(arena, Team.Enemy);
            Assert.IsTrue(UseSkill(arena, strike, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B)).Accepted);
            Assert.AreEqual(Fixed.FromInt(1000 - 50), arena.Unit(arena.B).Hp, "40 × 2 − 30");
            Assert.AreEqual(Fixed.FromInt(1000 - 10), arena.Unit(arena.E).Hp, "반격: 적 공격력 40 − 적 방어력 30");
            Assert.IsTrue(UseSkill(arena, strike, arena.E, Team.Enemy, TargetRef.ForUnit(arena.A)).Accepted);
            Assert.AreEqual(Fixed.FromInt(1000 - 10), arena.Unit(arena.E).Hp, "반격이 없는 아군을 치면 돌려받지 않는다");
        }

        /// <summary>'피격'과 '피해'는 다르다 (2026-12-03): 보호막이 피해를 전부 막아도 반격은 발동한다.</summary>
        [Test]
        public void Counter_TriggersOnHit_EvenWhenShieldAbsorbsAll()
        {
            var guard = Card("guard", new SkillDefinition(new[] { AnyAlly }, new SkillEffect[]
            {
                new GrantShieldEffect(0, new ShieldStatus("guard#0"), Fixed.FromInt(500), 2),
                new ApplyStatusEffect(0, new CounterStatus("guard#1"), 1),
            }));
            var strike = new SkillDefinition(new[] { AnyEnemy }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.FromPercent(200)) });
            var arena = Create(new[] { guard }, enemySkills: new[] { strike });

            Play(arena, "guard", TargetRef.ForUnit(arena.B));
            PassTo(arena, Team.Enemy);
            Assert.IsTrue(UseSkill(arena, strike, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B)).Accepted);
            Assert.AreEqual(Fixed.FromInt(1000), arena.Unit(arena.B).Hp, "보호막이 다 막았다");
            Assert.AreEqual(Fixed.FromInt(1000 - 10), arena.Unit(arena.E).Hp, "그래도 피격이라 반격한다");
        }

        [Test]
        public void Strafe_RowOrColumn_HitsEnemiesAndWalls_NotAllies()
        {
            var strafe = Card("strafe", new SkillDefinition(new[]
            {
                new TargetStep(TargetChoice.Tile, TeamRelation.Any, RangeBasis.None),
                new TargetStep(TargetChoice.Tile, TeamRelation.Any, RangeBasis.SameLineAsStep, fromStep: 0),
            }, new SkillEffect[] { new LineFixedDamageEffect(0, 1, TeamRelation.Enemy, Fixed.FromInt(50)) }));
            var arena = Create(new[] { strafe });

            var bad = arena.Manager.Submit(CardActionDefinition.Request(arena.Cards["strafe"], arena.Ids["strafe"], UnitId.None, Team.Player,
                new[] { TargetRef.ForTile(new GridCoord(0, 0)), TargetRef.ForTile(new GridCoord(1, 1)) }));
            Assert.IsFalse(bad.Accepted, "방향 칸은 같은 줄이어야 한다");

            Assert.IsTrue(Play(arena, "strafe", TargetRef.ForTile(new GridCoord(4, 0)), TargetRef.ForTile(new GridCoord(3, 0))).Accepted);
            Assert.AreEqual(Fixed.FromInt(950), arena.Unit(arena.E).Hp, "가로줄 y=0 의 적");
            Assert.AreEqual(Fixed.FromInt(1000), arena.Unit(arena.A).Hp, "아군은 맞지 않는다");
            Assert.AreEqual(Fixed.FromInt(1000), arena.Unit(arena.E2).Hp, "다른 줄");
        }

        [Test]
        public void Strafe_Column_HitsWall()
        {
            var strafe = Card("strafe", new SkillDefinition(new[]
            {
                new TargetStep(TargetChoice.Tile, TeamRelation.Any, RangeBasis.None),
                new TargetStep(TargetChoice.Tile, TeamRelation.Any, RangeBasis.SameLineAsStep, fromStep: 0),
            }, new SkillEffect[] { new LineFixedDamageEffect(0, 1, TeamRelation.Enemy, Fixed.FromInt(50)) }));
            var arena = Create(new[] { strafe });

            Assert.IsTrue(Play(arena, "strafe", TargetRef.ForTile(new GridCoord(2, 5)), TargetRef.ForTile(new GridCoord(2, 4))).Accepted);
            Assert.AreEqual(Fixed.FromInt(950), arena.Unit(arena.E).Hp, "세로줄 x=2 의 적");
            Assert.AreEqual(Fixed.FromInt(50), arena.State.MapObjects.All.Single().Hp, "세로줄 위의 벽");
        }

        [Test]
        public void EscapeTool_Recall_ThenRedeployNextTurn_AtHalfHp()
        {
            var escape = Card("escape", new SkillDefinition(new[] { AnyAlly }, new SkillEffect[] { new RecallEffect(0) }));
            var arena = Create(new[] { escape });
            var deploy = new RedeployActionDefinition(new[] { new GridCoord(0, 5), new GridCoord(1, 5) }, arena.Manager.Rules, arena.Manager.Passives);

            Assert.IsTrue(Play(arena, "escape", TargetRef.ForUnit(arena.B)).Accepted);
            Assert.IsFalse(arena.State.Grid.IsOnGrid(arena.B), "격자 밖으로");
            Assert.IsFalse(arena.Unit(arena.B).IsDefeated, "쓰러진 것이 아니다");

            var early = arena.Manager.Submit(RedeployActionDefinition.Request(deploy, arena.B, new GridCoord(0, 5)));
            Assert.IsFalse(early.Accepted, "회수한 턴에는 놓을 수 없다");

            PassTo(arena, Team.Enemy);
            PassTo(arena, Team.Player);
            Assert.IsFalse(arena.Manager.Submit(RedeployActionDefinition.Request(deploy, arena.B, new GridCoord(3, 3))).Accepted, "배치 칸만");
            Assert.IsTrue(arena.Manager.Submit(RedeployActionDefinition.Request(deploy, arena.B, new GridCoord(1, 5))).Accepted);
            for (int i = 0; i < 5; i++) arena.Manager.Update();
            Assert.IsTrue(arena.State.Grid.TryGetPosition(arena.B, out var at) && at == new GridCoord(1, 5));
            Assert.AreEqual(Fixed.FromInt(500), arena.Unit(arena.B).Hp, "최대 HP 의 절반");
            Assert.AreEqual(1, arena.State.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveCount, arena.B)).Current, "그 턴에 움직일 수 있다");
        }

        [Test]
        public void Recharge_ReturnsLastUsedCard_ExceptNoRechargeTag()
        {
            var snipe = Card("snipe", new SkillDefinition(new[] { AnyEnemy }, new SkillEffect[] { new FixedDamageEffect(0, Fixed.FromInt(120)) }));
            var recharge = Card("recharge", new SkillDefinition(null, new SkillEffect[] { new RechargeEffect() }));
            var arena = Create(new[] { snipe, recharge });

            Assert.IsFalse(arena.Manager.Submit(CardActionDefinition.Request(arena.Cards["recharge"], arena.Ids["recharge"], UnitId.None,
                Team.Player, Array.Empty<TargetRef>())).Accepted, "사용한 카드가 없으면 쓸 수 없다");

            Play(arena, "snipe", TargetRef.ForUnit(arena.E));
            Assert.AreEqual(CardZone.Discard, arena.ZoneOf(arena.Ids["snipe"]));
            Assert.IsTrue(Play(arena, "recharge").Accepted);
            Assert.AreEqual(CardZone.Hand, arena.ZoneOf(arena.Ids["snipe"]), "방금 쓴 저격이 패로");
            Assert.AreEqual(arena.Ids["recharge"], arena.State.Cards.LastUsed, "재충전 자신이 마지막 사용 카드가 된다");
        }

        [Test]
        public void Recharge_NoRechargeTag_Rejected()
        {
            var aim = Card("aim", new SkillDefinition(new[] { AnyEnemy }, new SkillEffect[] { new FixedDamageEffect(0, Fixed.FromInt(1)) }),
                CardBook.NoRecharge);
            var recharge = Card("recharge", new SkillDefinition(null, new SkillEffect[] { new RechargeEffect() }));
            var arena = Create(new[] { aim, recharge });

            Play(arena, "aim", TargetRef.ForUnit(arena.E));
            var result = Play(arena, "recharge");
            Assert.IsFalse(result.Accepted);
            StringAssert.Contains("다시 가져올 수 없습니다", result.Reason);
        }

        [Test]
        public void Copy_TurnsIntoChosenCard_BackToHand_NotSelfOrNoCopy()
        {
            var snipe = Card("snipe", new SkillDefinition(new[] { AnyEnemy }, new SkillEffect[] { new FixedDamageEffect(0, Fixed.FromInt(120)) }));
            var copy = Card("copy", new SkillDefinition(new[] { HandCard }, new SkillEffect[] { new CopyCardEffect(0) }), CardBook.NoCopy);
            var arena = Create(new[] { snipe, copy });
            var copyId = arena.Ids["copy"];

            Assert.IsFalse(Play(arena, "copy", TargetRef.ForCard(copyId)).Accepted, "자기 자신은 고를 수 없다");
            Assert.IsTrue(Play(arena, "copy", TargetRef.ForCard(arena.Ids["snipe"])).Accepted);
            Assert.AreEqual(CardZone.Hand, arena.ZoneOf(copyId), "복제 카드는 패로 돌아온다");
            Assert.IsTrue(arena.State.Cards.TryGet(copyId, out var record) && record.DefinitionId == "snipe", "저격으로 바뀌었다");
            Assert.AreEqual(CardZone.Hand, arena.ZoneOf(arena.Ids["snipe"]), "원본은 그대로");

            Assert.IsTrue(Play(arena, "snipe", copyId, TargetRef.ForUnit(arena.E)).Accepted, "바뀐 카드는 저격으로 쓴다");
            Assert.AreEqual(Fixed.FromInt(880), arena.Unit(arena.E).Hp);
        }

        [Test]
        public void Copy_OnlyCopiesInHand_CannotUse()
        {
            var copy = Card("copy", new SkillDefinition(new[] { HandCard }, new SkillEffect[] { new CopyCardEffect(0) }), CardBook.NoCopy);
            var arena = Create(new[] { copy });
            var second = arena.Manager.Submit(CardActionDefinition.Request(arena.Cards["copy"], arena.Ids["copy"], UnitId.None, Team.Player,
                new[] { TargetRef.ForCard(arena.Ids["copy"]) }));
            Assert.IsFalse(second.Accepted);
        }

        [Test]
        public void BigOneShot_DiscardsThreeChosen_ThenFixedDamage_NeedsDistinctCards()
        {
            var big = Card("big", new SkillDefinition(new[] { HandCard, HandCard, HandCard, AnyEnemy },
                new SkillEffect[] { new DiscardChosenEffect(), new FixedDamageEffect(3, Fixed.FromInt(100)) }));
            var arena = Create(new[] { big }, extraHand: 3);
            var f = new[] { arena.Ids["filler0"], arena.Ids["filler1"], arena.Ids["filler2"] };

            Assert.IsFalse(Play(arena, "big", TargetRef.ForCard(f[0]), TargetRef.ForCard(f[0]), TargetRef.ForCard(f[1]),
                TargetRef.ForUnit(arena.E)).Accepted, "같은 카드를 두 번 고를 수 없다");
            Assert.IsTrue(Play(arena, "big", TargetRef.ForCard(f[0]), TargetRef.ForCard(f[1]), TargetRef.ForCard(f[2]),
                TargetRef.ForUnit(arena.E)).Accepted);
            Assert.IsTrue(f.All(c => arena.ZoneOf(c) == CardZone.Discard), "고른 3장을 버렸다");
            Assert.AreEqual(Fixed.FromInt(900), arena.Unit(arena.E).Hp);
        }

        [Test]
        public void ChangeStrategy_DiscardsThreeRandom_DrawsFive()
        {
            var change = Card("change", new SkillDefinition(null, new SkillEffect[] { new DiscardRandomEffect(3), new DrawCardsEffect(5) }));
            var arena = Create(new[] { change }, extraHand: 4);
            Assert.IsTrue(Play(arena, "change").Accepted);
            // 패 4장 중 3장을 버리고, 버린 더미(버린 3장 + 사용 중이 아니게 된 카드 없음)에서 섞어 뽑는다 — 덱이 비어 있으므로 버린 3장만 다시 뽑힌다
            Assert.AreEqual(1 + 3, arena.State.Cards.Zone(CardZone.Hand).Count, "남은 1장 + 다시 뽑은 3장 (뽑을 카드가 그것뿐)");
            Assert.AreEqual(CardZone.Discard, arena.ZoneOf(arena.Ids["change"]), "사용한 카드는 효과가 끝난 뒤 버린다");
        }
    }

    /// <summary>턴 시작 드로우는 패 한도까지만, 카드 버리기 (2026-12-03).</summary>
    public sealed class HandLimitTests
    {
        private static (BattleState state, ActionManager manager, List<CardId> hand) Create(int inHand, int inDeck)
        {
            var setup = new BattleSetup(4, 4);
            setup.AddUnit("a", Team.Player, new UnitStats(Fixed.FromInt(100), Fixed.FromInt(10), Fixed.Zero, 3, 4), new GridCoord(0, 0));
            setup.AddUnit("e", Team.Enemy, new UnitStats(Fixed.FromInt(100), Fixed.FromInt(10), Fixed.Zero, 3, 4), new GridCoord(3, 3));
            var hand = new List<CardId>();
            for (int i = 0; i < inHand; i++) hand.Add(setup.AddCard("x", UnitId.None, CardZone.Hand));
            for (int i = 0; i < inDeck; i++) setup.AddCard("x", UnitId.None, CardZone.Deck);
            setup.SetResource(TestBattle.PlayerSp, 0);
            setup.SetTurn(Team.Player, 2);
            var state = setup.Build();
            var rules = new BattleRules(NumberRules.Default, MovementRules.Default, CardCancelDestination.Hand, new TurnRules(10, 5, 2, 6));
            return (state, new ActionManager(state, new SeededRandom(1), null, null, null, rules), hand);
        }

        private static void NextPlayerTurn(ActionManager manager, BattleState state)
        {
            Assert.IsTrue(manager.EndTurn(Team.Player).Accepted);
            for (int i = 0; i < 5; i++) manager.Update();
            Assert.IsTrue(manager.EndTurn(Team.Enemy).Accepted);
            for (int i = 0; i < 5; i++) manager.Update();
            Assert.AreEqual(Team.Player, state.Turn.ActiveTeam);
        }

        [TestCase(3, 5)]
        [TestCase(5, 6)]
        [TestCase(6, 6)]
        public void TurnStartDraw_StopsAtHandLimit(int inHand, int expected)
        {
            var (state, manager, _) = Create(inHand, 10);
            NextPlayerTurn(manager, state);
            Assert.AreEqual(expected, state.Cards.Zone(CardZone.Hand).Count, "2장씩, 패 한도 6 까지만");
        }

        [Test]
        public void DiscardCard_MovesHandCardToDiscard_NoCost_NotLastUsed()
        {
            var (state, manager, hand) = Create(3, 0);
            Assert.IsTrue(manager.Submit(DiscardCardActionDefinition.Request(hand[1])).Accepted);
            for (int i = 0; i < 5; i++) manager.Update();
            Assert.IsTrue(state.Cards.TryGetZone(hand[1], out var zone) && zone == CardZone.Discard);
            Assert.AreEqual(2, state.Cards.Zone(CardZone.Hand).Count);
            Assert.AreEqual(CardId.None, state.Cards.LastUsed, "버리기는 사용이 아니다 (재충전 대상 아님)");
            Assert.IsFalse(manager.Submit(DiscardCardActionDefinition.Request(hand[1])).Accepted, "이미 버린 카드");
        }
    }

    internal static class SubmitResultTestExtensions
    {
        /// <summary>기절이 아니라 다른 사유(사거리 등)로만 거부됐거나 받아들여졌는지.</summary>
        public static bool IsRejectedForRangeOnly(this SubmitResult result) => result.Accepted || !result.Reason.Contains("기절");
    }
}
