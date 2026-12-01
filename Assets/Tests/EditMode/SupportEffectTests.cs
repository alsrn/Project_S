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
    /// <summary>1스테이지 카드 효과 (B-2): 방어 무시, 회복, 기간 능력치 증감, 디버프 해제, SP 회복, 이동 추가, 범위 효과, 재사용 대기, 적 AI 기술 우선순위.</summary>
    public sealed class SupportEffectTests
    {
        private sealed class Arena
        {
            public BattleState State;
            public UnitId A, B, E, E2;
            public ActionManager Manager;

            public UnitRecord Unit(UnitId id) => State.Units.Get(id);
        }

        private static UnitStats Stats(int hp = 1000, int atk = 40, int def = 30, int range = 3) =>
            new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(atk), Fixed.FromInt(def), range, 4);

        /// <summary>A(0,0) B(1,0) 아군, E(2,0) E2(5,5) 적. 플레이어 턴 1 에서 시작한다. 스킬들이 거는 상태이상을 카탈로그에 등록한다.</summary>
        private static Arena Create(IEnumerable<SkillDefinition> skills, int sp = 5, int spMax = 10, int aHp = 1000)
        {
            var setup = new BattleSetup(6, 6);
            var arena = new Arena
            {
                A = setup.AddUnit("a", Team.Player, Stats(hp: aHp), new GridCoord(0, 0)),
                B = setup.AddUnit("b", Team.Player, Stats(), new GridCoord(1, 0)),
                E = setup.AddUnit("e", Team.Enemy, Stats(), new GridCoord(2, 0)),
                E2 = setup.AddUnit("e", Team.Enemy, Stats(), new GridCoord(5, 5)),
            };
            setup.SetResource(TestBattle.PlayerSp, sp);
            setup.SetTurn(Team.Player, 1);
            var catalog = new PassiveCatalog(Array.Empty<PassiveBehavior>(), skills.SelectMany(s => s.Statuses));
            arena.State = setup.Build(catalog);
            var rules = new BattleRules(NumberRules.Default, MovementRules.Default, CardCancelDestination.Hand, new TurnRules(spMax, 5));
            arena.Manager = new ActionManager(arena.State, new SeededRandom(5), catalog, null, null, rules);
            return arena;
        }

        private static SubmitResult Use(Arena arena, SkillDefinition skill, UnitId actor, Team team, params TargetRef[] targets)
        {
            var definition = new SkillActionDefinition("시험 기술", skill, arena.Manager.Rules, arena.Manager.Passives);
            var result = arena.Manager.Submit(SkillActionDefinition.Request(definition, actor, team, targets,
                team == Team.Player ? ActionSource.Player : ActionSource.Enemy));
            arena.Manager.Update();
            return result;
        }

        /// <summary>그 진영의 턴이 될 때까지 턴을 넘긴다 (턴 종료 → 상대 턴 시작, 7.2).</summary>
        private static void PassTo(Arena arena, Team team)
        {
            for (int i = 0; i < 4 && arena.State.Turn.ActiveTeam != team; i++)
            {
                Assert.IsTrue(arena.Manager.EndTurn(arena.State.Turn.ActiveTeam).Accepted);
                for (int u = 0; u < 5; u++) arena.Manager.Update();
            }

            Assert.AreEqual(team, arena.State.Turn.ActiveTeam);
        }

        private static TargetStep EnemyInArea => new TargetStep(TargetChoice.Unit, TeamRelation.Enemy, RangeBasis.CasterAttackArea);
        private static TargetStep AllyInArea => new TargetStep(TargetChoice.Unit, TeamRelation.Ally, RangeBasis.CasterAttackArea);

        private static StatModifierStatus Mod(string id, StatKind stat, int add = 0, int multiplyPercent = 100, StatRole role = StatRole.Own) =>
            new StatModifierStatus(id, stat, role, Fixed.FromPercent(multiplyPercent), Fixed.FromInt(add));

        [Test]
        public void IgnoreDefense_SkipsDefenseOnly()
        {
            var normal = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.FromPercent(300)) });
            var pierce = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.FromPercent(300), true) });
            var arena = Create(new[] { normal, pierce });

            Assert.IsTrue(Use(arena, normal, arena.B, Team.Player, TargetRef.ForUnit(arena.E)).Accepted);
            Assert.AreEqual(Fixed.FromInt(1000 - 90), arena.Unit(arena.E).Hp, "40×3 − 30");
            Assert.IsTrue(Use(arena, pierce, arena.B, Team.Player, TargetRef.ForUnit(arena.E)).Accepted);
            Assert.AreEqual(Fixed.FromInt(1000 - 90 - 120), arena.Unit(arena.E).Hp, "40×3, 방어 무시");
        }

        [Test]
        public void Heal_ClampedToMaxHp_PercentBases()
        {
            var hit = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new FixedDamageEffect(0, Fixed.FromInt(500)) });
            var healCurrent = new SkillDefinition(null, new SkillEffect[] { new HealEffect(UnitTargetEffect.Caster, HealBasis.CurrentHpPercent, Fixed.FromPercent(20)) });
            var healMax = new SkillDefinition(null, new SkillEffect[] { new HealEffect(UnitTargetEffect.Caster, HealBasis.MaxHpPercent, Fixed.FromPercent(80)) });
            var arena = Create(new[] { hit, healCurrent, healMax });

            PassTo(arena, Team.Enemy);
            Assert.IsTrue(Use(arena, hit, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B)).Accepted);
            Assert.AreEqual(Fixed.FromInt(500), arena.Unit(arena.B).Hp);
            PassTo(arena, Team.Player);
            Use(arena, healCurrent, arena.B, Team.Player);
            Assert.AreEqual(Fixed.FromInt(600), arena.Unit(arena.B).Hp, "현재 HP 500 의 20%");
            Use(arena, healMax, arena.B, Team.Player);
            Assert.AreEqual(Fixed.FromInt(1000), arena.Unit(arena.B).Hp, "최대 HP 를 넘지 않는다");
        }

        [Test]
        public void StatStatus_ModifiesDamage_ExpiresAtCastersNextTurnStart()
        {
            var buff = Mod("buff-atk", StatKind.Attack, add: 70);
            var empower = new SkillDefinition(null, new SkillEffect[] { new ApplyStatusEffect(UnitTargetEffect.Caster, buff, 1) });
            var strike = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.One) });
            var arena = Create(new[] { empower, strike });

            Use(arena, empower, arena.B, Team.Player);
            Use(arena, strike, arena.B, Team.Player, TargetRef.ForUnit(arena.E));
            Assert.AreEqual(Fixed.FromInt(1000 - 80), arena.Unit(arena.E).Hp, "(40 + 70) − 30");

            PassTo(arena, Team.Enemy);
            Assert.AreEqual(1, arena.Unit(arena.B).Statuses.Count, "상대 턴 동안은 남는다");
            PassTo(arena, Team.Player);
            Assert.AreEqual(0, arena.Unit(arena.B).Statuses.Count, "건 쪽의 다음 턴이 시작되면 사라진다");
        }

        [Test]
        public void EnemyAppliedStatus_LastsThroughPlayerTurn()
        {
            var guard = Mod("enemy-guard", StatKind.Defense, add: 10);
            var harden = new SkillDefinition(null, new SkillEffect[] { new ApplyStatusEffect(UnitTargetEffect.Caster, guard, 1) });
            var arena = Create(new[] { harden });

            PassTo(arena, Team.Enemy);
            Use(arena, harden, arena.E, Team.Enemy);
            PassTo(arena, Team.Player);
            Assert.AreEqual(1, arena.Unit(arena.E).Statuses.Count, "적이 건 1턴짜리는 플레이어 턴 동안 남는다");
            PassTo(arena, Team.Enemy);
            Assert.AreEqual(0, arena.Unit(arena.E).Statuses.Count);
        }

        [Test]
        public void Venom_HalvesDefense_DoublesDamageTaken()
        {
            var venom = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[]
            {
                new ApplyStatusEffect(0, Mod("venom-def", StatKind.Defense, multiplyPercent: 50), 1),
                new ApplyStatusEffect(0, Mod("venom-taken", StatKind.Damage, multiplyPercent: 200, role: StatRole.DamageTaken), 1),
            });
            var strike = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.One) });
            var arena = Create(new[] { venom, strike });

            Use(arena, venom, arena.B, Team.Player, TargetRef.ForUnit(arena.E));
            Use(arena, strike, arena.B, Team.Player, TargetRef.ForUnit(arena.E));
            Assert.AreEqual(Fixed.FromInt(1000 - 65), arena.Unit(arena.E).Hp, "40 × 2 − 30 × ½");
        }

        [Test]
        public void Cleanse_RemovesDebuffsOnly()
        {
            var debuff = Mod("weak", StatKind.Attack, multiplyPercent: 50);
            var buff = Mod("strong", StatKind.Defense, add: 20);
            var curse = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new ApplyStatusEffect(0, debuff, 2) });
            var bless = new SkillDefinition(null, new SkillEffect[] { new ApplyStatusEffect(UnitTargetEffect.Caster, buff, 2) });
            var cleanse = new SkillDefinition(null, new SkillEffect[] { new CleanseEffect(UnitTargetEffect.Caster) });
            var arena = Create(new[] { curse, bless, cleanse });

            PassTo(arena, Team.Enemy);
            Use(arena, curse, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B));
            PassTo(arena, Team.Player);
            Use(arena, bless, arena.B, Team.Player);
            Assert.AreEqual(2, arena.Unit(arena.B).Statuses.Count);
            Use(arena, cleanse, arena.B, Team.Player);
            CollectionAssert.AreEqual(new[] { "strong" }, arena.Unit(arena.B).Statuses.Select(s => s.StatusId).ToArray());
        }

        [Test]
        public void RestoreSp_CappedAtTurnMax_GrantMove_AddsBudget()
        {
            var restore = new SkillDefinition(null, new SkillEffect[] { new RestoreSpEffect(3) });
            var hasten = new SkillDefinition(null, new SkillEffect[] { new GrantMoveEffect(UnitTargetEffect.Caster, 1) });
            var arena = Create(new[] { restore, hasten }, sp: 8, spMax: 10);

            Use(arena, restore, UnitId.None, Team.Player);
            Assert.AreEqual(10, arena.State.Resources.Get(TestBattle.PlayerSp).Current, "8 + 3 → 최대 10");

            var budget = ResourceKey.ForUnit(ResourceKind.MoveBudget, arena.A);
            int before = arena.State.Resources.Get(budget).Current;
            Use(arena, hasten, arena.A, Team.Player);
            Assert.AreEqual(before + 1, arena.State.Resources.Get(budget).Current);
        }

        [Test]
        public void Area_HitsOnlyMatchingTeamInsideArea()
        {
            var tile = new TargetStep(TargetChoice.Tile, TeamRelation.Any, RangeBasis.None);
            var barrage = new SkillDefinition(new[] { tile }, new SkillEffect[]
            {
                new AreaFixedDamageEffect(0, 3, TeamRelation.Enemy, Fixed.FromInt(100)),
                new AreaFixedDamageEffect(0, 3, TeamRelation.Ally, Fixed.FromInt(50)),
                new AreaStatusEffect(0, 3, TeamRelation.Ally, Mod("shaken", StatKind.Defense, multiplyPercent: 50), 1),
            });
            var arena = Create(new[] { barrage });

            Assert.IsTrue(Use(arena, barrage, UnitId.None, Team.Player, TargetRef.ForTile(new GridCoord(2, 1))).Accepted);
            Assert.AreEqual(Fixed.FromInt(900), arena.Unit(arena.E).Hp, "범위 안의 적");
            Assert.AreEqual(Fixed.FromInt(950), arena.Unit(arena.B).Hp, "범위 안의 아군");
            Assert.AreEqual(Fixed.FromInt(1000), arena.Unit(arena.A).Hp, "(0,0) 은 (2,1) 중심 3×3 밖");
            Assert.AreEqual(Fixed.FromInt(1000), arena.Unit(arena.E2).Hp);
            Assert.AreEqual(1, arena.Unit(arena.B).Statuses.Count);
            Assert.AreEqual(0, arena.Unit(arena.E).Statuses.Count, "적에게는 아군용 상태이상이 붙지 않는다");
        }

        [Test]
        public void Cooldown_BlocksReuseUntilTwoOwnTurnStarts()
        {
            var charge = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[]
            {
                new CooldownEffect("charge-cd", 2), new CoefficientDamageEffect(0, Fixed.One),
            });
            var arena = Create(new[] { charge });

            PassTo(arena, Team.Enemy);
            Assert.IsTrue(Use(arena, charge, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B)).Accepted);
            var again = Use(arena, charge, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B));
            Assert.IsFalse(again.Accepted);
            StringAssert.Contains("재사용 대기", again.Reason);

            PassTo(arena, Team.Player);
            PassTo(arena, Team.Enemy);
            Assert.IsFalse(Use(arena, charge, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B)).Accepted, "적 턴 한 번 지나도 아직");
            PassTo(arena, Team.Player);
            PassTo(arena, Team.Enemy);
            Assert.IsTrue(Use(arena, charge, arena.E, Team.Enemy, TargetRef.ForUnit(arena.B)).Accepted, "두 번째 자기 턴 시작에 풀린다");
        }

        [Test]
        public void EnemyAI_UsesFirstAvailableSkillByPriority()
        {
            var charge = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[]
            {
                new CooldownEffect("charge-cd", 2), new CoefficientDamageEffect(0, Fixed.FromPercent(200)),
            });
            var strike = new SkillDefinition(new[] { EnemyInArea }, new SkillEffect[] { new CoefficientDamageEffect(0, Fixed.One) });
            var arena = Create(new[] { charge, strike });
            var rules = arena.Manager.Rules;
            var skills = new List<SkillActionDefinition>
            {
                new SkillActionDefinition("돌진", charge, rules, arena.Manager.Passives),
                new SkillActionDefinition("내려 찍기", strike, rules, arena.Manager.Passives),
            };
            var ai = new SimpleEnemyAI(unit => unit == arena.E ? skills : new List<SkillActionDefinition>(), rules);
            PassTo(arena, Team.Enemy);

            ai.TakeTurn(arena.Manager);
            for (int i = 0; i < 10; i++) arena.Manager.Update();
            Assert.AreEqual(Fixed.FromInt(1000 - 50), arena.Unit(arena.B).Hp, "돌진: 40 × 2 − 30 (A 는 범위 밖)");
            Assert.AreEqual(Team.Player, arena.State.Turn.ActiveTeam, "AI 가 턴을 넘겼다");

            // 플레이어 턴을 넘기면 적 턴 시작에 재사용 대기가 1 줄지만 아직 남는다
            Assert.IsTrue(arena.Manager.EndTurn(Team.Player).Accepted);
            for (int i = 0; i < 10; i++) arena.Manager.Update();
            ai.TakeTurn(arena.Manager);
            for (int i = 0; i < 10; i++) arena.Manager.Update();
            Assert.AreEqual(Fixed.FromInt(1000 - 50 - 10), arena.Unit(arena.B).Hp, "재사용 대기 중이면 내려 찍기: 40 − 30");
        }
    }
}
