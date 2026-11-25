using System;

namespace ProjectS.Core
{
    /// <summary>
    /// 전투 수치용 고정소수점 (설계서 12.4). 내부 단위는 1/100 이다 (Raw 150 = 1.50).
    /// float 은 0.1 을 세 번 더해도 0.3 이 되지 않는 오차가 쌓여 HP 가 아주 작은 값으로 남는 버그를 만든다.
    /// 곱셈 결과의 1/100 미만은 0 쪽으로 버린다 [구현 재량].
    /// 화면 표기는 소수점 이하 버림 (FloorToLong) [잠정 · 디자인 확인].
    /// </summary>
    public readonly struct Fixed : IEquatable<Fixed>, IComparable<Fixed>
    {
        public const long Scale = 100;

        public readonly long Raw;

        private Fixed(long raw)
        {
            Raw = raw;
        }

        public static Fixed Zero => default;
        public static Fixed One => new Fixed(Scale);

        public static Fixed FromRaw(long raw) => new Fixed(raw);
        public static Fixed FromInt(long value) => new Fixed(checked(value * Scale));

        /// <summary>백분율 표기. FromPercent(120) = 1.20 (×1.2 배율), FromPercent(100) = 1.00 (확률 100%).</summary>
        public static Fixed FromPercent(long percent) => new Fixed(checked(percent * Scale / 100));

        /// <summary>표기용 정수. 소수점 이하 버림 (음수는 더 작은 쪽).</summary>
        public long FloorToLong() => Raw >= 0 ? Raw / Scale : -((-Raw + Scale - 1) / Scale);

        /// <summary>정수로 바꾼다. 어느 방식을 쓸지는 호출하는 쪽이 규칙 설정(NumberRules)에서 받는다.</summary>
        public long ToLong(RoundingMode mode)
        {
            switch (mode)
            {
                case RoundingMode.Floor:
                    return FloorToLong();
                case RoundingMode.Ceiling:
                    return -(-this).FloorToLong();
                case RoundingMode.TowardZero:
                    return Raw / Scale;
                case RoundingMode.HalfAwayFromZero:
                    long half = Scale / 2;
                    return Raw >= 0 ? (Raw + half) / Scale : -((-Raw + half) / Scale);
                default:
                    throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
            }
        }

        public static Fixed Min(Fixed a, Fixed b) => a.Raw <= b.Raw ? a : b;
        public static Fixed Max(Fixed a, Fixed b) => a.Raw >= b.Raw ? a : b;

        public static Fixed operator +(Fixed a, Fixed b) => new Fixed(checked(a.Raw + b.Raw));
        public static Fixed operator -(Fixed a, Fixed b) => new Fixed(checked(a.Raw - b.Raw));
        public static Fixed operator -(Fixed a) => new Fixed(checked(-a.Raw));
        public static Fixed operator *(Fixed a, Fixed b) => new Fixed(checked(a.Raw * b.Raw) / Scale);
        public static Fixed operator *(Fixed a, long b) => new Fixed(checked(a.Raw * b));

        public static bool operator ==(Fixed a, Fixed b) => a.Raw == b.Raw;
        public static bool operator !=(Fixed a, Fixed b) => a.Raw != b.Raw;
        public static bool operator <(Fixed a, Fixed b) => a.Raw < b.Raw;
        public static bool operator >(Fixed a, Fixed b) => a.Raw > b.Raw;
        public static bool operator <=(Fixed a, Fixed b) => a.Raw <= b.Raw;
        public static bool operator >=(Fixed a, Fixed b) => a.Raw >= b.Raw;

        public bool Equals(Fixed other) => Raw == other.Raw;
        public override bool Equals(object obj) => obj is Fixed other && Equals(other);
        public override int GetHashCode() => Raw.GetHashCode();
        public int CompareTo(Fixed other) => Raw.CompareTo(other.Raw);

        public override string ToString()
        {
            long abs = Math.Abs(Raw);
            string sign = Raw < 0 ? "-" : "";
            long frac = abs % Scale;
            return frac == 0 ? $"{sign}{abs / Scale}" : $"{sign}{abs / Scale}.{frac:00}";
        }
    }
}
