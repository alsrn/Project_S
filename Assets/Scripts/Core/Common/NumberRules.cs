using System;

namespace ProjectS.Core
{
    public enum RoundingMode
    {
        /// <summary>버림: 더 작은 쪽 (2.9 → 2, −1.5 → −2)</summary>
        Floor,
        /// <summary>올림: 더 큰 쪽 (2.1 → 3)</summary>
        Ceiling,
        /// <summary>0 쪽으로 자름 (2.9 → 2, −1.5 → −1)</summary>
        TowardZero,
        /// <summary>반올림, .5 는 0 에서 먼 쪽 (2.5 → 3)</summary>
        HalfAwayFromZero,
    }

    /// <summary>
    /// 소수점 수치를 정수로 바꾸는 규칙 설정 (설계서 12.4, CLAUDE.md 「v3 반영 전 변경」).
    /// 반올림 방식을 코드에 박지 않고 이 값으로 받는다. 불변이며 생성자로 전달한다.
    /// </summary>
    public sealed class NumberRules
    {
        /// <summary>현재 기본값: 표기·정수 자원 모두 버림.</summary>
        public static readonly NumberRules Default = new NumberRules(RoundingMode.Floor, RoundingMode.Floor);

        /// <summary>화면 표기 (4.4, 12.4). 표시 창구가 쓴다.</summary>
        public RoundingMode Display { get; }

        /// <summary>정수 자원(카드 비용·이동 예산 등)이 소수점 수정을 받았을 때.</summary>
        public RoundingMode ResourceAmount { get; }

        public NumberRules(RoundingMode display, RoundingMode resourceAmount)
        {
            Display = display;
            ResourceAmount = resourceAmount;
        }

        public long ToDisplay(Fixed value) => value.ToLong(Display);

        /// <summary>
        /// 정수 자원량으로 바꾼다. 이 변환은 이 함수 하나에만 있다 (D5).
        /// 하한은 0 이다 — 음수 비용은 쓰지 않고, 되돌려 주는 효과는 '자원 회복'으로 따로 둔다.
        /// </summary>
        public int ToResourceAmount(Fixed value)
        {
            long amount = value.ToLong(ResourceAmount);
            return amount <= 0 ? 0 : (int)Math.Min(amount, int.MaxValue);
        }
    }
}
