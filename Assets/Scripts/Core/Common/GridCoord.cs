using System;
using System.Collections.Generic;

namespace ProjectS.Core
{
    /// <summary>
    /// 내부 격자 좌표 (0부터). 1타일 = Unity 월드 1유닛 (설계서 1.1).
    /// 기획 표기(1부터)와의 변환은 FromDesign / ToDesign 한 곳에서만 한다.
    /// ToString() 은 기획자가 바로 대조할 수 있게 기획 표기 "(x,y)" 를 출력한다.
    /// </summary>
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        public readonly int X;
        public readonly int Y;

        public GridCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        public static GridCoord FromDesign(int designX, int designY) => new GridCoord(designX - 1, designY - 1);

        public void ToDesign(out int designX, out int designY)
        {
            designX = X + 1;
            designY = Y + 1;
        }

        public int ManhattanDistance(GridCoord other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);

        /// <summary>상하좌우 인접 좌표. 맵 범위는 확인하지 않는다.</summary>
        public IEnumerable<GridCoord> Neighbors4()
        {
            yield return new GridCoord(X, Y - 1);
            yield return new GridCoord(X + 1, Y);
            yield return new GridCoord(X, Y + 1);
            yield return new GridCoord(X - 1, Y);
        }

        public bool Equals(GridCoord other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridCoord other && Equals(other);
        public override int GetHashCode() => (X * 397) ^ Y;
        public static bool operator ==(GridCoord a, GridCoord b) => a.Equals(b);
        public static bool operator !=(GridCoord a, GridCoord b) => !a.Equals(b);

        public override string ToString() => $"({X + 1},{Y + 1})";
    }
}
