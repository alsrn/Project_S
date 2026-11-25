using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Diagnostics;
using ProjectS.Core.Display;
using ProjectS.Core.State;
using ProjectS.Presentation.Playback;
using UnityEngine;

namespace ProjectS.Presentation.Debugging
{
    /// <summary>
    /// 전투 코어 디버그 패널 (설계서 부록 B). 빈 씬에 붙여 Play 하면 버튼으로 코어 계약을 확인할 수 있다.
    /// 추가 방법: 메뉴 Project S > Core > 디버그 패널을 현재 씬에 추가.
    /// 설계서 13장 사례 A~G 버튼은 해당 기능이 생길 때마다 여기에 추가한다.
    /// </summary>
    public sealed class CoreDebugPanel : MonoBehaviour
    {
        [Tooltip("연출 단계 길이(초). 휘두르기 → 명중(상태 변화마다) → 복귀가 끝나는 순간이 필수 연출 경계이고, 그때 원본에 반영된다. 잔광은 경계 뒤에도 이어진다")]
        [SerializeField] private PlaybackTiming timing = new PlaybackTiming();

        [Tooltip("행동 하나의 최대 재생 시간(초). 연출이 이 시간 안에 경계에 닿지 않으면 경계를 강제로 열고 에러를 남긴다")]
        [SerializeField, Min(0.1f)] private float maxPlaybackSeconds = 10f;

        private const int StrikeDamage = 4;
        private const int StrikeCost = 2;

        private readonly List<string> messages = new List<string>();
        private StagedPresenter presenter;
        private BoundaryWatchdog watchdog;
        private ActionManager manager;
        private BattleDisplay display;
        private UnitId attacker;
        private UnitId target;
        private Vector2 scroll;

        private void Awake() => ResetBattle();

        private void Update()
        {
            presenter.Advance(Time.deltaTime);
            watchdog.MaxSeconds = maxPlaybackSeconds;
            watchdog.Advance(Time.deltaTime);
            manager.Update();
        }

        private void ResetBattle()
        {
            var setup = new BattleSetup(6, 4);
            var stats = new UnitStats(Fixed.FromInt(10), Fixed.FromInt(3), Fixed.Zero, 3, 1, 5);
            attacker = setup.AddUnit("debug-ally", Team.Player, stats, new GridCoord(1, 1));
            target = setup.AddUnit("debug-enemy", Team.Enemy, stats, new GridCoord(3, 1));
            setup.SetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player), 10);
            setup.SetTurn(Team.Player, 1);

            var log = new UnityBattleLog();
            presenter = new StagedPresenter(() => timing, Add);
            watchdog = new BoundaryWatchdog(presenter, log) { MaxSeconds = maxPlaybackSeconds };
            manager = new ActionManager(setup.Build(), new SeededRandom(1), null, watchdog, log);
            display = new BattleDisplay(manager, NumberRules.Default);
            manager.ActionFinished += n =>
                Add($"반영: {n.Action} {n.Action.Status} — {string.Join(" / ", n.AppliedChanges)}" +
                    (n.Cancelled.Count > 0 ? $" (취소 {string.Join(",", n.Cancelled)})" : ""));
            manager.RequestRejected += n => Add($"거부: {n.Request.Definition.Name} — {n.Reason}");
            Add("전투 초기화");
        }

        private void RunCopyIsolationCheck()
        {
            var setup = new BattleSetup(4, 4);
            var stats = new UnitStats(Fixed.FromInt(10), Fixed.FromInt(3), Fixed.Zero, 3, 1, 5);
            var unit = setup.AddUnit("check-ally", Team.Player, stats, new GridCoord(0, 1), new[] { "sample-passive" });
            setup.AddUnit("check-enemy", Team.Enemy, stats, new GridCoord(2, 1));
            setup.AddMapObject("wall", Fixed.FromInt(5), new GridCoord(1, 1));
            setup.SetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player), 10);
            setup.AddCard("check-card", unit);
            var report = CopyIsolationCheck.Run(setup.Build());

            Add($"사본 수정 → 원본 확인: {(report.Passed ? "통과" : "실패")} " +
                $"(원본 그대로 {report.OriginalUnchanged}, 사본은 바뀜 {report.CopyChanged})");
            Debug.Log($"[CopyIsolationCheck]\n--- 원본(전)\n{report.OriginalBefore}\n--- 원본(후)\n{report.OriginalAfter}\n--- 사본(후)\n{report.CopyAfter}");
        }

        private void SubmitStrike()
        {
            var request = new ActionRequest(new DebugStrikeAction(Fixed.FromInt(StrikeDamage), StrikeCost),
                new ActionArgs(ActionSource.Player, Team.Player, attacker, new[] { TargetRef.ForUnit(target) }));
            var result = manager.Submit(request);
            if (result.Accepted) Add($"요청 승인: {result.Id} (피해 {StrikeDamage}, SP {StrikeCost})");
        }

        private void Add(string message)
        {
            messages.Add($"{Time.time:0.0}s  {message}");
            if (messages.Count > 30) messages.RemoveAt(0);
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 640, Screen.height - 20), GUI.skin.box);
            GUILayout.Label("Project S — 전투 코어 디버그 패널");

            if (GUILayout.Button("1. 사본 수정 → 원본 확인 (부록 A-1)")) RunCopyIsolationCheck();
            if (GUILayout.Button($"2. 시험 타격 요청: 아군 → 적, 피해 {StrikeDamage}, SP {StrikeCost}")) SubmitStrike();
            if (GUILayout.Button("전투 초기화")) ResetBattle();

            GUILayout.Space(8);
            // 화면 값은 표시 창구로만 읽는다 (설계서 4.4)
            var snapshot = display.Snapshot(Team.Player);
            GUILayout.Label("유닛 HP — 현재 / 예상(예약된 행동이 모두 실행됐다고 가정)");
            foreach (var u in snapshot.Units)
            {
                GUILayout.Label($"  {u.Name} [{u.Team}]  {u.Hp}/{u.MaxHp}" +
                                (u.HasPendingChange ? $"  → 예상 {u.ProjectedHp}" : "") +
                                (u.IsDefeated ? "  (쓰러짐)" : u.ProjectedDefeated ? "  (예상: 쓰러짐)" : ""));
            }

            var sp = snapshot.GetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player));
            GUILayout.Label($"SP 현재 {sp.Current}, 예약 {sp.Reserved}, 사용 가능 {sp.Available}");

            var scheduler = manager.Scheduler;
            GUILayout.Label($"Queue: {string.Join(", ", scheduler.Queued.Select(a => a.ToString()))}");
            foreach (var view in presenter.Views)
                GUILayout.Label($"재생: {view.Action}  [{view.Stage}]" + (view.BoundaryReached ? "  (경계 지남)" : ""));

            GUILayout.Space(8);
            scroll = GUILayout.BeginScrollView(scroll);
            for (int i = messages.Count - 1; i >= 0; i--) GUILayout.Label(messages[i]);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }
    }
}
