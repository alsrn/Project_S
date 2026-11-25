using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Display;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Presentation.Playback;

namespace ProjectS.Presentation.Tests
{
    /// <summary>결과 묶음 재생과 필수 연출 경계 (설계서 4.3, 4.4, 부록 A-4).</summary>
    public sealed class PlaybackTests
    {
        private sealed class Battle
        {
            public ActionManager Manager;
            public BattleDisplay Display;
            public UnitId Ally, Enemy;

            public long EnemyHp()
            {
                Display.Snapshot(Team.Player).TryGetUnit(Enemy, out var u);
                return u.Hp;
            }

            public void Strike(int damage) =>
                Assert.IsTrue(Manager.Submit(new ActionRequest(new DebugStrikeAction(Fixed.FromInt(damage), 0),
                    new ActionArgs(ActionSource.Player, Team.Player, Ally, new[] { TargetRef.ForUnit(Enemy) }))).Accepted);
        }

        private sealed class Log : IBattleLog
        {
            public readonly List<string> Errors = new List<string>();
            public void Info(string message) { }
            public void Warning(string message) { }
            public void Error(string message) => Errors.Add(message);
        }

        /// <summary>경계를 영원히 보고하지 않는 연출.</summary>
        private sealed class HangingPresenter : IActionPresenter
        {
            private sealed class Never : IPlayback
            {
                public bool BoundaryReached => false;
            }

            public IPlayback Play(ActionInstance action, ResultBundle bundle) => new Never();
        }

        private static Battle Create(IActionPresenter presenter, IBattleLog log)
        {
            var setup = new BattleSetup(4, 4);
            var stats = new UnitStats(Fixed.FromInt(10), Fixed.FromInt(3), Fixed.Zero, 3, 1, 5);
            var b = new Battle
            {
                Ally = setup.AddUnit("ally", Team.Player, stats, new GridCoord(0, 0)),
                Enemy = setup.AddUnit("enemy", Team.Enemy, stats, new GridCoord(2, 0)),
            };
            setup.SetTurn(Team.Player, 1);
            b.Manager = new ActionManager(setup.Build(), new SeededRandom(1), null, presenter, log);
            b.Display = new BattleDisplay(b.Manager);
            return b;
        }

        private static void Step(StagedPresenter presenter, BoundaryWatchdog watchdog, ActionManager manager, float dt)
        {
            presenter?.Advance(dt);
            watchdog?.Advance(dt);
            manager.Update();
        }

        [Test]
        public void StagedPlayback_ValueChangesAtEndOfRecovery_NotAtHit()
        {
            var timing = new PlaybackTiming { WindupSeconds = 0.5f, HitSeconds = 0.1f, RecoverySeconds = 0.5f, TailSeconds = 1f };
            var reports = new List<string>();
            var presenter = new StagedPresenter(() => timing, reports.Add);
            var b = Create(presenter, new Log());

            b.Strike(4);
            Step(presenter, null, b.Manager, 0f);
            Assert.AreEqual(10, b.EnemyHp(), "0초: 사본 계산 완료, 화면 값은 그대로");

            Step(presenter, null, b.Manager, 0.55f);
            Assert.IsTrue(reports.Any(r => r.Contains("명중")), "명중 단계는 결과 묶음의 변화로 만든다");
            Assert.AreEqual(10, b.EnemyHp(), "명중 순간에도 원본 값 (4.4 잠정)");

            Step(presenter, null, b.Manager, 0.5f); // 1.05초: 경계는 복귀 끝 (0.5 + 0.1 + 0.5 = 1.1) 이므로 아직
            Assert.AreEqual(10, b.EnemyHp());

            Step(presenter, null, b.Manager, 0.2f); // 1.25초
            Assert.AreEqual(6, b.EnemyHp(), "필수 연출 경계에서 반영");
            Assert.IsTrue(reports.Any(r => r.Contains("필수 연출 경계")));
            Assert.IsTrue(presenter.IsPlaying, "잔광은 경계 뒤에도 이어진다 (비차단)");

            Step(presenter, null, b.Manager, 1f);
            Assert.IsFalse(presenter.IsPlaying);
        }

        [Test]
        public void NextAction_StartsOnlyAfterPreviousBoundary()
        {
            var timing = new PlaybackTiming { WindupSeconds = 0.5f, HitSeconds = 0f, RecoverySeconds = 0.5f, TailSeconds = 5f };
            var presenter = new StagedPresenter(() => timing);
            var b = Create(presenter, new Log());

            b.Strike(1);
            b.Strike(2);
            Step(presenter, null, b.Manager, 0f);
            Assert.AreEqual(1, presenter.Views.Count(), "앞 행동이 반영되기 전에는 다음 행동을 재생하지 않는다");

            Step(presenter, null, b.Manager, 1f);
            Assert.AreEqual(9, b.EnemyHp());
            Assert.AreEqual(2, presenter.Views.Count(), "앞 행동의 잔광과 다음 행동 재생이 겹칠 수 있다");

            Step(presenter, null, b.Manager, 1f);
            Assert.AreEqual(7, b.EnemyHp());
        }

        [Test]
        public void Watchdog_OpensBoundary_WhenPlaybackNeverEnds_AndLogsError()
        {
            var log = new Log();
            var watchdog = new BoundaryWatchdog(new HangingPresenter(), log) { MaxSeconds = 2f };
            var b = Create(watchdog, log);

            b.Strike(4);
            Step(null, watchdog, b.Manager, 0f);
            Step(null, watchdog, b.Manager, 1.5f);
            Assert.AreEqual(10, b.EnemyHp(), "최대 시간 전에는 기다린다");
            CollectionAssert.IsEmpty(log.Errors);

            Step(null, watchdog, b.Manager, 1f);
            Assert.AreEqual(6, b.EnemyHp(), "끝나지 않는 연출이어도 경계는 반드시 도달한다 (4.3)");
            Assert.IsTrue(log.Errors.Any(e => e.Contains("연출 시간 초과")));
        }

        [Test]
        public void Watchdog_DoesNotInterfere_WithNormalPlayback()
        {
            var log = new Log();
            var timing = new PlaybackTiming { WindupSeconds = 0.2f, HitSeconds = 0f, RecoverySeconds = 0.2f, TailSeconds = 0f };
            var presenter = new StagedPresenter(() => timing);
            var watchdog = new BoundaryWatchdog(presenter, log) { MaxSeconds = 2f };
            var b = Create(watchdog, log);

            b.Strike(4);
            Step(presenter, watchdog, b.Manager, 0f);
            Step(presenter, watchdog, b.Manager, 0.5f);

            Assert.AreEqual(6, b.EnemyHp());
            Step(presenter, watchdog, b.Manager, 5f);
            CollectionAssert.IsEmpty(log.Errors);
        }
    }
}
