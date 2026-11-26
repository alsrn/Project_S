using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.State;

namespace ProjectS.Core.Diagnostics
{
    /// <summary>
    /// "사본을 수정해도 원본은 그대로" 확인 (설계서 부록 A-1). 디버그 패널과 테스트가 같이 쓴다.
    /// 장부에 하위 기록이나 필드를 추가하면 MutateEveryRecord 에도 그 기록을 고치는 줄을 추가한다.
    /// </summary>
    public static class CopyIsolationCheck
    {
        public readonly struct Report
        {
            public readonly bool OriginalUnchanged;
            public readonly bool CopyChanged;
            public readonly string OriginalBefore;
            public readonly string OriginalAfter;
            public readonly string CopyAfter;

            public Report(string originalBefore, string originalAfter, string copyAfter)
            {
                OriginalBefore = originalBefore;
                OriginalAfter = originalAfter;
                CopyAfter = copyAfter;
                OriginalUnchanged = originalBefore == originalAfter;
                CopyChanged = copyAfter != originalBefore;
            }

            public bool Passed => OriginalUnchanged && CopyChanged;
        }

        public static Report Run(BattleState original)
        {
            string before = StateDump.Describe(original);
            var copy = original.Clone();
            MutateEveryRecord(copy);
            return new Report(before, StateDump.Describe(original), StateDump.Describe(copy));
        }

        /// <summary>장부의 모든 하위 기록을 하나 이상 고친다. 사본에만 쓴다.</summary>
        internal static void MutateEveryRecord(BattleState copy)
        {
            // 격자: 첫 유닛을 격자 밖으로
            var firstOnGrid = copy.Units.All.FirstOrDefault(u => copy.Grid.IsOnGrid(u.Id));
            if (firstOnGrid != null) copy.Grid.RemoveUnit(firstOnGrid.Id);
            if (copy.Grid.Width > 0) copy.Grid.SetTile(new GridCoord(0, 0), new TileRecord(false));

            // 유닛: HP·쓰러짐·상태이상·패시브 칸
            foreach (var u in copy.Units.All)
            {
                u.Hp -= Fixed.One;
                u.IsDefeated = !u.IsDefeated;
                u.MutableStatuses.Add(new StatusRecord("diagnostic", u.Id, 1));
                u.MutablePassiveSlots["diagnostic"] = PassiveValue.OfFlag(true);
                u.MutablePassiveIds.Add("diagnostic");
            }

            // 맵 오브젝트
            foreach (var o in copy.MapObjects.All)
            {
                o.Hp -= Fixed.One;
                o.IsDestroyed = !o.IsDestroyed;
                o.IsTriggered = !o.IsTriggered;
            }

            // 자원
            foreach (var pair in copy.Resources.All.ToList())
                copy.Resources.Set(pair.Key, new ResourceAmount(pair.Value.Current + 7, pair.Value.Reserved + 1));
            copy.Resources.Set(ResourceKey.ForTeam(ResourceKind.Sp, Team.Neutral), new ResourceAmount(1, 0));

            // 카드 영역
            copy.Cards.Add(new CardRecord(copy.Cards.IssueId(), "diagnostic", UnitId.None), CardZone.Hand);
            foreach (var zone in new List<CardZone> { CardZone.Deck, CardZone.Reserved, CardZone.Discard })
                copy.Cards.MutableZone(zone).Reverse();

            // 턴·집계·발견
            copy.Turn.TurnNumber += 1;
            copy.Turn.ActiveTeam = copy.Turn.ActiveTeam == Team.Player ? Team.Enemy : Team.Player;
            copy.Tally.Set(new TallyKey(Team.Player, "diagnostic"), 99);
            copy.Discovery.Add(new MapObjectId(999));
            copy.Discovery.Add(new PassiveDiscoveryKey("diagnostic", "diagnostic"));
        }
    }
}
