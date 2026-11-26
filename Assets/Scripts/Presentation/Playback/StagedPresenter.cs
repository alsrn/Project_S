using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;

namespace ProjectS.Presentation.Playback
{
    /// <summary>연출 단계 길이(초). 디버그용 기본값은 설계서 4.3 표의 예시(휘두르기 0.5 → 명중 → 복귀 0.5)를 따른다.</summary>
    [Serializable]
    public sealed class PlaybackTiming
    {
        public float WindupSeconds = 0.5f;
        public float HitSeconds = 0.15f;
        public float RecoverySeconds = 0.5f;

        /// <summary>경계 뒤에도 이어지는 비차단 연출(먼지·잔광) 길이</summary>
        public float TailSeconds = 0.5f;
    }

    /// <summary>재생 중인 행동 하나의 현재 모습 (디버그 표시용).</summary>
    public readonly struct PlaybackView
    {
        public readonly ActionInstance Action;
        public readonly string Stage;
        public readonly bool BoundaryReached;

        public PlaybackView(ActionInstance action, string stage, bool boundaryReached)
        {
            Action = action;
            Stage = stage;
            BoundaryReached = boundaryReached;
        }
    }

    /// <summary>
    /// 결과 묶음을 순서대로 재생하는 연출 계층 (설계서 4.3).
    /// 휘두르기 → 상태 변화마다 명중 단계(결과 묶음 순서) → 복귀 = 필수 연출 경계 → 잔광(비차단).
    /// 장부를 바꾸거나 규칙을 판정하지 않는다. 화면 값은 경계에서 원본이 바뀐 뒤 표시 창구로 읽는다.
    /// 아트가 생기면 단계 구성은 그대로 두고 각 단계에서 재생할 애니메이션만 붙인다.
    /// </summary>
    public sealed class StagedPresenter : IActionPresenter
    {
        private sealed class Stage
        {
            public string Label;
            public float Start;
        }

        private sealed class Playback : IPlayback
        {
            public ActionInstance Action;
            public List<Stage> Stages;
            public float Elapsed;
            public float BoundaryTime;
            public float EndTime;
            public int StartedStages;
            public bool BoundaryReported;

            public bool BoundaryReached => Elapsed >= BoundaryTime;
        }

        private readonly Func<PlaybackTiming> timing;
        private readonly Action<string> report;
        private readonly List<Playback> active = new List<Playback>();

        /// <param name="timing">매 재생 시작 때 읽는다 (인스펙터에서 바꾼 값이 다음 행동부터 반영되도록).</param>
        /// <param name="report">단계 진행 기록 (디버그 로그용). 없어도 된다.</param>
        public StagedPresenter(Func<PlaybackTiming> timing, Action<string> report = null)
        {
            this.timing = timing ?? throw new ArgumentNullException(nameof(timing));
            this.report = report;
        }

        public bool IsPlaying => active.Count > 0;

        public IEnumerable<PlaybackView> Views =>
            active.Select(p => new PlaybackView(p.Action, CurrentLabel(p), p.BoundaryReached));

        public IPlayback Play(ActionInstance action, ResultBundle bundle)
        {
            var t = timing() ?? new PlaybackTiming();
            var stages = new List<Stage>();
            float clock = 0f;

            void AddStage(string label, float seconds)
            {
                stages.Add(new Stage { Label = label, Start = clock });
                clock += Math.Max(0f, seconds);
            }

            AddStage("휘두르기", t.WindupSeconds);
            foreach (var change in bundle.Changes.Where(IsVisible))
                AddStage(change is UnitPositionChanged ? $"이동: {change}" : $"명중: {change}", t.HitSeconds);
            AddStage("복귀", t.RecoverySeconds);
            float boundary = clock;
            AddStage("잔광 (비차단)", t.TailSeconds);

            var playback = new Playback
            {
                Action = action,
                Stages = stages,
                BoundaryTime = boundary,
                EndTime = clock,
            };
            active.Add(playback);
            report?.Invoke($"사본 계산 완료 → 재생 시작: {action} (경계까지 {boundary:0.00}s)");
            ReportProgress(playback);
            return playback;
        }

        public void Advance(float deltaTime)
        {
            foreach (var p in active)
            {
                p.Elapsed += deltaTime;
                ReportProgress(p);
            }

            active.RemoveAll(p => p.Elapsed >= p.EndTime && p.BoundaryReached);
        }

        private void ReportProgress(Playback p)
        {
            while (p.StartedStages < p.Stages.Count && p.Stages[p.StartedStages].Start <= p.Elapsed)
            {
                var stage = p.Stages[p.StartedStages++];
                if (!p.BoundaryReported && stage.Start >= p.BoundaryTime) ReportBoundary(p);
                report?.Invoke($"  {p.Action}: {stage.Label}");
            }

            if (!p.BoundaryReported && p.BoundaryReached) ReportBoundary(p);
        }

        private void ReportBoundary(Playback p)
        {
            p.BoundaryReported = true;
            report?.Invoke($"  {p.Action}: 필수 연출 경계 도달");
        }

        private static string CurrentLabel(Playback p) =>
            p.StartedStages == 0 ? "-" : p.Stages[p.StartedStages - 1].Label;

        /// <summary>자원 소모·카드 구역 이동처럼 전장에 동작이 없는 변화는 단계를 만들지 않는다.</summary>
        private static bool IsVisible(StateChange change) => !(change is ResourceChanged) && !(change is CardMoved);
    }
}
