using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 테스트용 전장: 아군 2 · 적 2, 플레이어 SP 10.
    /// 적 패시브는 기본으로 발견된 상태로 시작한다 (6.3) — 숨김을 시험할 때만 enemyPassivesDiscovered: false.
    /// </summary>
    internal sealed class TestBattle
    {
        public BattleState State;
        public UnitId Ally1, Ally2, Enemy1, Enemy2;
        public static ResourceKey PlayerSp => ResourceKey.ForTeam(ResourceKind.Sp, Team.Player);

        public static UnitStats Stats(int hp) => new UnitStats(Fixed.FromInt(hp), Fixed.FromInt(3), Fixed.Zero, 3, 5);

        public static TestBattle Create(int allyHp = 10, int enemyHp = 10, int sp = 10,
            string[] allyPassives = null, string[] enemyPassives = null, bool enemyPassivesDiscovered = true)
        {
            var setup = new BattleSetup(8, 8);
            var b = new TestBattle
            {
                Ally1 = setup.AddUnit("ally", Team.Player, Stats(allyHp), new GridCoord(1, 6), allyPassives),
                Ally2 = setup.AddUnit("ally", Team.Player, Stats(allyHp), new GridCoord(2, 6), allyPassives),
                Enemy1 = setup.AddUnit("enemy", Team.Enemy, Stats(enemyHp), new GridCoord(1, 1), enemyPassives),
                Enemy2 = setup.AddUnit("enemy", Team.Enemy, Stats(enemyHp), new GridCoord(2, 1), enemyPassives),
            };
            setup.SetResource(PlayerSp, sp);
            setup.SetTurn(Team.Player, 1);
            if (enemyPassivesDiscovered && enemyPassives != null)
                foreach (var passive in enemyPassives) setup.MarkDiscovered(new PassiveDiscoveryKey("enemy", passive));
            b.State = setup.Build();
            return b;
        }

        public static ActionRequest Strike(UnitId actor, UnitId target, int damage, int cost = 0,
            Team team = Team.Player, ActionSource source = ActionSource.Player) =>
            new ActionRequest(new DebugStrikeAction(Fixed.FromInt(damage), cost),
                new ActionArgs(source, team, actor, new[] { TargetRef.ForUnit(target) }));

        public ActionManager Manager(IActionPresenter presenter = null, PassiveCatalog passives = null, IBattleLog log = null) =>
            new ActionManager(State, new SeededRandom(7), passives, presenter, log);

        public UnitRecord Unit(UnitId id) => State.Units.Get(id);
    }

    internal sealed class RecordingLog : IBattleLog
    {
        public readonly List<string> Infos = new List<string>();
        public readonly List<string> Warnings = new List<string>();
        public readonly List<string> Errors = new List<string>();

        public void Info(string message) => Infos.Add(message);
        public void Warning(string message) => Warnings.Add(message);
        public void Error(string message) => Errors.Add(message);
    }

    /// <summary>테스트가 직접 필수 연출 경계를 열어 주는 연출 대역.</summary>
    internal sealed class ManualPresenter : IActionPresenter
    {
        private sealed class Playback : IPlayback
        {
            public bool Done;
            public bool BoundaryReached => Done;
        }

        private readonly List<Playback> playbacks = new List<Playback>();
        public readonly List<ResultBundle> Bundles = new List<ResultBundle>();

        public int Started => playbacks.Count;

        public IPlayback Play(ActionInstance action, ResultBundle bundle)
        {
            Bundles.Add(bundle);
            var p = new Playback();
            playbacks.Add(p);
            return p;
        }

        public void FinishAll()
        {
            foreach (var p in playbacks) p.Done = true;
        }
    }

    internal sealed class ThrowingPresenter : IActionPresenter
    {
        public IPlayback Play(ActionInstance action, ResultBundle bundle) => throw new InvalidOperationException("연출 실패 시험");
    }

    /// <summary>판단 결과를 테스트가 정하는 시험 행동. 실행하면 대상에게 피해 1 (Card) 또는 목적지로 이동 (Move).</summary>
    internal sealed class GateAction : ActionDefinition
    {
        private readonly ActionCategory category;
        public bool Allow = true;
        public bool InterruptOnExecute;
        public bool ThrowOnExecute;

        public GateAction(ActionCategory category)
        {
            this.category = category;
        }

        public override string Name => category == ActionCategory.Move ? "시험 이동" : "시험 행동";
        public override ActionCategory Category => category;

        public override Judgement Judge(JudgeContext context, ActionArgs args) =>
            Allow ? Judgement.Ok : Judgement.Fail("시험: 실행 불가");

        public override void Execute(RuleContext ctx, ActionArgs args)
        {
            if (ThrowOnExecute) throw new InvalidOperationException("사본 계산 예외 시험");

            if (category == ActionCategory.Move && args.Targets.Count > 0 && args.Targets[0].Kind == TargetKind.Tile)
                GridSystem.MoveUnit(ctx, args.Actor, args.Targets[0].Coord);
            else if (args.Targets.Count > 0 && args.Targets[0].Kind == TargetKind.Unit)
                UnitState.ApplyDamage(ctx, args.Targets[0].Unit, Fixed.One, new DamageInfo(args.Actor));

            if (InterruptOnExecute) ctx.Interrupt("시험: 덫에 걸려 중단");
        }

        public static ActionRequest Request(GateAction action, UnitId actor, TargetRef target,
            Team team = Team.Player, ActionSource source = ActionSource.Player) =>
            new ActionRequest(action, new ActionArgs(source, team, actor, new[] { target }));
    }

    /// <summary>가시: 피해를 받은 후 공격자에게 피해 (설계서 13.7 의 설명용 예시).</summary>
    internal sealed class ThornsPassive : PassiveBehavior
    {
        private readonly Fixed damage;
        public ThornsPassive(string id, int damage)
        {
            Id = id;
            this.damage = Fixed.FromInt(damage);
        }

        public override string Id { get; }

        public override void AfterDamageTaken(RuleContext ctx, UnitId owner, DamageEvent e)
        {
            if (e.Target != owner || !e.Attacker.IsValid) return;
            UnitState.ApplyDamage(ctx, e.Attacker, damage, new DamageInfo(owner));
        }
    }

    /// <summary>반응 지점 호출 횟수를 센다. 테스트 계측용이라 예외적으로 필드를 둔다.</summary>
    internal sealed class CountingPassive : PassiveBehavior
    {
        public int DamageDealtCalls;
        public int DamageTakenCalls;
        public int DefeatedCalls;
        public readonly List<string> Calls = new List<string>();
        public override string Id => "counting";

        public override void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent e)
        {
            DamageDealtCalls++;
            Calls.Add($"피해를 준 후:{owner}");
        }

        public override void AfterDamageTaken(RuleContext ctx, UnitId owner, DamageEvent e)
        {
            DamageTakenCalls++;
            Calls.Add($"피해를 받은 후:{owner}");
        }

        public override void OnDefeated(RuleContext ctx, UnitId owner, UnitId defeated, UnitId cause)
        {
            if (owner != defeated) return;
            DefeatedCalls++;
            Calls.Add($"사망:{owner}");
        }
    }

    internal sealed class ModifierPassive : PassiveBehavior
    {
        private readonly Fixed multiply;
        private readonly Fixed add;

        public ModifierPassive(string id, Fixed multiply, Fixed add)
        {
            Id = id;
            this.multiply = multiply;
            this.add = add;
        }

        public override string Id { get; }

        public override void ModifyStat(BattleState state, UnitId owner, StatQuery query, StatModifiers mods)
        {
            if (query.Kind != StatKind.Damage || query.Subject != owner) return;
            if (multiply != Fixed.One) mods.Multiply(multiply);
            if (add != Fixed.Zero) mods.Add(add);
        }
    }

    /// <summary>
    /// 장부 객체 그래프 비교. 필드를 리플렉션으로 따라가므로, 장부에 새 필드를 추가하고 Clone() 을 고치지 않으면 여기서 잡힌다.
    /// </summary>
    internal static class DeepGraph
    {
        private sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public new bool Equals(object x, object y) => ReferenceEquals(x, y);
            public int GetHashCode(object obj) => RuntimeHelpers.GetHashCode(obj);
        }

        /// <summary>값은 모두 같고, 참조 타입 객체는 하나도 공유하지 않는다.</summary>
        public static void AssertIndependentCopy(object original, object copy) =>
            Walk(original, copy, "state", true, new HashSet<object>(new ReferenceComparer()));

        public static void AssertSameValues(object a, object b) =>
            Walk(a, b, "state", false, new HashSet<object>(new ReferenceComparer()));

        private static void Walk(object a, object b, string path, bool requireDistinct, HashSet<object> visited)
        {
            if (a == null || b == null)
            {
                Assert.AreEqual(a == null, b == null, $"{path}: 한쪽만 null");
                return;
            }

            var type = a.GetType();
            Assert.AreEqual(type, b.GetType(), $"{path}: 타입이 다릅니다");

            if (type.IsPrimitive || type.IsEnum || a is string)
            {
                Assert.AreEqual(a, b, $"{path}: 값이 다릅니다");
                return;
            }

            if (!type.IsValueType)
            {
                if (requireDistinct)
                    Assert.IsFalse(ReferenceEquals(a, b), $"{path}: 원본과 사본이 같은 {type.Name} 객체를 공유합니다");
                if (!visited.Add(a)) return;
            }

            // 배열 타입은 원소 타입의 어셈블리를 돌려주므로 따로 제외한다
            bool ours = !type.IsArray && type.Assembly == typeof(BattleState).Assembly;
            if (!ours && a is IEnumerable enumerableA)
            {
                var listA = enumerableA.Cast<object>().ToList();
                var listB = ((IEnumerable)b).Cast<object>().ToList();
                Assert.AreEqual(listA.Count, listB.Count, $"{path}: 원소 수가 다릅니다");
                for (int i = 0; i < listA.Count; i++) Walk(listA[i], listB[i], $"{path}[{i}]", requireDistinct, visited);
                return;
            }

            if (!ours && !type.IsValueType)
                Assert.Fail($"{path}: 장부 안에 알 수 없는 참조 타입 {type.FullName} 이 있습니다");

            for (var t = type; t != null && t != typeof(object) && t != typeof(ValueType); t = t.BaseType)
            foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                Walk(field.GetValue(a), field.GetValue(b), $"{path}.{field.Name}", requireDistinct, visited);
        }
    }
}
