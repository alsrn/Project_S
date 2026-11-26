using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Visibility
{
    /// <summary>
    /// 진영별 관측 장부를 만드는 한 곳 (설계서 6장). 발견 기록의 소유 로직이기도 하다.
    /// 시야·LOS 를 넣을 때는 여기의 제거 규칙만 고친다.
    /// </summary>
    internal static class VisibilitySystem
    {
        public static ObservedState Observe(BattleState original, Team viewer)
        {
            var observed = original.Clone();

            // 6.2: 플레이어가 발견하지 않은 숨김 요소(덫)는 존재째로 지운다 — 맵 오브젝트 기록과 격자 위치 모두.
            // 발견 기록은 플레이어 기준이다. 덫은 플레이어 유닛에게만 발동하므로 적 진영의 관측 장부에는 그대로 둔다.
            if (viewer == Team.Player)
            {
                foreach (var hidden in observed.MapObjects.All
                             .Where(o => o.IsHidden && !observed.Discovery.IsDiscovered(o.Id)).Select(o => o.Id).ToList())
                {
                    observed.Grid.RemoveMapObject(hidden);
                    observed.MapObjects.Remove(hidden);
                }

                // 6.3: 발견하지 않은 적 패시브는 패시브 목록과 그 패시브의 상태 칸째로 지운다.
                // 예상 계산·미리보기·카드 표시에서 그 패시브가 발동하지 않는다 (사례 G).
                foreach (var enemy in observed.Units.All.Where(u => u.Team == Team.Enemy))
                foreach (var passiveId in enemy.PassiveIds.Where(p => !IsDiscovered(observed, enemy, p)).ToList())
                {
                    enemy.MutablePassiveIds.Remove(passiveId);
                    string prefix = PassiveBehavior.SlotKey(passiveId, "");
                    foreach (var key in enemy.PassiveSlots.Keys.Where(k => k.StartsWith(prefix)).ToList())
                        enemy.MutablePassiveSlots.Remove(key);
                }
            }

            // 6.3 [잠정 · 디자인 확인]: 적 진영은 플레이어의 카드 영역을 제외한 전장 전체를 본다. 카드 영역은 지금 플레이어 카드뿐이다.
            if (viewer == Team.Enemy) observed.Cards.ClearAll();

            return new ObservedState(viewer, observed);
        }

        public static PassiveDiscoveryKey KeyOf(UnitRecord unit, string passiveId) =>
            new PassiveDiscoveryKey(unit.DefinitionId, passiveId);

        private static bool IsDiscovered(BattleState state, UnitRecord unit, string passiveId) =>
            state.Discovery.IsDiscovered(KeyOf(unit, passiveId));

        // ---------------- 문 1 ----------------

        /// <summary>
        /// 적 패시브가 발동했다 (6.3 발견 조건 = 첫 발동). 반응 지점에서 장부를 바꿨거나, 수치 계산에서 0 이 아닌 수정값을 냈을 때
        /// PassiveRunner·StatCalculator 쪽에서 부른다. 발견 기록은 플레이어 기준이라 적 유닛의 패시브만 적는다.
        /// </summary>
        public static void DiscoverPassive(RuleContext ctx, UnitId unit, string passiveId)
        {
            if (!ctx.State.Units.TryGet(unit, out var record) || record.Team != Team.Enemy) return;
            var key = KeyOf(record, passiveId);
            if (!ctx.State.Discovery.IsDiscovered(key)) ctx.Emit(new PassiveDiscovered(key));
        }

        // ---------------- 문 2 ----------------

        internal static bool WritePassiveDiscovered(BattleState state, PassiveDiscovered change, out string mismatch)
        {
            state.Discovery.Add(change.Key);
            mismatch = null;
            return true;
        }
    }
}
