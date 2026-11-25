using System.Collections.Generic;

namespace ProjectS.Core.Actions
{
    public enum ActionStatus
    {
        /// <summary>Commit 완료(비용 예약), Queue 에서 차례를 기다림</summary>
        Queued,
        /// <summary>사본 계산이 끝났고 연출 재생 중. 원본에는 아직 반영되지 않았다</summary>
        Playing,
        Completed,
        /// <summary>실행 중 중단. 일부 효과는 반영됨</summary>
        Interrupted,
        /// <summary>Revalidate 실패로 실행 전에 종료</summary>
        Failed,
        /// <summary>다른 행동의 결과로 취소됨 (같은 Actor 연쇄 취소 등)</summary>
        Cancelled,
        /// <summary>스테이지 강제 종료로 중지</summary>
        Aborted,
    }

    /// <summary>
    /// Validate 를 통과해 확정된 개별 행동 (설계서 4.1). Queue 에 등록되는 실행 단위다.
    /// 인자·경로·예약 비용은 Commit 에서 고정되고 바뀌지 않는다. 상태는 ActionManager 만 바꾼다.
    /// </summary>
    public sealed class ActionInstance
    {
        public ActionId Id { get; }
        public ActionDefinition Definition { get; }
        public ActionArgs Args { get; }
        public IReadOnlyList<CostEntry> ReservedCosts { get; }

        public ActionStatus Status { get; internal set; } = ActionStatus.Queued;

        /// <summary>실패·중단·취소 사유</summary>
        public string Reason { get; internal set; }

        public bool IsFinished => Status != ActionStatus.Queued && Status != ActionStatus.Playing;

        internal ActionInstance(ActionId id, ActionDefinition definition, ActionArgs args, IReadOnlyList<CostEntry> reservedCosts)
        {
            Id = id;
            Definition = definition;
            Args = args;
            ReservedCosts = reservedCosts;
        }

        public override string ToString() => $"{Definition.Name}#{Id}({Args.Actor})";
    }
}
