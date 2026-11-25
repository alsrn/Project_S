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

            // TODO(설계서 6.2): 발견되지 않은 숨김 요소(현재는 덫, [잠정])를 존재째로 제거한다 — 맵 오브젝트 기록과 격자 점유 모두.
            // TODO(설계서 6.3): 발견되지 않은 적 패시브를 제거한다.
            // TODO(설계서 6.3): 적 진영의 관측 장부에서는 플레이어의 카드 영역을 제외한다 [잠정 · 디자인 확인].
            // TODO(설계서 6.2): 발견 기록의 문 1(덫 발동 처리가 발견을 확정)·문 2 를 덫 기능 단계에서 추가한다.

            return new ObservedState(viewer, observed);
        }
    }
}
