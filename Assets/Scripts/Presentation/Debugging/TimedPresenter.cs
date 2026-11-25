using System.Collections.Generic;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;

namespace ProjectS.Presentation.Debugging
{
    /// <summary>
    /// 디버그용 연출 대역: 재생마다 정해진 시간이 지나면 필수 연출 경계에 도달한다.
    /// 실제 연출 계층이 생기기 전에 "원본은 경계에서만 바뀐다"(설계서 4.3)를 눈으로 확인하는 용도다.
    /// 부록 A-4 부터 디버그 패널은 Playback.StagedPresenter 를 쓴다. 이 파일은 지금 쓰는 곳이 없다 (삭제 후보).
    /// </summary>
    public sealed class TimedPresenter : IActionPresenter
    {
        private sealed class Playback : IPlayback
        {
            public float Remaining;
            public bool BoundaryReached => Remaining <= 0f;
        }

        private readonly List<Playback> active = new List<Playback>();

        public float SecondsPerAction { get; set; } = 1f;

        public bool IsPlaying => active.Count > 0;

        public IPlayback Play(ActionInstance action, ResultBundle bundle)
        {
            var playback = new Playback { Remaining = SecondsPerAction };
            active.Add(playback);
            return playback;
        }

        public void Advance(float deltaTime)
        {
            foreach (var p in active) p.Remaining -= deltaTime;
            active.RemoveAll(p => p.BoundaryReached);
        }
    }
}
