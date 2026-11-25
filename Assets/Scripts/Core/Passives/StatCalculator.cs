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
    /// TODO: 상태이상의 수정값 수집 (상태이상 기능 단계).
    /// </summary>
    public static class StatCalculator
    {
        public static Fixed Calculate(BattleState state, PassiveCatalog passives, Team actingTeam, StatQuery query,
            Fixed baseValue)
        {
            var mods = new StatModifiers();
            if (passives != null && !passives.IsEmpty)
            {
                var holders = new[] { query.Subject, query.Other }.Where(id => id.IsValid);
                foreach (var unit in PassiveRunner.InReactionOrder(state, actingTeam, holders))
                foreach (var passiveId in unit.PassiveIds)
                    if (passives.TryGet(passiveId, out var passive))
                        passive.ModifyStat(state, unit.Id, query, mods);
            }

            return mods.ApplyTo(baseValue);
        }
    }
}
