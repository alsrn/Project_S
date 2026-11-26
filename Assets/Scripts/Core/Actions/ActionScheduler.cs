using System.Collections.Generic;
using System.Linq;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// Queue 의 원본 (설계서 3.2, 4.3). 실행 순서를 정하고, 재생 중인 행동 하나를 기억한다.
    /// Queue 는 직렬로 실행한다. 다음 행동은 앞 행동의 원본 반영이 끝난 뒤에 꺼낸다.
    /// 상태 전이와 비용 처리는 ActionManager 가 한다.
    /// 재생 묶음(7.3)이면 재생 중인 행동이 여럿이다 — 묶음 구성은 ActionManager 가 한다.
    /// 턴 종료 요청은 Queue 뒤의 종료 표식(턴 종료 시스템 행동)으로 들어온다 (4.5).
    /// </summary>
    public sealed class ActionScheduler
    {
        private readonly List<ActionInstance> queue = new List<ActionInstance>();
        private int lastIssuedId;

        private List<ActionInstance> playing = new List<ActionInstance>();

        /// <summary>사본 계산이 끝나고 연출 재생 중인 행동 (재생 묶음이면 첫 행동). 원본 반영 전이다.</summary>
        public ActionInstance Playing => playing.Count > 0 ? playing[0] : null;

        /// <summary>재생 중인 행동 전부. 재생 묶음(7.3)이 아니면 하나다.</summary>
        public IReadOnlyList<ActionInstance> PlayingGroup => playing;

        public IReadOnlyList<ActionInstance> Queued => queue;

        public bool IsIdle => playing.Count == 0 && queue.Count == 0;

        /// <summary>
        /// 입력 승인 정책(4.5)이 보는 조건: 플레이어 유닛 중 하나라도 이동 연출 재생 중인지.
        /// '재생 중' = 이동의 사본 계산이 끝나고 원본에 반영되기 전.
        /// </summary>
        public bool IsPlayerMovePlaying =>
            playing.Any(a => a.Args.Team == Team.Player && a.Definition.Category == ActionCategory.Move);

        /// <summary>아직 원본에 반영되지 않은 행동. 재생 중인 행동이 먼저, 그다음 Queue 순서 (5.1).</summary>
        internal IEnumerable<ActionInstance> Unapplied
        {
            get
            {
                foreach (var action in playing) yield return action;
                foreach (var action in queue) yield return action;
            }
        }

        internal ActionId IssueId() => new ActionId(++lastIssuedId);

        internal void Enqueue(ActionInstance action) => queue.Add(action);

        internal ActionInstance TakeNext()
        {
            if (playing.Count > 0 || queue.Count == 0) return null;
            var next = queue[0];
            queue.RemoveAt(0);
            return next;
        }

        internal void SetPlaying(List<ActionInstance> actions) => playing = actions;

        internal void ClearPlaying() => playing = new List<ActionInstance>();

        /// <summary>꺼냈지만 실행하지 않은 행동을 원래 순서대로 Queue 앞에 되돌린다 (재생 묶음의 같은 Actor 취소용).</summary>
        internal void RequeueFront(List<ActionInstance> actions) => queue.InsertRange(0, actions);

        /// <summary>
        /// 같은 Actor 취소 규칙의 대상 고르기 (설계서 10.2). 이 규칙은 이 함수 하나에만 있다 (D5).
        /// 같은 Actor 인지는 Instance 에 고정된 행동 주체 ID 로 판단한다 — UI 선택 상태가 아니다.
        /// </summary>
        internal List<ActionInstance> FindSameActorFollowUps(UnitId actor) =>
            actor.IsValid ? queue.Where(a => a.Args.Actor == actor).ToList() : new List<ActionInstance>();

        internal ActionInstance Remove(ActionId id)
        {
            int index = queue.FindIndex(a => a.Id == id);
            if (index < 0) return null;
            var action = queue[index];
            queue.RemoveAt(index);
            return action;
        }

        internal List<ActionInstance> DrainAll()
        {
            var all = Unapplied.ToList();
            queue.Clear();
            playing = new List<ActionInstance>();
            return all;
        }
    }
}
