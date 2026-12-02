using System;
using ProjectS.Core.Passives;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 피해 계산식 (CLAUDE.md 「v3 반영 전 변경」). 카드 표시(최종 피해량)와 실제 실행이 이 함수들을 같이 쓴다 (5.4, D5).
    /// - 계수 피해 [임시 — 0.2.x~0.3.x 에 확정]: (최종 공격력 × 카드 계수 × 주는 피해 − 최종 방어력, 최소 0) × 받는 피해.
    ///   공격력·방어력·피해 증감은 모두 StatCalculator 를 거친다 (12.4). 주는 피해는 '피해'(StatKind.Damage),
    ///   받는 피해는 '받는 피해'(StatKind.DamageTaken) 수정값이다 (각각 곱하기 → 더하기). 받는 피해는 방어력을 뺀 뒤에 적용한다
    ///   — 약점 노출: 공격 90, 방어 100 ×0.7 = 70, 받는 피해 ×2 → (90 − 70) × 2 = 40.
    ///   방어 무시(내려 찍기 등)는 방어력만 빼지 않는다 — 공격력·피해 증감은 그대로 받는다.
    /// - 고정 피해: 적힌 값 그대로. 피해 증감도 방어력도 적용하지 않는다.
    /// 대상이 없으면(None) 대상 쪽 수정값과 방어력을 빼고 계산한다 — 대상을 고르기 전의 카드 표시용이자, 벽(방어력 0 [임시값])의 피해.
    /// onPassiveUsed 는 실제 계산이 적 패시브 발견(6.3)에 쓴다 (StatCalculator).
    /// </summary>
    public static class DamageFormula
    {
        public static Fixed Card(BattleState state, PassiveCatalog passives, Team actingTeam, UnitId attacker, UnitId target,
            Fixed coefficient, Action<UnitId, string> onPassiveUsed = null, bool ignoreDefense = false)
        {
            if (!state.Units.TryGet(attacker, out _)) return Fixed.Zero;

            var raw = Attack(state, passives, actingTeam, attacker, target, onPassiveUsed) * coefficient;
            var modified = StatCalculator.Calculate(state, passives, actingTeam,
                new StatQuery(StatKind.Damage, attacker, target), raw, onPassiveUsed);
            var defense = ignoreDefense ? Fixed.Zero : Defense(state, passives, actingTeam, target, attacker, onPassiveUsed);
            var afterDefense = Fixed.Max(Fixed.Zero, modified - defense);
            var taken = StatCalculator.Calculate(state, passives, actingTeam,
                new StatQuery(StatKind.DamageTaken, attacker, target), afterDefense, onPassiveUsed);
            return Fixed.Max(Fixed.Zero, taken);
        }

        /// <summary>고정 피해는 수정을 받지 않는다 (CLAUDE.md 「v3 반영 전 변경」). 공격자가 없어도 된다(공용 카드, 지속 피해).</summary>
        public static Fixed FixedAmount(Fixed amount) => Fixed.Max(Fixed.Zero, amount);

        /// <summary>최종 공격력. 대상(other)이 있으면 대상 쪽 수정값도 모은다.</summary>
        public static Fixed Attack(BattleState state, PassiveCatalog passives, Team actingTeam, UnitId unit, UnitId other,
            Action<UnitId, string> onPassiveUsed = null) =>
            state.Units.TryGet(unit, out var u)
                ? StatCalculator.Calculate(state, passives, actingTeam, new StatQuery(StatKind.Attack, unit, other),
                    u.BaseStats.Attack, onPassiveUsed)
                : Fixed.Zero;

        /// <summary>최종 방어력. 대상이 없으면(벽 등) 0.</summary>
        public static Fixed Defense(BattleState state, PassiveCatalog passives, Team actingTeam, UnitId unit, UnitId attacker,
            Action<UnitId, string> onPassiveUsed = null) =>
            unit.IsValid && state.Units.TryGet(unit, out var u)
                ? StatCalculator.Calculate(state, passives, actingTeam, new StatQuery(StatKind.Defense, unit, attacker),
                    u.BaseStats.Defense, onPassiveUsed)
                : Fixed.Zero;
    }
}
