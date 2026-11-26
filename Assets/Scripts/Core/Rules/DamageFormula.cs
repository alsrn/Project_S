using ProjectS.Core.Passives;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 피해 계산식 (CLAUDE.md 「v3 반영 전 변경」): 공격력 × 카드 계수 → 수치 계산 단계(12.4) → − 대상 방어력, 최소 0.
    /// 카드 표시(최종 피해량)와 실제 실행이 이 함수 하나를 같이 쓴다 (5.4, D5).
    /// </summary>
    public static class DamageFormula
    {
        /// <param name="target">없으면(None) 대상 쪽 수정값과 방어력을 빼고 계산한다 — 대상을 고르기 전의 카드 표시용.</param>
        public static Fixed Card(BattleState state, PassiveCatalog passives, Team actingTeam, UnitId attacker, UnitId target,
            Fixed coefficient)
        {
            if (!state.Units.TryGet(attacker, out var a)) return Fixed.Zero;

            var raw = a.BaseStats.Attack * coefficient;
            var modified = StatCalculator.Calculate(state, passives, actingTeam,
                new StatQuery(StatKind.Damage, attacker, target), raw);

            var defense = target.IsValid && state.Units.TryGet(target, out var t) ? t.BaseStats.Defense : Fixed.Zero;
            return Fixed.Max(Fixed.Zero, modified - defense);
        }
    }
}
