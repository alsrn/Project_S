using System.Collections.Generic;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Passives
{
    /// <summary>
    /// 기획 초안 패시브 세 개 (설계서 14.3.1 '패시브 초안'). 수치는 모두 초안 그대로의 [임시값]이다.
    /// '턴'은 라운드(플레이어 턴 + 적 턴, 턴 수가 느는 단위)로 센다 (CLAUDE.md 「v3 반영 전 변경」).
    /// </summary>
    public static class SamplePassives
    {
        public static IEnumerable<PassiveBehavior> All()
        {
            yield return new FrenzyPassive();
            yield return new IndomitablePassive();
            yield return new AcuteToxinPassive();
        }

        public static PassiveCatalog Catalog() => new PassiveCatalog(All());
    }

    /// <summary>
    /// 광분: 태그(CardTag) 달린 카드를 적에게 쓸 때마다 공격력 +10, 최대 5중첩. 5중첩이면 방어력 +10 추가.
    /// 중첩은 카드의 효과가 끝난 뒤(행동 실행 후)에 쌓이므로, 중첩을 올린 그 카드에는 붙지 않는다.
    /// 자기 진영 턴이 끝날 때 그 턴에 적을 공격하지 않았으면 중첩을 0 으로 돌린다.
    /// '공격' = 태그 카드를 적에게 썼거나, 적에게 피해를 줬다 (피해 기준).
    /// 패시브 상태 칸: stacks (숫자), attacked (이번 턴에 공격했는지). 중첩이 0 이면 칸을 두지 않는다.
    /// </summary>
    public sealed class FrenzyPassive : PassiveBehavior
    {
        public const string PassiveId = "frenzy";
        public const string CardTag = "frenzy";
        public const int MaxStacks = 5;
        public static readonly Fixed AttackPerStack = Fixed.FromInt(10);
        public static readonly Fixed MaxStackDefense = Fixed.FromInt(10);

        public override string Id => PassiveId;

        public static string StacksKey => SlotKey(PassiveId, "stacks");
        public static string AttackedKey => SlotKey(PassiveId, "attacked");

        public static int Stacks(BattleState state, UnitId owner) => (int)NumberSlot(state, owner, StacksKey).FloorToLong();

        public override bool TryGetStackGauge(BattleState state, UnitId owner, out int stacks, out int max)
        {
            stacks = Stacks(state, owner);
            max = MaxStacks;
            return true;
        }

        public override void AfterAction(RuleContext ctx, UnitId owner, ActionEvent action)
        {
            if (action.Actor != owner || !action.HasTag(CardTag) || !action.TargetsEnemyOf(ctx.State, action.Team)) return;

            int stacks = System.Math.Min(MaxStacks, Stacks(ctx.State, owner) + 1);
            UnitState.SetPassiveSlot(ctx, owner, StacksKey, PassiveValue.OfNumber(Fixed.FromInt(stacks)));
            UnitState.SetPassiveSlot(ctx, owner, AttackedKey, PassiveValue.OfFlag(true));
        }

        public override void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent damage)
        {
            if (damage.Attacker != owner || Stacks(ctx.State, owner) == 0) return;
            if (!IsEnemyOf(ctx.State, owner, damage.Target)) return;
            UnitState.SetPassiveSlot(ctx, owner, AttackedKey, PassiveValue.OfFlag(true));
        }

        public override void OnTurnEnd(RuleContext ctx, UnitId owner, Team team, int turnNumber)
        {
            if (!ctx.State.Units.TryGet(owner, out var unit) || unit.Team != team) return;

            if (!FlagSlot(ctx.State, owner, AttackedKey)) UnitState.SetPassiveSlot(ctx, owner, StacksKey, null);
            UnitState.SetPassiveSlot(ctx, owner, AttackedKey, null);
        }

        public override void ModifyStat(BattleState state, UnitId owner, StatQuery query, StatModifiers mods)
        {
            if (query.Subject != owner) return;
            int stacks = Stacks(state, owner);
            if (stacks == 0) return;

            if (query.Kind == StatKind.Attack) mods.Add(AttackPerStack * stacks);
            else if (query.Kind == StatKind.Defense && stacks >= MaxStacks) mods.Add(MaxStackDefense);
        }

        private static bool IsEnemyOf(BattleState state, UnitId owner, UnitId other) =>
            state.Units.TryGet(owner, out var a) && state.Units.TryGet(other, out var b) && a.Team != b.Team;
    }

    /// <summary>
    /// 불굴: 현재 HP 가 최대 HP 의 75% 이하이면 방어력 +5, 잃은 HP 에 비례해 늘어 25% 에서 +30 (그 아래는 +30 유지).
    /// 75% → 25% 구간은 선형이고 내부 값은 소수점까지 유지한다 (12.4). 상태 칸을 쓰지 않는다 — 현재 HP 만 본다.
    /// </summary>
    public sealed class IndomitablePassive : PassiveBehavior
    {
        public const string PassiveId = "indomitable";
        public const int StartPercent = 75;
        public const int FullPercent = 25;
        public static readonly Fixed StartBonus = Fixed.FromInt(5);
        public static readonly Fixed FullBonus = Fixed.FromInt(30);

        public override string Id => PassiveId;

        public override void ModifyStat(BattleState state, UnitId owner, StatQuery query, StatModifiers mods)
        {
            if (query.Kind != StatKind.Defense || query.Subject != owner || !state.Units.TryGet(owner, out var unit)) return;
            var bonus = Bonus(unit.Hp, unit.BaseStats.MaxHp);
            if (bonus > Fixed.Zero) mods.Add(bonus);
        }

        public static Fixed Bonus(Fixed hp, Fixed maxHp)
        {
            if (maxHp <= Fixed.Zero) return Fixed.Zero;
            long hpScaled = hp.Raw * 100;
            if (hpScaled > maxHp.Raw * StartPercent) return Fixed.Zero;
            if (hpScaled <= maxHp.Raw * FullPercent) return FullBonus;

            // 75% 에서 0, 25% 에서 1 이 되는 비율 × (30 − 5)
            long progressed = maxHp.Raw * StartPercent - hpScaled;
            long span = maxHp.Raw * (StartPercent - FullPercent);
            return StartBonus + Fixed.FromRaw((FullBonus - StartBonus).Raw * progressed / span);
        }
    }

    /// <summary>
    /// 급성 중독: 피해(0 초과)를 줄 때 대상 적에게 중독 스택을 하나 붙인다 (출처 = 소유자, 출처별로 따로 센다).
    /// - 스택당 대상이 받는 피해 +3% (피해 증감, 모든 출처의 계수 피해). 최대 5스택.
    /// - 스택은 2턴 유지. 소유자에게 다시 맞으면 2턴으로 갱신되고, 2턴 동안 맞지 않으면 사라진다.
    /// - 5스택이면 '급성 중독 피해'(5턴, 턴당 고정 100)를 붙인다. 5스택 상태에서 맞을 때마다 5턴으로 갱신한다.
    ///   지속 피해는 스택이 사라져도 남는다.
    /// 지속 피해는 공격자 없는 피해다 — 소유자의 '피해를 준 후' 반응(스택 추가 등)을 일으키지 않는다.
    /// </summary>
    public sealed class AcuteToxinPassive : PassiveBehavior
    {
        public const string PassiveId = "acute-poison";
        public const int MaxStacks = 5;
        public const int StackTurns = 2;
        public const int DotTurns = 5;

        public override string Id => PassiveId;

        public override IEnumerable<StatusBehavior> Statuses => new StatusBehavior[] { new StackStatus(), new DotStatus() };

        public override void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent damage)
        {
            if (damage.Attacker != owner || damage.Amount <= Fixed.Zero) return;
            if (!ctx.State.Units.TryGet(owner, out var self) || !ctx.State.Units.TryGet(damage.Target, out var target)) return;
            if (target.IsDefeated || target.Team == self.Team) return;

            var existing = UnitState.FindStatus(target, StackStatus.StatusId, owner);
            int stacks = System.Math.Min(MaxStacks, (existing?.Stacks ?? 0) + 1);
            UnitState.SetStatus(ctx, target.Id, new StatusRecord(StackStatus.StatusId, owner, StackTurns, stacks));
            if (stacks >= MaxStacks)
                UnitState.SetStatus(ctx, target.Id, new StatusRecord(DotStatus.StatusId, owner, DotTurns));
        }

        /// <summary>중독 스택: 받는 피해 ×(1 + 3% × 스택). 라운드가 시작될 때(플레이어 턴 시작) 남은 턴이 준다.</summary>
        public sealed class StackStatus : StatusBehavior
        {
            public const string StatusId = "acute-poison.stack";
            public const int PercentPerStack = 3;

            public override string Id => StatusId;
            public override int MaxStacks => AcuteToxinPassive.MaxStacks;
            public override bool IsDebuff => true;

            public override void ModifyStat(BattleState state, UnitId holder, StatusRecord status, StatQuery query,
                StatModifiers mods)
            {
                if (query.Kind == StatKind.DamageTaken && query.Other == holder && status.Stacks > 0)
                    mods.Multiply(Fixed.FromPercent(100 + PercentPerStack * status.Stacks));
            }

            public override void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber)
            {
                if (team == Team.Player) TickDown(ctx, holder, status);
            }
        }

        /// <summary>급성 중독 피해: 가진 유닛의 진영 턴이 시작될 때마다 고정 피해 100 (방어력·피해 증감 없음), 5번.</summary>
        public sealed class DotStatus : StatusBehavior
        {
            public const string StatusId = "acute-poison.dot";
            public static readonly Fixed DamagePerTurn = Fixed.FromInt(100);

            public override string Id => StatusId;
            public override bool IsDebuff => true;

            public override void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber)
            {
                if (!ctx.State.Units.TryGet(holder, out var unit) || unit.Team != team || unit.IsDefeated) return;

                UnitState.ApplyDamage(ctx, holder, DamageFormula.FixedAmount(DamagePerTurn), new DamageInfo(UnitId.None));
                if (!unit.IsDefeated) TickDown(ctx, holder, status);
            }
        }
    }
}
