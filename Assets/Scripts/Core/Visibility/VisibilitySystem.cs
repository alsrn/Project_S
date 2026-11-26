using System.Linq;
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
            }

            // 6.3 [잠정 · 디자인 확인]: 적 진영은 플레이어의 카드 영역을 제외한 전장 전체를 본다. 카드 영역은 지금 플레이어 카드뿐이다.
            if (viewer == Team.Enemy) observed.Cards.ClearAll();

            // TODO(설계서 6.3, 부록 A-10): 발견되지 않은 적 패시브를 제거한다.

            return new ObservedState(viewer, observed);
        }
    }
}
