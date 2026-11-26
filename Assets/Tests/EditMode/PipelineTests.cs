using System;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core.Actions;
using ProjectS.Core.Diagnostics;
using ProjectS.Core.Rules;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 최소 행동 파이프라인 (설계서 4.2, 4.3, 4.5, 9.4, 10.2, 부록 A-3).
    /// 필수 테스트: 알림 구독자가 없어도 결과 동일.
    /// </summary>
    public sealed class PipelineTests
    {
        [Test]
        public void Strike_RunsToTheEnd_WithoutPresentationLayer()
        {
            var b = TestBattle.Create(enemyHp: 10, sp: 10);
            var manager = b.Manager();
            ActionFinishedNotice notice = null;
            manager.ActionFinished += n => notice = n;

            var result = manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 4, cost: 2));
            Assert.IsTrue(result.Accepted, result.Reason);
            Assert.AreEqual(2, b.State.Resources.Get(TestBattle.PlayerSp).Reserved, "Commit 에서 원본에 예약");

            manager.Update();

            Assert.AreEqual(Fixed.FromInt(6), b.Unit(b.Enemy1).Hp);
            var sp = b.State.Resources.Get(TestBattle.PlayerSp);
            Assert.AreEqual(8, sp.Current, "실행되어 예약분 소모 확정");
            Assert.AreEqual(0, sp.Reserved);
            Assert.IsNotNull(notice);
            Assert.AreEqual(ActionStatus.Completed, notice.Action.Status);
            Assert.IsTrue(manager.Scheduler.IsIdle);
        }

        [Test]
        public void Original_ChangesOnlyAtPresentationBoundary()
        {
            var b = TestBattle.Create(enemyHp: 10);
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter);
            int notices = 0;
            manager.ActionFinished += _ => notices++;

            manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 4, cost: 2));
            manager.Update();

            // 사본 계산은 끝났고 연출 재생 중
            Assert.AreEqual(1, presenter.Started);
            Assert.AreEqual(ActionStatus.Playing, manager.Scheduler.Playing.Status);
            Assert.AreEqual(Fixed.FromInt(10), b.Unit(b.Enemy1).Hp, "경계 전에는 원본이 바뀌지 않는다");
            Assert.AreEqual(Fixed.FromInt(10), manager.Observe(Team.Player).State.Units.Get(b.Enemy1).Hp);
            Assert.AreEqual(Fixed.FromInt(6), manager.Project(Team.Player).State.Units.Get(b.Enemy1).Hp, "예상 장부는 재생 중 행동을 포함");
            Assert.AreEqual(0, notices, "알림도 경계에서");

            manager.Update();
            Assert.AreEqual(Fixed.FromInt(10), b.Unit(b.Enemy1).Hp, "경계에 닿을 때까지 기다린다");

            presenter.FinishAll();
            manager.Update();
            Assert.AreEqual(Fixed.FromInt(6), b.Unit(b.Enemy1).Hp);
            Assert.AreEqual(1, notices);
        }

        [Test]
        public void ValidateFailure_IsRejected_NoCostNoQueue()
        {
            var b = TestBattle.Create(sp: 10);
            var manager = b.Manager();
            string rejected = null;
            manager.RequestRejected += n => rejected = n.Reason;

            var result = manager.Submit(TestBattle.Strike(b.Ally1, b.Ally2, damage: 4, cost: 2));

            Assert.IsFalse(result.Accepted);
            Assert.IsNotNull(rejected, "거부 사유를 알린다");
            Assert.AreEqual(0, b.State.Resources.Get(TestBattle.PlayerSp).Reserved);
            Assert.IsTrue(manager.Scheduler.IsIdle);
        }

        [Test]
        public void InsufficientResource_IsRejected_WithoutPartialReservation()
        {
            var b = TestBattle.Create(sp: 3);
            var manager = b.Manager(new ManualPresenter());

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, 1, cost: 2)).Accepted);
            var second = manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy2, 1, cost: 2));

            Assert.IsFalse(second.Accepted);
            StringAssert.Contains("부족", second.Reason);
            Assert.AreEqual(2, b.State.Resources.Get(TestBattle.PlayerSp).Reserved);
        }

        [Test]
        public void Validate_UsesProjectedLedger_QueuedKillMakesFollowUpInvalid()
        {
            var b = TestBattle.Create(enemyHp: 5);
            var manager = b.Manager(new ManualPresenter());

            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 5)).Accepted);
            Assert.IsTrue(manager.Project(Team.Player).State.Units.Get(b.Enemy1).IsDefeated);
            Assert.IsFalse(b.Unit(b.Enemy1).IsDefeated, "원본은 그대로");

            var followUp = manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 1));
            Assert.IsFalse(followUp.Accepted, "예상 장부에서 이미 쓰러진 대상");
        }

        [Test]
        public void RevalidateFailure_ReleasesReservation_OtherActionsContinue()
        {
            var b = TestBattle.Create(sp: 10);
            var manager = b.Manager();
            var gate = new GateAction(ActionCategory.Card);
            var gated = new ActionRequest(new GateWithCost(gate, 2), new ActionArgs(ActionSource.Player, Team.Player, b.Ally1,
                new[] { TargetRef.ForUnit(b.Enemy1) }));

            Assert.IsTrue(manager.Submit(gated).Accepted);
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, damage: 3, cost: 1)).Accepted);
            gate.Allow = false; // 원본 기준으로는 실행할 수 없게 됐다

            manager.Update();

            var sp = b.State.Resources.Get(TestBattle.PlayerSp);
            Assert.AreEqual(9, sp.Current, "실패한 행동의 SP 는 소모되지 않는다");
            Assert.AreEqual(0, sp.Reserved, "예약 해제");
            Assert.AreEqual(Fixed.FromInt(10), b.Unit(b.Enemy1).Hp);
            Assert.AreEqual(Fixed.FromInt(7), b.Unit(b.Enemy2).Hp, "일반 실패는 같은 Actor 의 다른 행동도 취소하지 않는다");
        }

        [Test]
        public void MoveFailsBeforeExecution_CancelsOnlySameActorFollowUps()
        {
            var b = TestBattle.Create(sp: 10);
            var manager = b.Manager();
            var move = new GateAction(ActionCategory.Move);

            // Queue: [A 이동] → [B 행동] → [A 행동] → [A 행동]
            Assert.IsTrue(manager.Submit(GateAction.Request(move, b.Ally1, TargetRef.ForTile(new GridCoord(1, 5)))).Accepted);
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 1, cost: 1)).Accepted);
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 1, cost: 1)).Accepted);
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, damage: 1, cost: 1)).Accepted);
            var queued = manager.Scheduler.Queued.ToList();
            move.Allow = false;

            manager.Update();

            Assert.AreEqual(ActionStatus.Failed, queued[0].Status);
            Assert.AreEqual(ActionStatus.Completed, queued[1].Status, "다른 Actor 의 행동은 유지");
            Assert.AreEqual(ActionStatus.Cancelled, queued[2].Status);
            Assert.AreEqual(ActionStatus.Cancelled, queued[3].Status);
            var sp = b.State.Resources.Get(TestBattle.PlayerSp);
            Assert.AreEqual(9, sp.Current);
            Assert.AreEqual(0, sp.Reserved, "취소된 행동의 예약 해제 (9.4)");
        }

        [Test]
        public void MoveInterruptedDuringExecution_CancelsSameActorAtBoundary()
        {
            var b = TestBattle.Create();
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter);
            var move = new GateAction(ActionCategory.Move) { InterruptOnExecute = true };

            manager.Submit(GateAction.Request(move, b.Ally1, TargetRef.ForTile(new GridCoord(1, 5))));
            manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 1));
            var moveInstance = manager.Scheduler.Queued[0];
            var followUp = manager.Scheduler.Queued[1];
            manager.Update();

            Assert.AreEqual(ActionStatus.Playing, manager.Scheduler.Playing.Status);
            Assert.AreEqual(ActionStatus.Queued, followUp.Status, "취소는 재생 중에 먼저 반영하지 않는다 (10.2)");

            // 재생 중에 들어온 같은 Actor 의 요청도 남은 Queue 행동이다 (카드 요청은 이동 연출 중에도 승인)
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy2, damage: 1)).Accepted);
            var lateFollowUp = manager.Scheduler.Queued.Last();

            presenter.FinishAll();
            manager.Update();

            Assert.AreEqual(ActionStatus.Interrupted, moveInstance.Status);
            Assert.AreEqual(ActionStatus.Cancelled, followUp.Status);
            Assert.AreEqual(ActionStatus.Cancelled, lateFollowUp.Status);
            Assert.IsTrue(b.State.Grid.TryGetPosition(b.Ally1, out var pos) && pos == new GridCoord(1, 5), "이미 진행한 이동은 유지");
        }

        [Test]
        public void PlayerMoveWhilePlayerMovePlaying_IsRejected_CardIsNot_PolicyIsNotAppliedToEnemy()
        {
            var b = TestBattle.Create();
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter);

            manager.Submit(GateAction.Request(new GateAction(ActionCategory.Move), b.Ally1, TargetRef.ForTile(new GridCoord(1, 5))));
            manager.Update();
            Assert.IsTrue(manager.Scheduler.IsPlayerMovePlaying);

            var secondMove = manager.Submit(GateAction.Request(new GateAction(ActionCategory.Move), b.Ally2,
                TargetRef.ForTile(new GridCoord(2, 5))));
            var card = manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 1));
            var enemyMove = manager.Submit(GateAction.Request(new GateAction(ActionCategory.Move), b.Enemy1,
                TargetRef.ForTile(new GridCoord(1, 2)), Team.Enemy, ActionSource.Enemy));

            Assert.IsFalse(secondMove.Accepted);
            Assert.IsNotNull(secondMove.Reason, "거부 사유를 표시한다");
            Assert.IsTrue(card.Accepted, "카드 요청은 승인");
            Assert.IsFalse(enemyMove.Accepted, "플레이어 턴이라 턴 확인에서 거부된다 (7.2)");
            StringAssert.Contains("턴", enemyMove.Reason);
            Assert.AreEqual(1, manager.RejectedMovesWhilePlaying, "적 요청에는 입력 승인 정책을 적용하지 않는다 — 거부 횟수에 들어가지 않는다");
        }

        [Test]
        public void ReservationMadeDuringPlayback_SurvivesBoundary()
        {
            var b = TestBattle.Create(sp: 10);
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter);

            manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 1, cost: 2));
            manager.Update(); // 재생 중
            Assert.IsTrue(manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy2, damage: 1, cost: 3)).Accepted);
            Assert.AreEqual(5, b.State.Resources.Get(TestBattle.PlayerSp).Reserved);

            presenter.FinishAll();
            manager.Update(); // 첫 행동 반영 → 두 번째 행동 재생 시작

            var sp = b.State.Resources.Get(TestBattle.PlayerSp);
            Assert.AreEqual(8, sp.Current);
            Assert.AreEqual(3, sp.Reserved, "재생 중에 들어온 예약이 그대로 남는다 (13.5)");
        }

        [Test]
        public void NotificationSubscribers_DoNotChangeOutcome()
        {
            string RunScenario(bool withSubscribers, RecordingLog log)
            {
                var b = TestBattle.Create(enemyHp: 5, sp: 10);
                var manager = b.Manager(log: log);
                if (withSubscribers)
                {
                    manager.ActionFinished += _ => throw new InvalidOperationException("구독자 예외 시험");
                    manager.RequestRejected += _ => throw new InvalidOperationException("구독자 예외 시험");
                }

                manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 3, cost: 2));
                manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 3, cost: 2));
                manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 3, cost: 2)); // 예상 장부상 이미 쓰러짐 → 거부
                manager.Update();
                return StateDump.Describe(b.State);
            }

            var quietLog = new RecordingLog();
            var noisyLog = new RecordingLog();
            string withoutSubscribers = RunScenario(false, quietLog);
            string withSubscribers = RunScenario(true, noisyLog);

            Assert.AreEqual(withoutSubscribers, withSubscribers);
            CollectionAssert.IsEmpty(quietLog.Errors);
            Assert.IsTrue(noisyLog.Errors.Any(e => e.Contains("알림 구독자 예외")), "구독자 예외는 로그만 남긴다");
        }

        [Test]
        public void Shutdown_StopsEverything_PlayingActionIsNotApplied()
        {
            var b = TestBattle.Create(enemyHp: 10);
            var presenter = new ManualPresenter();
            var manager = b.Manager(presenter);
            manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 4));
            manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 4));
            manager.Update();
            var playing = manager.Scheduler.Playing;
            var queued = manager.Scheduler.Queued[0];

            manager.Shutdown("시험 종료");
            presenter.FinishAll();
            manager.Update();

            Assert.AreEqual(Fixed.FromInt(10), b.Unit(b.Enemy1).Hp);
            Assert.AreEqual(ActionStatus.Aborted, playing.Status);
            Assert.AreEqual(ActionStatus.Aborted, queued.Status);
            Assert.IsFalse(manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 1)).Accepted);
        }

        [Test]
        public void PresenterFailure_StillReachesBoundary()
        {
            var b = TestBattle.Create(enemyHp: 10);
            var log = new RecordingLog();
            var manager = b.Manager(new ThrowingPresenter(), log: log);

            manager.Submit(TestBattle.Strike(b.Ally1, b.Enemy1, damage: 4));
            manager.Update();

            Assert.AreEqual(Fixed.FromInt(6), b.Unit(b.Enemy1).Hp);
            Assert.IsTrue(log.Errors.Any(e => e.Contains("연출 실패")));
        }

        [Test]
        public void ExceptionInCopyComputation_InterruptsThatActionOnly()
        {
            var b = TestBattle.Create(enemyHp: 10);
            var log = new RecordingLog();
            var manager = b.Manager(log: log);
            var broken = new GateAction(ActionCategory.Card) { ThrowOnExecute = true };

            manager.Submit(GateAction.Request(broken, b.Ally1, TargetRef.ForUnit(b.Enemy1)));
            manager.Submit(TestBattle.Strike(b.Ally2, b.Enemy1, damage: 4));
            var first = manager.Scheduler.Queued[0];
            manager.Update();

            Assert.AreEqual(ActionStatus.Interrupted, first.Status);
            Assert.IsTrue(log.Errors.Any(e => e.Contains("사본 계산 예외")));
            Assert.AreEqual(Fixed.FromInt(6), b.Unit(b.Enemy1).Hp, "다음 행동은 계속 진행된다");
        }

        /// <summary>GateAction 에 SP 비용을 붙인다.</summary>
        private sealed class GateWithCost : ActionDefinition
        {
            private readonly GateAction inner;
            private readonly int cost;

            public GateWithCost(GateAction inner, int cost)
            {
                this.inner = inner;
                this.cost = cost;
            }

            public override string Name => inner.Name;
            public override ActionCategory Category => inner.Category;
            public override Judgement Judge(JudgeContext context, ActionArgs args) => inner.Judge(context, args);
            public override System.Collections.Generic.IReadOnlyList<CostEntry> GetCosts(State.BattleState state, ActionArgs args) =>
                new[] { new CostEntry(TestBattle.PlayerSp, cost) };
            public override void Execute(RuleContext ctx, ActionArgs args) => inner.Execute(ctx, args);
        }
    }
}
