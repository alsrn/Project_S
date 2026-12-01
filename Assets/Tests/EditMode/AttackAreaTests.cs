using NUnit.Framework;
using ProjectS.Core.Rules;

namespace ProjectS.Core.Tests
{
    /// <summary>공격 범위 모양 (CLAUDE.md 「v3 반영 전 변경」): 홀수는 가운데, 짝수는 오른쪽 아래가 한 칸 넓다.</summary>
    public sealed class AttackAreaTests
    {
        private static int CountArea(GridCoord center, int size)
        {
            int count = 0;
            for (int y = -5; y <= 5; y++)
            for (int x = -5; x <= 5; x++)
                if (TargetEvaluator.IsInAttackArea(center, size, new GridCoord(center.X + x, center.Y + y)))
                    count++;
            return count;
        }

        [Test]
        public void OddSize_Centered()
        {
            var c = new GridCoord(10, 10);
            Assert.AreEqual(9, CountArea(c, 3));
            Assert.IsTrue(TargetEvaluator.IsInAttackArea(c, 3, new GridCoord(9, 9)));
            Assert.IsTrue(TargetEvaluator.IsInAttackArea(c, 3, new GridCoord(11, 11)));
            Assert.IsFalse(TargetEvaluator.IsInAttackArea(c, 3, new GridCoord(12, 10)));
        }

        [Test]
        public void EvenSize_ExtendsRightAndDown_CharacterAtNumpad10()
        {
            var c = new GridCoord(10, 10);
            Assert.AreEqual(16, CountArea(c, 4));
            // 왼쪽·위로 1칸, 오른쪽·아래(기획 y 증가)로 2칸
            Assert.IsTrue(TargetEvaluator.IsInAttackArea(c, 4, new GridCoord(9, 9)));
            Assert.IsTrue(TargetEvaluator.IsInAttackArea(c, 4, new GridCoord(12, 12)));
            Assert.IsFalse(TargetEvaluator.IsInAttackArea(c, 4, new GridCoord(8, 10)));
            Assert.IsFalse(TargetEvaluator.IsInAttackArea(c, 4, new GridCoord(10, 8)));
            Assert.IsFalse(TargetEvaluator.IsInAttackArea(c, 4, new GridCoord(13, 10)));
        }

        [Test]
        public void SizeOne_OnlySelf()
        {
            var c = new GridCoord(3, 3);
            Assert.AreEqual(1, CountArea(c, 1));
            Assert.AreEqual(4, CountArea(c, 2), "2×2: 자기 칸 + 오른쪽·아래·오른쪽 아래");
        }
    }
}
