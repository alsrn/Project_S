namespace ProjectS.Core
{
    /// <summary>
    /// 실행 맥락이 주는 무작위 (설계서 5.4). 규칙·패시브 코드는 이것만 쓴다.
    /// UnityEngine.Random, new System.Random() 을 직접 쓰지 않는다.
    /// </summary>
    public interface IRandomSource
    {
        /// <summary>확률 판정. chance 는 Fixed.One = 100%.</summary>
        bool Roll(Fixed chance);

        /// <summary>0 이상 maxExclusive 미만의 정수 (덱 섞기 등). maxExclusive 가 1 이하면 0.</summary>
        int Range(int maxExclusive);
    }

    /// <summary>
    /// 실제 사본 계산용. 시드가 같으면 결과가 같다 (테스트·디버그 재현).
    /// xorshift64* — 플랫폼과 런타임에 관계없이 같은 수열을 낸다.
    /// </summary>
    public sealed class SeededRandom : IRandomSource
    {
        private ulong state;

        public SeededRandom(ulong seed)
        {
            state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;
        }

        public bool Roll(Fixed chance)
        {
            if (chance <= Fixed.Zero) return false;
            if (chance >= Fixed.One) return true;
            // 0 ~ 9999 의 균등 정수와 비교 (1/100% 단위)
            long roll = (long)(NextULong() % 10000UL);
            return roll < chance.Raw * 10000 / Fixed.Scale;
        }

        public int Range(int maxExclusive) => maxExclusive <= 1 ? 0 : (int)(NextULong() % (ulong)maxExclusive);

        private ulong NextULong()
        {
            state ^= state >> 12;
            state ^= state << 25;
            state ^= state >> 27;
            return state * 2685821657736338717UL;
        }
    }

    /// <summary>
    /// 예상 계산용 (설계서 5.2). 플레이어가 예상한 대로가 기본값:
    /// 확률 효과는 발동하지 않은 것으로, 확률 100% 효과는 확정으로 계산한다.
    /// </summary>
    public sealed class ProjectionRandom : IRandomSource
    {
        public bool Roll(Fixed chance) => chance >= Fixed.One;

        /// <summary>예상 계산은 순서를 모르는 것으로 본다 — 덱 순서가 걸린 효과(드로우)는 예상에 반영하지 않는다 (5.2).</summary>
        public int Range(int maxExclusive) => 0;
    }
}
