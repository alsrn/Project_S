using ProjectS.Core.Display;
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
    /// 패시브 초안(광분·불굴·급성 중독), 패시브 상태 칸·상태이상의 문 1/문 2, 적 패시브 숨김과 발견 (설계서 6.3, 12장, 부록 A-10).
    /// 피해 계산식: 최종 공격력 × 계수 × 피해 증감 − 최종 방어력. 고정 피해는 수정 없음 (CLAUDE.md 「v3 반영 전 변경」).
    /// </summary>
    public sealed class PassiveTests
    {
        private static readonly PassiveCatalog Catalog = SamplePassives.Catalog();

        private static UnitStats Stats(int hp = 100, int attack = 10, int defense = 0) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(attack), Fixed.FromInt(defense), 3, 4);

        private sealed class Duel
        {
            public BattleState State;
            public UnitId Ally, Ally2, Enemy;
            public readonly List<CardId> Tagged = new List<CardId>();
            public readonly List<CardId> Basic = new List<CardId>();
        }

        /// <summary>아군 A(패시브 있음)·A2(없음)가 적 E 와 붙어 있다. A 의 패에 태그 카드 6장, 일반 카드 2장.</summary>
        private static Duel Create(string[] allyPassives = null, string[] enemyPassives = null, int enemyHp = 100,
            int enemyDefense = 0, bool enemyPassivesDiscovered = true)
        {
            var setup = new BattleSetup(6, 6);
            var d = new Duel
            {
                Ally = setup.AddUnit("ally", Team.Player, Stats(), new GridCoord(2, 3), allyPassives),
                Ally2 = setup.AddUnit("ally", Team.Player, Stats(), new GridCoord(3, 3)),
                Enemy = setup.AddUnit("enemy", Team.Enemy, Stats(enemyHp, 10, enemyDefense), new GridCoord(2, 2), enemyPassives),
            };
            for (int i = 0; i < 6; i++) d.Tagged.Add(setup.AddCard("tagged", d.Ally, CardZone.Hand));
            for (int i = 0; i < 2; i++) d.Basic.Add(setup.AddCard("basic", d.Ally, CardZone.Hand));
            if (enemyPassivesDiscovered && enemyPassives != null)
                foreach (var p in enemyPassives) setup.MarkDiscovered(new PassiveDiscoveryKey("enemy", p));
            setup.SetResource(TestBattle.PlayerSp, 10);
            setup.SetTurn(Team.Player, 1);
            d.State = setup.Build(Catalog);
            return d;
        }

        private static readonly CardActionDefinition TaggedCard = new CardActionDefinition(
            new CardDefinition("tagged", "광분 일격", 0, Fixed.FromPercent(100), new[] { FrenzyPassive.CardTag }), null, Catalog);

        private static readonly CardActionDefinition BasicCard = new CardActionDefinition(
            new CardDefinition("basic", "기본 공격", 0, Fixed.FromPercent(100)), null, Catalog);

        private static RuleContext Ctx(BattleState state) =>
            new RuleContext(state, RuleMode.Actual, new SeededRandom(1), Catalog, new RecordingLog());

        private static void RunToEnd(ActionManager manager, ManualPresenter presenter)
        {
            for (int i = 0; i < 20 && !manager.Scheduler.IsIdle; i++)
            {
                manager.Update();
                presenter.FinishAll();
            }

            manager.Update();
        }

        private static void Hit(RuleContext ctx, UnitId attacker, UnitId target, int amount = 1) =>
            UnitState.ApplyDamage(ctx, target, Fixed.FromInt(amount), new DamageInfo(attacker));

        private static ActionEvent TaggedUse(UnitId actor, UnitId target) =>
            new ActionEvent("광분 일격", actor, Team.Player, new[] { FrenzyPassive.CardTag }, new[] { TargetRef.ForUnit(target) });

        private static StatusRecord? Status(BattleState state, UnitId unit, string id, UnitId source) =>
            UnitState.FindStatus(state.Units.Get(unit), id, source);

        // ---------------- 피해 계산식 ----------------

        [Test]
        public void CardDamage_IsAttackTimesCoefficientTimesMultiplierMinusDefense()
        {
            var passives = new PassiveCatalog(new PassiveBehavior[] { new ModifierPassive("x1.5", Fixed.FromPercent(150), Fixed.Zero) });
            var setup = new BattleSetup(4, 4);
            var a = setup.AddUnit("ally", Team.Player, Stats(attack: 10), new GridCoord(0, 0), new[] { "x1.5" });
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(defense: 2), new GridCoord(1, 0));
            var state = setup.Build();

            Assert.AreEqual(Fixed.FromInt(28), DamageFormula.Card(state, passives, Team.Player, a, e, Fixed.FromPercent(200)),
                "10 × 2 × 1.5 − 2 = 28");
            Assert.AreEqual(Fixed.FromInt(30), DamageFormula.Card(state, passives, Team.Player, a, UnitId.None, Fixed.FromPercent(200)),
                "대상이 없으면 방어력 없이");
        }

        [Test]
        public void FixedDamage_IgnoresMultiplierAndDefense()
        {
            var setup = new BattleSetup(4, 4);
            var a = setup.AddUnit("ally", Team.Player, Stats(), new GridCoord(0, 0), new[] { "x1.5" });
            var e = setup.AddUnit("enemy", Team.Enemy, Stats(defense: 5), new GridCoord(1, 0));
            var state = setup.Build();
            var passives = new PassiveCatalog(new PassiveBehavior[] { new ModifierPassive("x1.5", Fixed.FromPercent(150), Fixed.Zero) });

            var effect = new FixedDamageEffect(0, Fixed.FromInt(7));
            Assert.AreEqual(Fixed.FromInt(7), effect.Compute(state, passives, Team.Player, a, TargetRef.ForUnit(e)));
        }

        // ---------------- 문 1 / 문 2: 패시브 상태 칸 ----------------

        [Test]
        public void PassiveSlot_DoorOneWritesCopyAndBundle_DoorTwoOnlyWrites()
        {
            var d = Create();
            var ctx = Ctx(d.State);
            var value = PassiveValue.OfNumber(Fixed.FromInt(3));

            UnitState.SetPassiveSlot(ctx, d.Ally, "test.n", value);
            UnitState.SetPassiveSlot(ctx, d.Ally, "test.n", value);

            Assert.AreEqual(1, ctx.Bundle.Changes.Count, "같은 값은 다시 적지 않는다");
            Assert.IsInstanceOf<PassiveSlotChanged>(ctx.Bundle.Changes[0]);
            Assert.IsFalse(d.State.Units.Get(d.Ally).PassiveSlots.ContainsKey("test.n"), "원본은 그대로");
            Assert.AreEqual(value, ctx.State.Units.Get(d.Ally).PassiveSlots["test.n"]);

            var log = new RecordingLog();
            Assert.AreEqual(0, ResultApplier.Apply(d.State, ctx.Bundle, log));
            Assert.AreEqual(value, d.State.Units.Get(d.Ally).PassiveSlots["test.n"]);
            Assert.AreEqual(1, ResultApplier.Apply(d.State, ctx.Bundle, log), "이전 값이 다르면 정합성 불일치");

            var clear = Ctx(d.State);
            UnitState.SetPassiveSlot(clear, d.Ally, "test.n", null);
            ResultApplier.Apply(d.State, clear.Bundle, log);
            Assert.IsFalse(d.State.Units.Get(d.Ally).PassiveSlots.ContainsKey("test.n"), "null 은 칸을 지운다");
        }

        [Test]
        public void Status_DoorOne_AddReplaceRemove_SeparatePerSource()
        {
            var d = Create();
            var ctx = Ctx(d.State);

            UnitState.SetStatus(ctx, d.Enemy, new StatusRecord("s", d.Ally, 2, 1));
            UnitState.SetStatus(ctx, d.Enemy, new StatusRecord("s", d.Ally2, 2, 1));
            UnitState.SetStatus(ctx, d.Enemy, new StatusRecord("s", d.Ally, 3, 4));
            UnitState.RemoveStatus(ctx, d.Enemy, "s", d.Ally2);

            CollectionAssert.AreEqual(new[] { new StatusRecord("s", d.Ally, 3, 4) }, ctx.State.Units.Get(d.Enemy).Statuses);
            CollectionAssert.IsEmpty(d.State.Units.Get(d.Enemy).Statuses, "원본은 그대로");

            Assert.AreEqual(0, ResultApplier.Apply(d.State, ctx.Bundle, new RecordingLog()));
            CollectionAssert.AreEqual(ctx.State.Units.Get(d.Enemy).Statuses, d.State.Units.Get(d.Enemy).Statuses,
                "문 2 는 같은 쓰기 함수로 같은 결과");
        }

        // ---------------- 광분 ----------------

        [Test]
        public void Frenzy_TaggedCardOnEnemy_StacksAfterTheCard_BonusFromNextCard_SameInProjection()
        {
            var d = Create(allyPassives: new[] { FrenzyPassive.PassiveId });
            var presenter = new ManualPresenter();
            var manager = new ActionManager(d.State, new SeededRandom(1), Catalog, presenter);

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(TaggedCard, d.Tagged[0], d.Ally, Team.Player, d.Enemy)).Accepted);
            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(TaggedCard, d.Tagged[1], d.Ally, Team.Player, d.Enemy)).Accepted);
            Assert.AreEqual(Fixed.FromInt(70), manager.Project(Team.Player).State.Units.Get(d.Enemy).Hp, "예상도 같은 코드: 10 + 20");

            RunToEnd(manager, presenter);
            Assert.AreEqual(Fixed.FromInt(70), d.State.Units.Get(d.Enemy).Hp, "첫 카드 10 (중첩은 카드 뒤에 쌓인다), 둘째 20");
            Assert.AreEqual(2, FrenzyPassive.Stacks(d.State, d.Ally));

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(BasicCard, d.Basic[0], d.Ally, Team.Player, d.Enemy)).Accepted);
            RunToEnd(manager, presenter);
            Assert.AreEqual(2, FrenzyPassive.Stacks(d.State, d.Ally), "태그 없는 카드는 쌓지 않는다");
            Assert.AreEqual(Fixed.FromInt(40), d.State.Units.Get(d.Enemy).Hp, "공격력 보너스는 모든 공격에 붙는다");
        }

        [Test]
        public void Frenzy_CapsAtFive_AddsDefenseOnlyAtMax()
        {
            var d = Create(allyPassives: new[] { FrenzyPassive.PassiveId });
            var ctx = Ctx(d.State);

            for (int i = 0; i < 4; i++) PassiveRunner.AfterAction(ctx, TaggedUse(d.Ally, d.Enemy));
            Assert.AreEqual(Fixed.FromInt(50), DamageFormula.Attack(ctx.State, Catalog, Team.Player, d.Ally, UnitId.None));
            Assert.AreEqual(Fixed.Zero, DamageFormula.Defense(ctx.State, Catalog, Team.Player, d.Ally, UnitId.None));

            PassiveRunner.AfterAction(ctx, TaggedUse(d.Ally, d.Enemy));
            PassiveRunner.AfterAction(ctx, TaggedUse(d.Ally, d.Enemy));
            Assert.AreEqual(5, FrenzyPassive.Stacks(ctx.State, d.Ally), "최대 5중첩");
            Assert.AreEqual(Fixed.FromInt(60), DamageFormula.Attack(ctx.State, Catalog, Team.Player, d.Ally, UnitId.None));
            Assert.AreEqual(Fixed.FromInt(10), DamageFormula.Defense(ctx.State, Catalog, Team.Player, d.Ally, UnitId.None),
                "최대 중첩이면 방어력 +10");

            PassiveRunner.AfterAction(ctx, TaggedUse(d.Ally, d.Ally2));
            Assert.AreEqual(5, FrenzyPassive.Stacks(ctx.State, d.Ally));
        }

        [Test]
        public void Frenzy_OnlyEnemyTargetsCount()
        {
            var d = Create(allyPassives: new[] { FrenzyPassive.PassiveId });
            var ctx = Ctx(d.State);

            PassiveRunner.AfterAction(ctx, TaggedUse(d.Ally, d.Ally2));
            PassiveRunner.AfterAction(ctx, TaggedUse(d.Ally2, d.Enemy));

            Assert.AreEqual(0, FrenzyPassive.Stacks(ctx.State, d.Ally), "아군 대상, 다른 유닛의 사용은 세지 않는다");
            Assert.AreEqual(0, ctx.Bundle.Changes.Count, "효과가 없으면 장부를 건드리지 않는다");
        }

        [Test]
        public void Frenzy_ResetsAtOwnTurnEnd_OnlyIfNoAttackThatTurn()
        {
            var d = Create(allyPassives: new[] { FrenzyPassive.PassiveId });
            var ctx = Ctx(d.State);
            for (int i = 0; i < 3; i++) PassiveRunner.AfterAction(ctx, TaggedUse(d.Ally, d.Enemy));

            PassiveRunner.OnTurnEnd(ctx, Team.Enemy, 1);
            Assert.IsTrue(ctx.State.Units.Get(d.Ally).PassiveSlots.ContainsKey(FrenzyPassive.AttackedKey), "상대 턴 종료는 상관없다");

            PassiveRunner.OnTurnEnd(ctx, Team.Player, 1);
            Assert.AreEqual(3, FrenzyPassive.Stacks(ctx.State, d.Ally), "이번 턴에 공격했으므로 유지");

            Hit(ctx, d.Ally, d.Enemy);
            PassiveRunner.OnTurnEnd(ctx, Team.Player, 2);
            Assert.AreEqual(3, FrenzyPassive.Stacks(ctx.State, d.Ally), "태그 없는 공격(피해)도 공격이다");

            PassiveRunner.OnTurnEnd(ctx, Team.Player, 3);
            Assert.AreEqual(0, FrenzyPassive.Stacks(ctx.State, d.Ally), "공격하지 않고 턴이 지나면 초기화");
            CollectionAssert.IsEmpty(ctx.State.Units.Get(d.Ally).PassiveSlots, "중첩 0 이면 칸을 두지 않는다");
        }

        // ---------------- 불굴 ----------------

        [Test]
        public void Indomitable_DefenseBonus_LinearFrom75To25Percent()
        {
            Fixed Bonus(int hp) => IndomitablePassive.Bonus(Fixed.FromInt(hp), Fixed.FromInt(100));

            Assert.AreEqual(Fixed.Zero, Bonus(100));
            Assert.AreEqual(Fixed.Zero, Bonus(76));
            Assert.AreEqual(Fixed.FromInt(5), Bonus(75));
            Assert.AreEqual(Fixed.FromRaw(1750), Bonus(50), "중간이면 17.5 (소수점 유지)");
            Assert.AreEqual(Fixed.FromInt(30), Bonus(25));
            Assert.AreEqual(Fixed.FromInt(30), Bonus(10), "25% 아래는 +30 유지");
            Assert.AreEqual(Fixed.FromInt(5), IndomitablePassive.Bonus(Fixed.FromRaw(2250), Fixed.FromInt(30)), "비율로 본다");
        }

        [Test]
        public void Indomitable_FeedsCardDamage()
        {
            var d = Create(enemyPassives: new[] { IndomitablePassive.PassiveId }, enemyDefense: 2);
            d.State.Units.Get(d.Enemy).Hp = Fixed.FromInt(50);

            Assert.AreEqual(Fixed.FromRaw(1050),
                DamageFormula.Card(d.State, Catalog, Team.Player, d.Ally, d.Enemy, Fixed.FromPercent(300)), "30 − (2 + 17.5)");
        }

        // ---------------- 급성 중독 ----------------

        [Test]
        public void AcuteToxin_StackPerHit_AmplifiesDamageFromAnySource()
        {
            var d = Create(allyPassives: new[] { AcuteToxinPassive.PassiveId });
            var ctx = Ctx(d.State);

            Hit(ctx, d.Ally, d.Enemy);
            Hit(ctx, d.Ally, d.Enemy);
            Hit(ctx, d.Ally2, d.Enemy);

            Assert.AreEqual(new StatusRecord(AcuteToxinPassive.StackStatus.StatusId, d.Ally, 2, 2),
                Status(ctx.State, d.Enemy, AcuteToxinPassive.StackStatus.StatusId, d.Ally), "소유자의 피해만 스택을 쌓는다");
            Assert.AreEqual(Fixed.FromRaw(1060), DamageFormula.Card(ctx.State, Catalog, Team.Player, d.Ally2, d.Enemy, Fixed.One),
                "다른 아군의 피해도 10 × 1.06");
        }

        [Test]
        public void AcuteToxin_StacksLastTwoRounds_RefreshedByHit()
        {
            var d = Create(allyPassives: new[] { AcuteToxinPassive.PassiveId });
            var ctx = Ctx(d.State);
            var id = AcuteToxinPassive.StackStatus.StatusId;

            Hit(ctx, d.Ally, d.Enemy);
            PassiveRunner.OnTurnStart(ctx, Team.Enemy, 1);
            Assert.AreEqual(2, Status(ctx.State, d.Enemy, id, d.Ally)?.RemainingTurns, "라운드 시작(플레이어 턴 시작)에만 준다");

            PassiveRunner.OnTurnStart(ctx, Team.Player, 2);
            Assert.AreEqual(1, Status(ctx.State, d.Enemy, id, d.Ally)?.RemainingTurns);

            Hit(ctx, d.Ally, d.Enemy);
            Assert.AreEqual(new StatusRecord(id, d.Ally, 2, 2), Status(ctx.State, d.Enemy, id, d.Ally), "맞으면 2턴으로 갱신");

            PassiveRunner.OnTurnStart(ctx, Team.Player, 3);
            PassiveRunner.OnTurnStart(ctx, Team.Player, 4);
            Assert.IsNull(Status(ctx.State, d.Enemy, id, d.Ally), "2턴 동안 맞지 않으면 사라진다");
        }

        [Test]
        public void AcuteToxin_FiveStacks_DotIgnoresDefense_RefreshedAtMax_OutlivesStacks()
        {
            var d = Create(allyPassives: new[] { AcuteToxinPassive.PassiveId }, enemyHp: 1000, enemyDefense: 5);
            var ctx = Ctx(d.State);
            var stack = AcuteToxinPassive.StackStatus.StatusId;
            var dot = AcuteToxinPassive.DotStatus.StatusId;

            for (int i = 0; i < 4; i++) Hit(ctx, d.Ally, d.Enemy);
            Assert.IsNull(Status(ctx.State, d.Enemy, dot, d.Ally));
            Hit(ctx, d.Ally, d.Enemy);
            Assert.AreEqual(5, Status(ctx.State, d.Enemy, dot, d.Ally)?.RemainingTurns, "5스택이면 지속 피해 5턴");

            PassiveRunner.OnTurnStart(ctx, Team.Enemy, 1);
            Assert.AreEqual(Fixed.FromInt(1000 - 5 - 100), ctx.State.Units.Get(d.Enemy).Hp, "고정 100: 방어력·피해 증감 없음");
            Assert.AreEqual(4, Status(ctx.State, d.Enemy, dot, d.Ally)?.RemainingTurns);
            Assert.AreEqual(5, Status(ctx.State, d.Enemy, stack, d.Ally)?.Stacks, "지속 피해는 스택을 쌓지 않는다");

            Hit(ctx, d.Ally, d.Enemy);
            Assert.AreEqual(5, Status(ctx.State, d.Enemy, stack, d.Ally)?.Stacks, "5스택 유지");
            Assert.AreEqual(5, Status(ctx.State, d.Enemy, dot, d.Ally)?.RemainingTurns, "5스택에서 맞으면 지속 피해 갱신");

            PassiveRunner.OnTurnStart(ctx, Team.Player, 2);
            PassiveRunner.OnTurnStart(ctx, Team.Player, 3);
            Assert.IsNull(Status(ctx.State, d.Enemy, stack, d.Ally));
            Assert.AreEqual(5, Status(ctx.State, d.Enemy, dot, d.Ally)?.RemainingTurns, "스택이 사라져도 지속 피해는 남는다 (적 턴에만 준다)");

            for (int turn = 2; turn <= 6; turn++) PassiveRunner.OnTurnStart(ctx, Team.Enemy, turn);
            Assert.IsNull(Status(ctx.State, d.Enemy, dot, d.Ally), "5번 주고 사라진다");
            Assert.AreEqual(Fixed.FromInt(1000 - 6 - 600), ctx.State.Units.Get(d.Enemy).Hp);
        }

        [Test]
        public void AcuteToxin_ThroughPipeline_StatusReachesOriginalAtBoundary_AndTicksAtTurnStart()
        {
            var d = Create(allyPassives: new[] { AcuteToxinPassive.PassiveId });
            var presenter = new ManualPresenter();
            var manager = new ActionManager(d.State, new SeededRandom(1), Catalog, presenter);
            var id = AcuteToxinPassive.StackStatus.StatusId;

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(BasicCard, d.Basic[0], d.Ally, Team.Player, d.Enemy)).Accepted);
            Assert.IsNotNull(Status(manager.Project(Team.Player).State, d.Enemy, id, d.Ally), "예상에도 반영");
            manager.Update();
            Assert.IsNull(Status(d.State, d.Enemy, id, d.Ally), "경계 전에는 원본 그대로");

            RunToEnd(manager, presenter);
            Assert.AreEqual(1, Status(d.State, d.Enemy, id, d.Ally)?.Stacks);

            Assert.IsTrue(manager.EndTurn(Team.Player).Accepted);
            RunToEnd(manager, presenter);
            Assert.IsTrue(manager.EndTurn(Team.Enemy).Accepted);
            RunToEnd(manager, presenter);
            Assert.AreEqual(1, Status(d.State, d.Enemy, id, d.Ally)?.RemainingTurns, "다음 라운드 시작에 1 줄었다");
        }

        // ---------------- 적 패시브 숨김과 발견 (6.3) ----------------

        [Test]
        public void UndiscoveredEnemyPassive_RemovedFromPlayerView_WithItsSlots()
        {
            var d = Create(allyPassives: new[] { FrenzyPassive.PassiveId }, enemyPassives: new[] { FrenzyPassive.PassiveId },
                enemyPassivesDiscovered: false);
            var enemy = d.State.Units.Get(d.Enemy);
            enemy.MutablePassiveSlots[FrenzyPassive.StacksKey] = PassiveValue.OfNumber(Fixed.FromInt(2));
            enemy.MutablePassiveSlots["other.x"] = PassiveValue.OfFlag(true);
            var manager = new ActionManager(d.State, new SeededRandom(1), Catalog);

            var seen = manager.Observe(Team.Player).State;
            CollectionAssert.IsEmpty(seen.Units.Get(d.Enemy).PassiveIds);
            CollectionAssert.AreEqual(new[] { "other.x" }, seen.Units.Get(d.Enemy).PassiveSlots.Keys, "그 패시브의 칸만 지운다");
            CollectionAssert.AreEqual(new[] { FrenzyPassive.PassiveId }, seen.Units.Get(d.Ally).PassiveIds, "아군 패시브는 그대로");
            CollectionAssert.AreEqual(new[] { FrenzyPassive.PassiveId }, manager.Observe(Team.Enemy).State.Units.Get(d.Enemy).PassiveIds,
                "적 진영은 자기 패시브를 안다");
            CollectionAssert.AreEqual(new[] { FrenzyPassive.PassiveId }, d.State.Units.Get(d.Enemy).PassiveIds, "원본은 그대로");
        }

        /// <summary>스택 막대 값 (표시 창구 UnitDetail.StackGauges): 광분은 늘 0~5, 급성 중독 스택은 붙어 있을 때만. 모르는 적 패시브는 안 보인다.</summary>
        [Test]
        public void Detail_StackGauges_FrenzyAndPoisonStacks()
        {
            var setup = new BattleSetup(4, 4);
            var ally = setup.AddUnit("clare", Team.Player, Stats(), new GridCoord(0, 0), new[] { FrenzyPassive.PassiveId });
            var enemy = setup.AddUnit("raptor", Team.Enemy, Stats(), new GridCoord(1, 0), new[] { FrenzyPassive.PassiveId });
            var state = setup.Build();
            state.Units.Get(enemy).MutableStatuses.Add(new StatusRecord(AcuteToxinPassive.StackStatus.StatusId, ally, 2, stacks: 3));
            var manager = new ActionManager(state, new SeededRandom(1), Catalog);
            var display = new BattleDisplay(manager);

            var mine = display.Detail(Team.Player, ally).StackGauges;
            Assert.AreEqual(1, mine.Count);
            Assert.AreEqual((FrenzyPassive.PassiveId, true, 0, FrenzyPassive.MaxStacks), (mine[0].Id, mine[0].FromPassive, mine[0].Stacks, mine[0].Max));

            var theirs = display.Detail(Team.Player, enemy).StackGauges;
            Assert.AreEqual(1, theirs.Count, "발견하지 않은 적 광분은 막대가 없다");
            Assert.AreEqual((AcuteToxinPassive.StackStatus.StatusId, false, 3, AcuteToxinPassive.MaxStacks),
                (theirs[0].Id, theirs[0].FromPassive, theirs[0].Stacks, theirs[0].Max));
        }

        [Test]
        public void DiscoveryKey_IsEnemyDefinition_SoSameKindIsVisible()
        {
            var setup = new BattleSetup(4, 4);
            setup.AddUnit("goblin", Team.Enemy, Stats(), new GridCoord(0, 0), new[] { "frenzy" });
            setup.AddUnit("goblin", Team.Enemy, Stats(), new GridCoord(1, 0), new[] { "frenzy" });
            setup.AddUnit("orc", Team.Enemy, Stats(), new GridCoord(2, 0), new[] { "frenzy" });
            setup.MarkDiscovered(new PassiveDiscoveryKey("goblin", "frenzy"));
            var manager = new ActionManager(setup.Build(), new SeededRandom(1), Catalog);

            var counts = manager.Observe(Team.Player).State.Units.All.Select(u => u.PassiveIds.Count).ToArray();
            CollectionAssert.AreEqual(new[] { 1, 1, 0 }, counts);
        }

        [Test]
        public void ModifierOnlyPassive_DiscoveredWhenItChangesActualDamage_NotShownInPreviewBefore()
        {
            var d = Create(enemyPassives: new[] { IndomitablePassive.PassiveId }, enemyPassivesDiscovered: false);
            d.State.Units.Get(d.Enemy).Hp = Fixed.FromInt(80);
            var presenter = new ManualPresenter();
            var manager = new ActionManager(d.State, new SeededRandom(1), Catalog, presenter);

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(BasicCard, d.Basic[0], d.Ally, Team.Player, d.Enemy)).Accepted);
            RunToEnd(manager, presenter);
            Assert.AreEqual(Fixed.FromInt(70), d.State.Units.Get(d.Enemy).Hp, "80% 에서는 수정값이 없다");
            CollectionAssert.IsEmpty(manager.DiscoveredPassives, "수정값을 내지 않았으니 발동이 아니다");

            Assert.IsTrue(manager.Submit(CardActionDefinition.Request(BasicCard, d.Basic[1], d.Ally, Team.Player, d.Enemy)).Accepted);
            Assert.AreEqual(Fixed.FromInt(60), manager.Project(Team.Player).State.Units.Get(d.Enemy).Hp, "미리보기에는 불굴이 없다");
            RunToEnd(manager, presenter);

            Assert.AreEqual(Fixed.FromRaw(6750), d.State.Units.Get(d.Enemy).Hp, "실제로는 70% → 방어력 +7.5, 10 − 7.5 = 2.5");
            CollectionAssert.AreEqual(new[] { new PassiveDiscoveryKey("enemy", IndomitablePassive.PassiveId) },
                manager.DiscoveredPassives.ToArray(), "0 이 아닌 수정값을 냈으므로 발견");
            CollectionAssert.Contains(manager.Observe(Team.Player).State.Units.Get(d.Enemy).PassiveIds, IndomitablePassive.PassiveId);
        }
    }
}
