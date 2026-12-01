using System;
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
    ///                  SetPassiveSlot (패시브 상태 칸, 12.2), SetStatus / RemoveStatus (상태이상).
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

        /// <summary>
        /// 회복. 기본 회복량에 수치 계산 단계(12.4 '회복', 주체 = 회복시키는 쪽, 대상 = 받는 쪽)를 거친 뒤 최대 HP 까지만 채운다.
        /// 쓰러진 유닛은 회복하지 않는다. 실제로 회복한 양을 돌려준다. 회복 반응 지점은 아직 없다 (12.3).
        /// </summary>
        public static Fixed Heal(RuleContext ctx, UnitId target, Fixed amount, UnitId healer)
        {
            if (!ctx.State.Units.TryGet(target, out var unit) || unit.IsDefeated) return Fixed.Zero;
            var final = Passives.StatCalculator.Calculate(ctx.State, ctx.Passives, ctx.ActingTeam,
                new Passives.StatQuery(Passives.StatKind.Heal, healer.IsValid ? healer : target, target), amount, ctx.PassiveUsed);
            var applied = Fixed.Min(final, unit.BaseStats.MaxHp - unit.Hp);
            if (applied <= Fixed.Zero) return Fixed.Zero;
            ctx.Emit(new UnitHpChanged(target, applied));
            return applied;
        }

        /// <summary>사망 확정 → 점유 해제 → 사망 반응 지점. 원인 행동이 파급 효과를 직접 알 필요가 없다 (설계서 11.1).</summary>
        internal static void Defeat(RuleContext ctx, UnitId unit, UnitId cause)
        {
            ctx.Emit(new UnitDefeatedChanged(unit, false, true));
            GridSystem.RemoveUnit(ctx, unit);
            PassiveRunner.OnDefeated(ctx, unit, cause);
        }

        /// <summary>
        /// 패시브 상태 칸을 바꾼다 (12.2, 설계서 12.1 '자기 패시브 상태 칸 변경'). value 가 null 이면 칸을 지운다.
        /// 같은 값이면 아무것도 적지 않는다. 칸 이름은 PassiveBehavior.SlotKey 로 만든다 (관측 장부가 패시브별로 지울 수 있게).
        /// </summary>
        public static void SetPassiveSlot(RuleContext ctx, UnitId unit, string key, PassiveValue? value)
        {
            if (!ctx.State.Units.TryGet(unit, out var u)) return;
            PassiveValue? before = u.PassiveSlots.TryGetValue(key, out var v) ? v : (PassiveValue?)null;
            if (Nullable.Equals(before, value)) return;
            ctx.Emit(new PassiveSlotChanged(unit, key, before, value));
        }

        /// <summary>(StatusId, Source) 칸의 상태이상을 이 값으로 둔다 — 없으면 붙이고, 있으면 바꾼다. 같은 값이면 적지 않는다.</summary>
        public static void SetStatus(RuleContext ctx, UnitId unit, StatusRecord status)
        {
            if (!ctx.State.Units.TryGet(unit, out var u) || u.IsDefeated) return;
            var before = FindStatus(u, status.StatusId, status.Source);
            if (Nullable.Equals(before, status)) return;
            ctx.Emit(new UnitStatusChanged(unit, status.StatusId, status.Source, before, status));
        }

        public static void RemoveStatus(RuleContext ctx, UnitId unit, string statusId, UnitId source)
        {
            if (!ctx.State.Units.TryGet(unit, out var u)) return;
            var before = FindStatus(u, statusId, source);
            if (before == null) return;
            ctx.Emit(new UnitStatusChanged(unit, statusId, source, before, null));
        }

        public static StatusRecord? FindStatus(UnitRecord unit, string statusId, UnitId source)
        {
            foreach (var s in unit.Statuses)
                if (s.SameSlot(statusId, source)) return s;
            return null;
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

        internal static bool WritePassiveSlot(BattleState state, PassiveSlotChanged change, out string mismatch)
        {
            if (!state.Units.TryGet(change.Unit, out var unit))
            {
                mismatch = "유닛이 장부에 없습니다";
                return false;
            }

            PassiveValue? current = unit.PassiveSlots.TryGetValue(change.Key, out var v) ? v : (PassiveValue?)null;
            if (!Nullable.Equals(current, change.Before))
            {
                mismatch = $"이전 값 불일치 (장부 {current?.ToString() ?? "없음"}, 기록 {change.Before?.ToString() ?? "없음"})";
                return false;
            }

            if (change.After.HasValue) unit.MutablePassiveSlots[change.Key] = change.After.Value;
            else unit.MutablePassiveSlots.Remove(change.Key);
            mismatch = null;
            return true;
        }

        internal static bool WriteStatus(BattleState state, UnitStatusChanged change, out string mismatch)
        {
            if (!state.Units.TryGet(change.Unit, out var unit))
            {
                mismatch = "유닛이 장부에 없습니다";
                return false;
            }

            var list = unit.MutableStatuses;
            int index = list.FindIndex(s => s.SameSlot(change.StatusId, change.Source));
            StatusRecord? current = index >= 0 ? list[index] : (StatusRecord?)null;
            if (!Nullable.Equals(current, change.Before))
            {
                mismatch = $"이전 값 불일치 (장부 {current?.ToString() ?? "없음"}, 기록 {change.Before?.ToString() ?? "없음"})";
                return false;
            }

            if (change.After.HasValue)
            {
                if (index >= 0) list[index] = change.After.Value;
                else list.Add(change.After.Value);
            }
            else list.RemoveAt(index);

            mismatch = null;
            return true;
        }
    }
}
