using ProjectS.Core.Passives;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>피해의 출처. 공격자가 없을 수 있다 (덫, 독 등).</summary>
    public readonly struct DamageInfo
    {
        public readonly UnitId Attacker;

        public DamageInfo(UnitId attacker)
        {
            Attacker = attacker;
        }
    }

    /// <summary>
    /// 유닛 기록의 소유 로직.
    /// 문 1 (규칙 경유): ApplyDamage → (피해를 준 후) → HP 0 이면 Defeat → 점유 해제 → (사망), 아니면 (피해를 받은 후).
    /// 문 2 (결과 반영): Write* — 변화를 적기만 한다.
    /// </summary>
    public static class UnitState
    {
        /// <summary>
        /// 이 HP 가 사망인지. 사망 판정 규칙은 이 함수 하나에만 있다 (D5).
        /// 설계서 12.4 '알려진 위험'(표기 0 인데 실제 0.3 으로 생존)의 대응이 정해지면 여기만 고친다.
        /// </summary>
        public static bool IsLethal(Fixed hp) => hp <= Fixed.Zero;

        // ---------------- 문 1 ----------------

        /// <summary>
        /// 최종 피해량을 적용한다 (최종 수치 계산은 호출 전에 StatCalculator 로 끝낸다).
        /// HP 보다 큰 피해는 남은 HP 만큼만 적는다. 실제로 적용된 피해량을 돌려준다.
        /// </summary>
        public static Fixed ApplyDamage(RuleContext ctx, UnitId target, Fixed amount, DamageInfo info)
        {
            if (amount <= Fixed.Zero) return Fixed.Zero;
            if (!ctx.State.Units.TryGet(target, out var unit) || unit.IsDefeated) return Fixed.Zero;

            var applied = Fixed.Min(amount, unit.Hp);
            ctx.Emit(new UnitHpChanged(target, -applied));

            // 피해와 사망의 순서 (CLAUDE.md 「v3 반영 전 변경」, 12.3):
            // 공격자의 '피해를 준 후'가 먼저(12.5 행동한 쪽 먼저). 그 피해로 죽으면 피해자의 '피해를 받은 후'는 건너뛰고
            // '사망'만 발동한다. 살아남으면 '피해를 받은 후'가 발동한다 — 공격에 딸린 상태이상은 그 뒤에 적용한다.
            // 사망 여부는 공격자 반응까지 끝난 시점의 HP 로 본다 (그 사이 다른 효과가 HP 를 바꿀 수 있다).
            var damage = new DamageEvent(info.Attacker, target, applied);
            PassiveRunner.AfterDamageDealt(ctx, damage);

            if (!unit.IsDefeated && IsLethal(unit.Hp)) Defeat(ctx, target, info.Attacker);
            else if (!unit.IsDefeated) PassiveRunner.AfterDamageTaken(ctx, damage);
            return applied;
        }

        /// <summary>사망 확정 → 점유 해제 → 사망 반응 지점. 원인 행동이 파급 효과를 직접 알 필요가 없다 (설계서 11.1).</summary>
        internal static void Defeat(RuleContext ctx, UnitId unit, UnitId cause)
        {
            ctx.Emit(new UnitDefeatedChanged(unit, false, true));
            GridSystem.RemoveUnit(ctx, unit);
            PassiveRunner.OnDefeated(ctx, unit, cause);
        }

        // ---------------- 문 2 ----------------

        internal static bool WriteHp(BattleState state, UnitHpChanged change, out string mismatch)
        {
            if (!state.Units.TryGet(change.Unit, out var unit))
            {
                mismatch = "유닛이 장부에 없습니다";
                return false;
            }

            unit.Hp += change.Delta;
            mismatch = null;
            return true;
        }

        internal static bool WriteDefeated(BattleState state, UnitDefeatedChanged change, out string mismatch)
        {
            if (!state.Units.TryGet(change.Unit, out var unit))
            {
                mismatch = "유닛이 장부에 없습니다";
                return false;
            }

            if (unit.IsDefeated != change.Before)
            {
                mismatch = $"이전 값 불일치 (장부 {unit.IsDefeated}, 기록 {change.Before})";
                return false;
            }

            unit.IsDefeated = change.After;
            mismatch = null;
            return true;
        }
    }
}
