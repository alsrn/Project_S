using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Actions
{
    public readonly struct SubmitResult
    {
        public readonly bool Accepted;
        public readonly ActionId Id;
        public readonly string Reason;

        private SubmitResult(bool accepted, ActionId id, string reason)
        {
            Accepted = accepted;
            Id = id;
            Reason = reason;
        }

        internal static SubmitResult Accept(ActionId id) => new SubmitResult(true, id, null);
        internal static SubmitResult Reject(string reason) => new SubmitResult(false, ActionId.None, reason);

        public override string ToString() => Accepted ? $"승인 {Id}" : $"거부: {Reason}";
    }

    /// <summary>알림: 행동 하나가 끝났다 (원본 반영 완료, 또는 실행 전 실패). 확정된 사실만 담는다.</summary>
    public sealed class ActionFinishedNotice
    {
        public ActionInstance Action { get; }

        /// <summary>원본에 반영된 변화 (이전 값·변화량·대상 ID). 실행 전 실패면 비어 있다.</summary>
        public IReadOnlyList<StateChange> AppliedChanges { get; }

        /// <summary>이 결과로 함께 취소된 Queue 행동</summary>
        public IReadOnlyList<ActionInstance> Cancelled { get; }

        internal ActionFinishedNotice(ActionInstance action, IReadOnlyList<StateChange> appliedChanges,
            IReadOnlyList<ActionInstance> cancelled)
        {
            Action = action;
            AppliedChanges = appliedChanges;
            Cancelled = cancelled;
        }
    }

    public sealed class RequestRejectedNotice
    {
        public ActionRequest Request { get; }
        public string Reason { get; }

        internal RequestRejectedNotice(ActionRequest request, string reason)
        {
            Request = request;
            Reason = reason;
        }
    }

    /// <summary>
    /// 행동 처리의 공통 창구 (설계서 3.2, 4.2). 각 단계를 조율할 뿐 피해·경로 같은 개별 계산은 하지 않는다.
    ///
    /// Submit: 입력 승인 정책 → 최초 Validate(예상 장부) → Commit(비용 예약) → Queue 등록.
    /// Update: 다음 행동 Revalidate(원본) → 원본의 사본에서 끝까지 계산 → 연출 재생 →
    ///         필수 연출 경계에서 원본 반영(문 2) → Queue 취소 반영 → 알림 발행. 이 넷은 같은 시점이다 (4.3).
    ///
    /// 원본 장부를 밖으로 내주지 않는다. 화면은 Observe / Project 로 사본을 받는다.
    /// </summary>
    public sealed class ActionManager
    {
        private readonly BattleState original;
        private readonly ActionScheduler scheduler = new ActionScheduler();
        private readonly IRandomSource random;
        private readonly PassiveCatalog passives;
        private readonly IActionPresenter presenter;
        private readonly IBattleLog log;
        private readonly BattleRules rules;
        private readonly StageRules stage;

        /// <summary>재생 중인 행동(재생 묶음이면 여럿)과 그 결과 묶음·연출. 원본 반영 전이다.</summary>
        private List<PlayingEntry> playing;

        /// <summary>
        /// 알림 (설계서 11.4). UI 갱신·기록 전용이다. 구독자가 없어도, 구독자가 예외를 던져도 전투 결과는 같다.
        /// 규칙이나 반응 효과를 이 알림으로 구현하지 않는다.
        /// </summary>
        public event Action<ActionFinishedNotice> ActionFinished;

        public event Action<RequestRejectedNotice> RequestRejected;

        public ActionScheduler Scheduler => scheduler;

        /// <summary>이 전투의 패시브 카탈로그. 표시 창구·행동 정의가 같은 카탈로그로 계산하도록 내준다.</summary>
        public PassiveCatalog Passives => passives;

        public BattleRules Rules => rules;
        public bool IsShutdown { get; private set; }

        /// <summary>
        /// 스테이지 판정 결과 (1.2). 원본 반영 때마다 StageRuleEvaluator 로 판정하고, 정해지면 전투를 종료한다.
        /// 판정은 상태 변화·Queue 취소·알림과 같은 필수 연출 경계에서 한다 (4.3). 스테이지 규칙 없이 만든 전투는 판정하지 않는다.
        /// </summary>
        public StageOutcome Outcome { get; private set; } = StageOutcome.Undecided;

        /// <summary>
        /// 지금까지 발견한 숨김 요소 전부 (6.2 발견 기록 두 층). 전투 시작 때 BattleSetup.MarkDiscovered 로 받은 이전 시도의 발견 +
        /// 이번 전투에서 원본에 반영된 발견. 전투가 끝나면 저장 계층이 이것을 저장한다.
        /// </summary>
        public IEnumerable<MapObjectId> DiscoveredMapObjects => original.Discovery.All.ToList();

        /// <summary>지금까지 발견한 적 패시브 전부 (6.3). 덫과 같이 저장 계층이 저장하고, 다음 시도에 BattleSetup.MarkDiscovered 로 넘긴다.</summary>
        public IEnumerable<PassiveDiscoveryKey> DiscoveredPassives => original.Discovery.Passives.ToList();

        /// <summary>
        /// 디버그 전용 Queue 정지. 켜 두면 Queue 의 다음 행동은 ReleaseNext() 한 번에 하나씩만 실행 차례에 들어간다.
        /// 규칙이 아니라 진행 속도 조절일 뿐이다 — 승인·최초 Validate·예약·Revalidate·반영 순서와 결과는 그대로다.
        /// 이미 재생 중인 행동은 정지와 상관없이 경계에서 반영된다. 끄면 쌓인 Queue 가 평소처럼 이어서 실행된다.
        /// </summary>
        public bool HoldQueue { get; set; }

        private int releasedSteps;

        /// <summary>Queue 정지 중에 다음 행동 하나를 실행 차례로 보낸다. Revalidate 실패도 그 행동의 차례로 친다.</summary>
        public void ReleaseNext()
        {
            if (HoldQueue && scheduler.Queued.Count > releasedSteps) releasedSteps++;
        }

        /// <summary>플레이테스트용: 이동 연출 중이라 거부한 플레이어 이동 요청 수 (4.5 재검토 근거).</summary>
        public int RejectedMovesWhilePlaying { get; private set; }

        public ActionManager(BattleState original, IRandomSource random, PassiveCatalog passives = null,
            IActionPresenter presenter = null, IBattleLog log = null, BattleRules rules = null, StageRules stage = null)
        {
            this.rules = rules ?? BattleRules.Default;
            this.stage = stage;
            this.original = original ?? throw new ArgumentNullException(nameof(original));
            this.random = random ?? throw new ArgumentNullException(nameof(random));
            this.passives = passives ?? PassiveCatalog.Empty;
            this.presenter = presenter ?? new ImmediatePresenter();
            this.log = log ?? new NullBattleLog();
        }

        /// <summary>그 진영의 관측 장부. UI 수치는 여기서 직접 읽지 않고 표시 창구(Display.BattleDisplay)를 거친다 (4.4).</summary>
        public ObservedState Observe(Team viewer) => VisibilitySystem.Observe(original, viewer);

        /// <summary>그 진영의 예상 장부. 미리보기·후보 표시·적 AI 판단용.</summary>
        public ProjectedState Project(Team viewer) =>
            QueueProjection.Build(VisibilitySystem.Observe(original, viewer), scheduler.Unapplied, passives, log);

        // ---------------- 요청 → Commit ----------------

        public SubmitResult Submit(ActionRequest request)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (IsShutdown) return Reject(request, "전투가 종료되었습니다");

            // 입력 승인 정책 [잠정] (4.5): 플레이어의 요청에만 적용한다. 적 AI 요청에는 적용하지 않는다.
            if (request.Args.Source == ActionSource.Player && request.Definition.Category == ActionCategory.Move &&
                scheduler.IsPlayerMovePlaying)
            {
                RejectedMovesWhilePlaying++;
                log.Info($"[입력 승인] 이동 연출 중 이동 요청 거부 (누적 {RejectedMovesWhilePlaying}회)");
                return Reject(request, "아군이 이동하는 동안에는 새 이동을 할 수 없습니다");
            }

            // 최초 Validate: 예상 장부 기준 (5장)
            var projected = Project(request.Args.Team);
            var judgement = ActionValidator.Validate(projected, request);
            if (!judgement.IsOk) return Reject(request, judgement.Reason);

            // Commit: 비용 예약 (9.1). 하나라도 모자라면 앞서 예약한 것을 풀고 거부한다.
            var costs = request.Definition.GetCosts(projected.State, request.Args) ?? Array.Empty<CostEntry>();
            var reserved = new List<CostEntry>();
            foreach (var cost in costs)
            {
                if (Reserve(cost))
                {
                    reserved.Add(cost);
                    continue;
                }

                foreach (var r in reserved) Release(r);
                return Reject(request, cost.IsCard
                    ? $"카드 {cost.Card} 가 패에 없습니다"
                    : $"{cost.Key.Kind} 가 부족합니다 (필요 {cost.Amount}, 사용 가능 {ResourceSystem.Available(original, cost.Key)})");
            }

            var instance = new ActionInstance(scheduler.IssueId(), request.Definition, request.Args, reserved.AsReadOnly());
            scheduler.Enqueue(instance);
            log.Info($"[Commit] {instance} 예약 [{string.Join(", ", reserved)}] (Queue {scheduler.Queued.Count})");
            return SubmitResult.Accept(instance.Id);
        }

        // ---------------- 턴 ----------------

        /// <summary>
        /// 턴 종료 요청 (설계서 4.5, 7.2). Queue 뒤에 '턴 종료' → '상대 턴 시작' 시스템 행동을 차례로 넣는다 —
        /// 앞선 행동이 모두 끝난 뒤 처리되는 종료 표식이다. 예상 장부에서는 곧바로 상대 턴이 되므로,
        /// 그 뒤 이 진영의 요청은 최초 Validate 에서 거부된다 (턴 잠금).
        /// </summary>
        public SubmitResult EndTurn(Team team)
        {
            var end = Submit(TurnActions.EndRequest(team, rules));
            if (!end.Accepted) return end;
            var start = Submit(TurnActions.StartRequest(TurnManager.Opponent(team), rules));
            if (!start.Accepted) log.Error($"[턴] 턴 시작 요청이 거부되었습니다: {start.Reason}");
            return end;
        }

        // ---------------- 실행 ----------------

        /// <summary>
        /// 파이프라인을 진행한다. 매 프레임 불러도 되고, 연출이 없으면 한 번에 Queue 끝까지 진행된다.
        /// 연속된 적 이동은 재생 묶음 하나로 함께 계산·재생·반영한다 (7.3).
        /// </summary>
        public void Update()
        {
            while (!IsShutdown)
            {
                if (scheduler.Playing != null)
                {
                    if (!IsBoundaryReached()) return;
                    CommitPlaying();
                    continue;
                }

                if (HoldQueue && releasedSteps <= 0) return;
                var next = scheduler.TakeNext();
                if (next == null)
                {
                    releasedSteps = 0;
                    return;
                }

                if (releasedSteps > 0) releasedSteps--;

                var members = new List<ActionInstance> { next };
                if (IsBatchable(next))
                    while (scheduler.Queued.Count > 0 && IsBatchable(scheduler.Queued[0])) members.Add(scheduler.TakeNext());

                StartGroup(members);
            }
        }

        /// <summary>재생 묶음에 들어가는 행동: 적 진영의 이동 [잠정] (7.3).</summary>
        private static bool IsBatchable(ActionInstance action) =>
            action.Args.Team == Team.Enemy && action.Definition.Category == ActionCategory.Move;

        /// <summary>
        /// 행동 하나 또는 재생 묶음 하나를 시작한다.
        /// 묶음: 첫 행동을 실행할 때 원본의 사본(묶음 사본)을 하나 만들고, 묶음 안의 행동을 그 위에서 순서대로 Revalidate·계산한다.
        /// 그래서 두 번째 행동은 첫 번째 행동의 결과가 반영된 상태에서 계산된다. 판정은 여전히 한 행동씩 직렬이다 (7.3).
        /// Revalidate 실패는 재생할 연출이 없으므로 즉시 처리한다 (10.2). 나머지는 함께 재생하고 묶음 전체의 경계에서 한 번에 반영한다.
        /// 묶음 안에서 한 적이 중단되면 같은 Actor 취소 규칙을 그대로 적용하고 나머지는 계속 계산한다.
        /// </summary>
        private void StartGroup(List<ActionInstance> members)
        {
            bool isBatch = members.Count > 1;
            var basis = isBatch ? original.Clone() : original;
            var started = new List<PlayingEntry>();
            var interruptedMovers = new HashSet<UnitId>();
            var failedMovers = new HashSet<UnitId>();
            var deferred = new List<ActionInstance>();

            foreach (var action in members)
            {
                var actor = action.Args.Actor;
                if (actor.IsValid && (interruptedMovers.Contains(actor) || failedMovers.Contains(actor)))
                {
                    // 같은 Actor 의 앞 이동이 실패·중단됨 (10.2): 아직 실행하지 않은 행동이므로 Queue 로 되돌려 같은 규칙으로 취소한다
                    deferred.Add(action);
                    continue;
                }

                var judgement = ActionValidator.Revalidate(basis, action);
                if (!judgement.IsOk)
                {
                    FailBeforeExecution(action, judgement.Reason);
                    if (action.Definition.Category == ActionCategory.Move) failedMovers.Add(actor);
                    continue;
                }

                var ctx = ComputeOnCopy(basis, action);
                if (isBatch) basis = ctx.State;
                if (ctx.Bundle.Outcome == ActionOutcome.Interrupted && action.Definition.Category == ActionCategory.Move)
                    interruptedMovers.Add(actor);

                action.Status = ActionStatus.Playing;
                started.Add(new PlayingEntry(action, ctx.Bundle));
            }

            // 실행 전 실패한 이동의 후속은 즉시 취소, 중단된 이동의 후속은 그 이동의 반영 시점에 취소 (10.2)
            scheduler.RequeueFront(deferred);
            foreach (var action in deferred.Where(a => failedMovers.Contains(a.Args.Actor)))
                Cancel(new[] { action.Id }, $"{action.Args.Actor} 의 이동이 실행 전에 실패해 취소");

            if (started.Count == 0) return;
            scheduler.SetPlaying(started.Select(e => e.Action).ToList());
            playing = started;
            foreach (var entry in started) entry.Playback = StartPlayback(entry.Action, entry.Bundle);
            if (isBatch) log.Info($"[재생 묶음] {string.Join(", ", started.Select(e => e.Action))}");
        }

        /// <summary>
        /// 스테이지 강제 종료 (설계서 10.1, 10.3-5). 재생 중인 행동은 원본에 반영하지 않고,
        /// Queue 전체를 정리한다. 이후 어떤 요청·Update 도 상태를 바꾸지 않는다.
        /// </summary>
        public void Shutdown(string reason)
        {
            if (IsShutdown) return;
            IsShutdown = true;
            foreach (var action in scheduler.DrainAll())
            {
                action.Status = ActionStatus.Aborted;
                action.Reason = reason;
            }

            playing = null;
            log.Info($"[전투 종료] {reason}");
        }

        /// <summary>기준 장부(원본 또는 묶음 사본)의 사본을 만들어 행동을 끝까지 계산한다. 기준 장부는 바뀌지 않는다.</summary>
        private RuleContext ComputeOnCopy(BattleState basis, ActionInstance action)
        {
            var ctx = new RuleContext(basis, RuleMode.Actual, random, passives, log);
            try
            {
                ActionExecution.Run(ctx, action.Definition, action.Args, action.ReservedCosts);
            }
            catch (Exception e)
            {
                log.Error($"[사본 계산 예외] {action}: {e}");
                ctx.Interrupt("사본 계산 중 예외");
            }

            // 실패 유형별 후속 정책 (10.3-2): 이동이 목적지에 못 가면 같은 Actor 의 남은 행동을 취소 대상으로 기록
            AddSameActorCancellations(action, ctx.Bundle);
            return ctx;
        }

        /// <summary>
        /// 필수 연출 경계: 상태 변화, Queue 취소, 알림을 한 번에 처리한다.
        /// 재생 묶음이면 묶음 전체의 경계에서, 묶음의 행동 순서대로 한 번에 반영한다 (7.3).
        /// </summary>
        private void CommitPlaying()
        {
            var entries = playing;
            scheduler.ClearPlaying();
            playing = null;

            var applied = new List<StateChange>();
            foreach (var entry in entries)
            {
                var action = entry.Action;
                var bundle = entry.Bundle;
                ResultApplier.Apply(original, bundle, log);
                applied.AddRange(bundle.Changes);

                // 재생 중에 새로 들어온 같은 Actor 의 행동도 '남은 Queue 행동'이므로 다시 모은다.
                AddSameActorCancellations(action, bundle);
                var cancelled = Cancel(bundle.Cancellations, $"{action} 의 이동이 목적지에 닿지 못해 취소");

                action.Status = bundle.Outcome == ActionOutcome.Completed ? ActionStatus.Completed : ActionStatus.Interrupted;
                action.Reason = bundle.OutcomeReason;
                log.Info($"[반영] {action} {action.Status} — {string.Join(" / ", bundle.Changes)}");
                Publish(new ActionFinishedNotice(action, bundle.Changes, cancelled));
            }

            JudgeStage(applied);
        }

        /// <summary>승패 판정 (1.2, 10.3-4). 결과가 정해지면 남은 Queue 를 정리하고 전투를 끝낸다.</summary>
        private void JudgeStage(IReadOnlyList<StateChange> applied)
        {
            if (stage == null || Outcome.IsDecided) return;
            var outcome = StageRuleEvaluator.Evaluate(original, applied, stage);
            if (!outcome.IsDecided) return;
            Outcome = outcome;
            Shutdown($"스테이지 {(outcome.Result == StageResult.Victory ? "승리" : "패배")}: {outcome.Reason}");
        }

        private sealed class PlayingEntry
        {
            public readonly ActionInstance Action;
            public readonly ResultBundle Bundle;
            public IPlayback Playback;

            public PlayingEntry(ActionInstance action, ResultBundle bundle)
            {
                Action = action;
                Bundle = bundle;
            }
        }

        /// <summary>Revalidate 실패: 미실행 종료. 재생할 연출이 없으므로 취소는 즉시 반영한다 (10.2).</summary>
        private void FailBeforeExecution(ActionInstance action, string reason)
        {
            action.Status = ActionStatus.Failed;
            action.Reason = reason;
            ReleaseReservations(action);
            log.Info($"[Revalidate 실패] {action}: {reason}");

            var cancelled = new List<ActionInstance>();
            if (action.Definition.Category == ActionCategory.Move)
                cancelled = Cancel(scheduler.FindSameActorFollowUps(action.Args.Actor).Select(a => a.Id),
                    $"{action} 의 이동이 실행 전에 실패해 취소");

            Publish(new ActionFinishedNotice(action, Array.Empty<StateChange>(), cancelled));
        }

        private void AddSameActorCancellations(ActionInstance action, ResultBundle bundle)
        {
            if (action.Definition.Category != ActionCategory.Move || bundle.Outcome != ActionOutcome.Interrupted) return;
            foreach (var followUp in scheduler.FindSameActorFollowUps(action.Args.Actor))
                bundle.AddCancellation(followUp.Id);
        }

        private List<ActionInstance> Cancel(IEnumerable<ActionId> ids, string reason)
        {
            var cancelled = new List<ActionInstance>();
            foreach (var id in ids.ToList())
            {
                var action = scheduler.Remove(id);
                if (action == null) continue;
                action.Status = ActionStatus.Cancelled;
                action.Reason = reason;
                ReleaseReservations(action);
                cancelled.Add(action);
                log.Info($"[취소] {action}: {reason}");
            }

            return cancelled;
        }

        /// <summary>
        /// 취소 사유별 반환 정책 (설계서 9.4). Revalidate 실패·같은 Actor 취소 모두
        /// SP 등 공용 자원은 예약 해제, 이동 횟수·예산은 반환 [잠정], 카드는 규칙 설정값의 구역으로 [잠정: 패로 복귀].
        /// </summary>
        private void ReleaseReservations(ActionInstance action)
        {
            foreach (var cost in action.ReservedCosts) Release(cost);
        }

        private bool Reserve(CostEntry cost) =>
            cost.IsCard ? CardSystem.Reserve(original, cost.Card) : ResourceSystem.Reserve(original, cost.Key, cost.Amount);

        private void Release(CostEntry cost)
        {
            if (cost.IsCard) CardSystem.Release(original, cost.Card, rules.CardCancel);
            else ResourceSystem.Release(original, cost.Key, cost.Amount);
        }

        private IPlayback StartPlayback(ActionInstance action, ResultBundle bundle)
        {
            try
            {
                return presenter.Play(action, bundle);
            }
            catch (Exception e)
            {
                log.Error($"[연출 실패] {action}: {e}");
                return null;
            }
        }

        /// <summary>연출이 없거나 실패해도 경계는 반드시 도달한다 (4.3). 재생 묶음은 모든 행동의 경계가 지나야 경계다.</summary>
        private bool IsBoundaryReached()
        {
            if (playing == null) return true;
            foreach (var entry in playing)
            {
                if (entry.Playback == null) continue;
                try
                {
                    if (!entry.Playback.BoundaryReached) return false;
                }
                catch (Exception e)
                {
                    log.Error($"[연출 실패] {entry.Action}: {e}");
                    entry.Playback = null;
                }
            }

            return true;
        }

        private SubmitResult Reject(ActionRequest request, string reason)
        {
            log.Info($"[요청 거부] {request}: {reason}");
            var notice = new RequestRejectedNotice(request, reason);
            SafeInvoke(RequestRejected, notice);
            return SubmitResult.Reject(reason);
        }

        private void Publish(ActionFinishedNotice notice) => SafeInvoke(ActionFinished, notice);

        private void SafeInvoke<T>(Action<T> handlers, T notice)
        {
            if (handlers == null) return;
            foreach (Action<T> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(notice);
                }
                catch (Exception e)
                {
                    log.Error($"[알림 구독자 예외] {e}");
                }
            }
        }
    }
}
