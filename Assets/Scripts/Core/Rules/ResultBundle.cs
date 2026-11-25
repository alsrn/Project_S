using System.Collections.Generic;

namespace ProjectS.Core.Rules
{
    public enum ActionOutcome
    {
        /// <summary>예정한 논리 효과 완료</summary>
        Completed,
        /// <summary>실행 중 중단. 이미 적용된 효과는 유지한다 (설계서 10.1)</summary>
        Interrupted,
    }

    /// <summary>
    /// 결과 묶음 (설계서 2.4): 사본 계산 중 일어난 상태 변화(순서대로), 행동 결과, 이 결과로 취소될 Queue 행동.
    /// 실제 실행에서는 연출 재생의 입력이 되고 필수 연출 경계에서 원본에 반영된다. 예상 계산에서는 버린다.
    /// </summary>
    public sealed class ResultBundle
    {
        private readonly List<StateChange> changes = new List<StateChange>();
        private readonly List<ActionId> cancellations = new List<ActionId>();

        public IReadOnlyList<StateChange> Changes => changes;
        public ActionOutcome Outcome { get; private set; } = ActionOutcome.Completed;
        public string OutcomeReason { get; private set; }

        /// <summary>원본 반영 시점에 함께 취소할 Queue 행동 (설계서 10.2, 10.3)</summary>
        public IReadOnlyList<ActionId> Cancellations => cancellations;

        internal void Add(StateChange change) => changes.Add(change);

        internal void Interrupt(string reason)
        {
            Outcome = ActionOutcome.Interrupted;
            OutcomeReason = reason;
        }

        internal void AddCancellation(ActionId id)
        {
            if (!cancellations.Contains(id)) cancellations.Add(id);
        }
    }
}
