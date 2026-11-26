using ProjectS.Core.Passives;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 피해 계산식 (CLAUDE.md 「v3 반영 전 변경」). 카드 표시(최종 피해량)와 실제 실행이 이 함수들을 같이 쓴다 (5.4, D5).
    /// - 계수 피해: 공격력 × 카드 계수 → 수치 계산 단계(12.4) → − 대상 방어력, 최소 0.
    /// - 고정 피해: 고정값 → 수치 계산 단계(12.4) → − 대상 방어력, 최소 0.
    /// 대상이 없으면(None) 대상 쪽 수정값과 방어력을 빼고 계산한다 — 대상을 고르기 전의 카드 표시용이자, 벽(방어력 0 [임시값])의 피해.
    /// </summary>
    public static class DamageFormula
    {
        public static Fixed Card(BattleState state, PassiveCatalog passives, Team actingTeam, UnitId attacker, UnitId target,
            Fixed coefficient)
        {
            if (!state.Units.TryGet(attacker, out var a)) return Fixed.Zero;

            var raw = a.BaseStats.Attack * coefficient;
            var modified = StatCalculator.Calculate(state, passives, actingTeam,
                new StatQuery(StatKind.Damage, attacker, target), raw);
            return Fixed.Max(Fixed.Zero, modified - Defense(state, target));
        }

        /// <summary>공격자가 없어도 된다(공용 카드) — 그때는 공격자 쪽 수정값이 없다.</summary>
        public static Fixed FixedAmount(BattleState state, PassiveCatalog passives, Team actingTeam, UnitId attacker,
            UnitId target, Fixed amount)
        {
            var modified = StatCalculator.Calculate(state, passives, actingTeam,
                new StatQuery(StatKind.Damage, attacker, target), amount);
            return Fixed.Max(Fixed.Zero, modified - Defense(state, target));
        }

        private static Fixed Defense(BattleState state, UnitId target) =>
            target.IsValid && state.Units.TryGet(target, out var t) ? t.BaseStats.Defense : Fixed.Zero;
    }
}
