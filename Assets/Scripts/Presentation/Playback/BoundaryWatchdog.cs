using System;
using System.Collections.Generic;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;

namespace ProjectS.Presentation.Playback
{
    /// <summary>
    /// 필수 연출 경계 보장 장치 (설계서 4.3 "연출이 실패해도 경계는 반드시 도달한다").
    /// 감싼 연출이 최대 재생 시간 안에 경계를 보고하지 않으면 경계에 도달한 것으로 처리하고 에러 로그를 남긴다.
    /// 연출이 예외를 던지는 경우는 ActionManager 가 이미 경계로 처리한다. 여기서는 '끝나지 않는 연출'만 막는다.
    /// Core 에는 시간 개념이 없으므로 이 장치는 연출 계층에 둔다.
    /// </summary>
    public sealed class BoundaryWatchdog : IActionPresenter
    {
        private sealed class Guarded : IPlayback
        {
            public ActionInstance Action;
            public IPlayback Inner;
            public float Elapsed;
            public bool TimedOut;

            public bool BoundaryReached => TimedOut || Inner == null || Inner.BoundaryReached;
        }

        private readonly IActionPresenter inner;
        private readonly IBattleLog log;
        private readonly List<Guarded> active = new List<Guarded>();

        /// <summary>행동 하나의 최대 재생 시간(초). 이 시간이 지나면 경계를 강제로 연다.</summary>
        public float MaxSeconds { get; set; } = 10f;

        public BoundaryWatchdog(IActionPresenter inner, IBattleLog log)
        {
            this.inner = inner ?? throw new ArgumentNullException(nameof(inner));
            this.log = log ?? throw new ArgumentNullException(nameof(log));
        }

        public IPlayback Play(ActionInstance action, ResultBundle bundle)
        {
            var guarded = new Guarded { Action = action, Inner = inner.Play(action, bundle) };
            active.Add(guarded);
            return guarded;
        }

        public void Advance(float deltaTime)
        {
            foreach (var g in active)
            {
                g.Elapsed += deltaTime;
                if (g.TimedOut || g.Elapsed < MaxSeconds || InnerReached(g)) continue;
                g.TimedOut = true;
                log.Error($"[연출 시간 초과] {g.Action}: {MaxSeconds:0.##}s 안에 필수 연출 경계에 닿지 않아 경계를 강제로 엽니다");
            }

            active.RemoveAll(InnerReachedOrTimedOut);
        }

        private static bool InnerReachedOrTimedOut(Guarded g) => g.TimedOut || InnerReached(g);

        /// <summary>연출이 예외를 던지면 경계로 본다. 로그는 ActionManager 가 남긴다.</summary>
        private static bool InnerReached(Guarded g)
        {
            try
            {
                return g.Inner == null || g.Inner.BoundaryReached;
            }
            catch (Exception)
            {
                return true;
            }
        }
    }
}
