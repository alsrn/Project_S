using NUnit.Framework;
using ProjectS.Core.Diagnostics;
using ProjectS.Core.State;

namespace ProjectS.Core.Tests
{
    /// <summary>단일 장부와 깊은 복사 (설계서 2.2, 부록 A-1). 필수 테스트: 사본을 고쳐도 원본 불변.</summary>
    public sealed class CopyIsolationTests
    {
        private static BattleState RichState()
        {
            var setup = new BattleSetup(6, 5);
            var ally = setup.AddUnit("ally", Team.Player, TestBattle.Stats(10), new GridCoord(0, 4), new[] { "p1", "p2" });
            setup.AddUnit("ally-reserve", Team.Player, TestBattle.Stats(8));
            setup.AddUnit("enemy", Team.Enemy, TestBattle.Stats(12), new GridCoord(5, 0));
            setup.AddMapObject("wall", Fixed.FromInt(5), new GridCoord(2, 2));
            var trap = setup.AddMapObject("trap", Fixed.FromInt(1), new GridCoord(3, 3), isHidden: true);
            setup.SetTile(new GridCoord(4, 4), new TileRecord(false));
            setup.SetResource(TestBattle.PlayerSp, 10);
            setup.SetResource(ResourceKey.ForUnit(ResourceKind.MoveCount, ally), 1);
            setup.AddCard("card-a", ally, CardZone.Deck);
            setup.AddCard("card-b", ally, CardZone.Hand);
            setup.AddCard("card-c", UnitId.None, CardZone.Discard);
            setup.SetTurn(Team.Player, 3);
            setup.MarkDiscovered(trap);
            setup.MarkDiscovered(new PassiveDiscoveryKey("enemy", "thorns"));
            var state = setup.Build();

            // 초기화 API 가 없는 칸은 내부 쓰기로 채운다 (테스트 전용)
            state.Units.Get(ally).MutableStatuses.Add(new StatusRecord("poison", ally, 2, stacks: 3));
            state.Units.Get(ally).MutablePassiveSlots["stack"] = PassiveValue.OfNumber(Fixed.FromInt(2));
            state.Tally.Set(new TallyKey(Team.Player, "cardsUsed"), 1);
            return state;
        }

        [Test]
        public void Clone_HasSameValues_AndSharesNoObjects()
        {
            var original = RichState();
            DeepGraph.AssertIndependentCopy(original, original.Clone());
        }

        [Test]
        public void MutatingEveryRecordOfCopy_LeavesOriginalUnchanged()
        {
            var report = CopyIsolationCheck.Run(RichState());

            Assert.IsTrue(report.OriginalUnchanged, $"원본이 바뀌었습니다\n{report.OriginalBefore}\n→\n{report.OriginalAfter}");
            Assert.IsTrue(report.CopyChanged, "사본 수정이 적용되지 않았습니다");
        }

        [Test]
        public void CloneOfClone_IsAlsoIndependent()
        {
            var first = RichState().Clone();
            var second = first.Clone();
            CopyIsolationCheck.MutateEveryRecord(second);
            Assert.AreNotEqual(StateDump.Describe(first), StateDump.Describe(second));
            DeepGraph.AssertIndependentCopy(first, first.Clone());
        }
    }
}
