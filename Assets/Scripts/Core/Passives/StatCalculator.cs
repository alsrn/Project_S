using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.State;

namespace ProjectS.Core.Passives
{
    /// <summary>수정 가능한 수치 [잠정 · 디자인 확인] (설계서 12.4).</summary>
    public enum StatKind
    {
        Damage,
        Heal,
        CardCost,
        Range,
        MoveBudget,
        /// <summary>공격력. Subject 는 공격자, Other 는 대상 (CLAUDE.md 「v3 반영 전 변경」 피해 계산식).</summary>
        Attack,
        /// <summary>방어력. Subject 는 방어하는 쪽, Other 는 공격자.</summary>
        Defense,
        /// <summary>
        /// 받는 피해 배율 (약점 노출 ×2, 중독 스택 등). Damage 와 같이 Subject 는 공격자, Other 는 대상.
        /// 방어력을 뺀 뒤에 적용한다 (DamageFormula.Card). Damage 는 '주는 피해'로 방어력을 빼기 전이다.
        /// </summary>
        DamageTaken,
    }

    /// <summary>무엇의 최종 수치를 구하는지. Subject 는 공격자·사용자, Other 는 대상 (없을 수 있음).</summary>
    public readonly struct StatQuery
    {
        public readonly StatKind Kind;
        public readonly UnitId Subject;
        public readonly UnitId Other;

        public StatQuery(StatKind kind, UnitId subject, UnitId other)
        {
            Kind = kind;
            Subject = subject;
            Other = other;
        }
    }

    /// <summary>한 번의 계산에서 모은 수정값. 계산이 끝나면 버린다.</summary>
    public sealed class StatModifiers
    {
        private readonly List<Fixed> multipliers = new List<Fixed>();
        private readonly List<Fixed> additions = new List<Fixed>();

        /// <summary>곱하기 수정. ×1.2 는 Multiply(Fixed.FromPercent(120)).</summary>
        public void Multiply(Fixed factor) => multipliers.Add(factor);

        public void Add(Fixed amount) => additions.Add(amount);

        internal int Count => multipliers.Count + additions.Count;

        /// <summary>
        /// 계산 순서 [잠정 · 디자인 확인]: 곱하기 먼저, 그다음 더하기.
        /// 곱하기끼리는 서로 곱한다 (×1.2, ×1.3 → ×1.56). 예: 기본 10, ×1.2, +3 → 15.
        /// </summary>
        internal Fixed ApplyTo(Fixed baseValue)
        {
            var factor = Fixed.One;
            foreach (var m in multipliers) factor *= m;
            var result = baseValue * factor;
            foreach (var a in additions) result += a;
            return result;
        }
    }

    /// <summary>
    /// 최종 수치를 내는 공용 계산 함수 하나 (설계서 12.4). 미리보기와 실제 실행이 같은 함수를 쓴다.
    /// 카드는 기본값만 선언하고, 이 함수가 공격자·대상의 패시브에서 수정값을 모은다.
    /// 패시브를 추가해도 카드 코드를 고치지 않는다.
    /// 모으는 순서: 유닛마다(12.5 순서) 패시브 → 상태이상. 곱하기·더하기는 순서와 무관하므로 결과는 같다.
    /// onPassiveUsed: 0 이 아닌 수정값을 낸 패시브를 알려 준다 — 실제 계산이 적 패시브 발견(6.3)에 쓴다. 표시용 호출은 넘기지 않는다.
    /// </summary>
    public static class StatCalculator
    {
        public static Fixed Calculate(BattleState state, PassiveCatalog passives, Team actingTeam, StatQuery query,
            Fixed baseValue, Action<UnitId, string> onPassiveUsed = null)
        {
            var mods = new StatModifiers();
            List<(UnitId, string)> used = null;
            if (passives != null && !passives.IsEmpty)
            {
                var holders = new[] { query.Subject, query.Other }.Where(id => id.IsValid);
                foreach (var unit in PassiveRunner.InReactionOrder(state, actingTeam, holders))
                {
                    foreach (var passiveId in unit.PassiveIds)
                    {
                        if (!passives.TryGet(passiveId, out var passive)) continue;
                        int before = mods.Count;
                        passive.ModifyStat(state, unit.Id, query, mods);
                        if (mods.Count > before) (used ??= new List<(UnitId, string)>()).Add((unit.Id, passiveId));
                    }

                    foreach (var status in unit.Statuses)
                        if (passives.TryGetStatus(status.StatusId, out var behavior))
                            behavior.ModifyStat(state, unit.Id, status, query, mods);
                }
            }

            if (used != null && onPassiveUsed != null)
                foreach (var (unit, passiveId) in used) onPassiveUsed(unit, passiveId);
            return mods.ApplyTo(baseValue);
        }
    }
}
