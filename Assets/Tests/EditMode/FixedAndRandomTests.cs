using NUnit.Framework;

namespace ProjectS.Core.Tests
{
    /// <summary>고정소수점과 실행 맥락 무작위 (설계서 5.2, 5.4, 12.4).</summary>
    public sealed class FixedAndRandomTests
    {
        [Test]
        public void Fixed_AddingTenthThreeTimes_IsExactlyThreeTenths()
        {
            var tenth = Fixed.FromRaw(10);
            Assert.AreEqual(Fixed.FromRaw(30), tenth + tenth + tenth);
        }

        [Test]
        public void Fixed_MultiplyAndFloor()
        {
            Assert.AreEqual(Fixed.FromInt(12), Fixed.FromInt(10) * Fixed.FromPercent(120));
            Assert.AreEqual(15, Fixed.FromRaw(1590).FloorToLong(), "표기는 소수점 이하 버림");
            Assert.AreEqual(-1, Fixed.FromRaw(-50).FloorToLong());
            Assert.AreEqual("15.90", Fixed.FromRaw(1590).ToString());
        }

        [Test]
        public void ProjectionRandom_AssumesExpectedOutcome()
        {
            var projection = new ProjectionRandom();
            Assert.IsFalse(projection.Roll(Fixed.FromPercent(99)), "확률 효과는 미발동으로");
            Assert.IsTrue(projection.Roll(Fixed.FromPercent(100)), "확률 100% 는 확정으로");
        }

        [Test]
        public void SeededRandom_SameSeedSameSequence()
        {
            var a = new SeededRandom(42);
            var b = new SeededRandom(42);
            for (int i = 0; i < 100; i++)
                Assert.AreEqual(a.Roll(Fixed.FromPercent(50)), b.Roll(Fixed.FromPercent(50)));
        }
    }
}
