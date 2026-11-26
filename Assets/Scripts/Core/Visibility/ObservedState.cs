using System.Collections.Generic;
using ProjectS.Core.State;

namespace ProjectS.Core.Visibility
{
    /// <summary>
    /// 관측 장부 (설계서 6.1): 한 진영이 아는 것만 남긴 원본의 사본.
    /// 미리보기·후보 표시·최초 Validate·적 AI 는 이 타입(또는 ProjectedState)만 받는다.
    /// 원본 장부 타입을 인자로 받지 못하게 해서, 문서의 문장 대신 타입으로 정보 경계를 지킨다.
    /// 만드는 곳은 VisibilitySystem 하나다.
    /// </summary>
    public sealed class ObservedState
    {
        public Team Viewer { get; }

        /// <summary>관측 장부 자체. 원본이 아니라 사본이므로 읽어도 정보가 새지 않는다.</summary>
        public BattleState State { get; }

        internal ObservedState(Team viewer, BattleState state)
        {
            Viewer = viewer;
            State = state;
        }
    }

    /// <summary>
    /// 예상 장부 (설계서 5장): 관측 장부 위에 아직 원본에 반영되지 않은 행동을 Queue 순서대로 예상 적용한 결과.
    /// 후속 요청의 미리보기·후보 표시·최초 Validate 의 기준이다. 권위 원본이 아니다.
    /// 만드는 곳은 QueueProjection 하나다.
    /// </summary>
    public sealed class ProjectedState
    {
        public Team Viewer { get; }
        public BattleState State { get; }

        /// <summary>
        /// 예상 적용 중에 쓰러진 유닛(관측 장부에서는 살아 있음)과 쓰러지기 직전 위치.
        /// 예상 장부에서는 점유가 해제되어 위치가 없으므로, 카드 공격 대상 예외의 사거리 판정이 이 위치를 쓴다.
        /// </summary>
        public IReadOnlyDictionary<UnitId, GridCoord> ExpectedDefeats { get; }

        internal ProjectedState(Team viewer, BattleState state, IReadOnlyDictionary<UnitId, GridCoord> expectedDefeats = null)
        {
            Viewer = viewer;
            State = state;
            ExpectedDefeats = expectedDefeats ?? new Dictionary<UnitId, GridCoord>();
        }
    }
}
