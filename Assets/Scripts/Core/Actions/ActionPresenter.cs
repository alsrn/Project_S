using ProjectS.Core.Rules;

namespace ProjectS.Core.Actions
{
    /// <summary>재생 하나의 진행 상태. 필수 연출 경계에 닿으면 BoundaryReached 가 true 가 된다.</summary>
    public interface IPlayback
    {
        bool BoundaryReached { get; }
    }

    /// <summary>
    /// 연출 계층과의 연결 지점 (설계서 4.3). 결과 묶음을 재생하고 필수 연출 경계를 보고한다.
    /// 장부를 바꾸거나 규칙을 판정하지 않는다.
    /// 연출 계층이 없거나 재생이 실패해도 경계는 반드시 도달한다 — ActionManager 가 보장한다.
    /// 먼지·잔광 같은 비차단 연출은 경계 이후에도 계속될 수 있다.
    /// </summary>
    public interface IActionPresenter
    {
        IPlayback Play(ActionInstance action, ResultBundle bundle);
    }

    /// <summary>연출 없이 돌릴 때: 경계에 즉시 도달한다. 논리 전투는 이것만으로 끝까지 진행된다.</summary>
    public sealed class ImmediatePresenter : IActionPresenter
    {
        private sealed class Reached : IPlayback
        {
            public bool BoundaryReached => true;
        }

        private readonly Reached reached = new Reached();

        public IPlayback Play(ActionInstance action, ResultBundle bundle) => reached;
    }
}
