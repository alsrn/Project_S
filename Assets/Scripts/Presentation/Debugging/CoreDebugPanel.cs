using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Diagnostics;
using ProjectS.Core.Display;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Playback;
using UnityEngine;

namespace ProjectS.Presentation.Debugging
{
    /// <summary>
    /// 전투 코어 디버그 패널 (설계서 부록 B). 빈 씬에 붙여 Play 하면 버튼으로 코어 계약을 확인할 수 있다.
    /// 추가 방법: 메뉴 Project S > Core > 디버그 패널을 현재 씬에 추가.
    /// 설계서 13장 사례 A~G 버튼은 해당 기능이 생길 때마다 여기에 추가한다.
    ///
    /// 전장: 아군 2(A1, A2) · 적 1(E) · 벽 1. 유닛을 고르고 초록 칸을 누르면 경로가 제안되고, '이동 확정'으로 요청한다.
    /// 카드를 누르면 예상 위치 기준 공격 범위(하늘색)와 지정할 수 있는 대상(빨강)이 표시되고, 대상 칸을 누르면 요청한다.
    /// 카드 버튼에는 최종 피해량이 뜬다 (표시 창구, 4.4). 정의 에셋을 비워 두면 임시값을 쓴다.
    /// Queue 정지(디버그 전용)를 켜 두면 승인된 행동은 Queue 에 쌓이기만 하고, '다음 행동 실행'을 눌러야 하나씩 실행된다.
    /// </summary>
    public sealed class CoreDebugPanel : MonoBehaviour
    {
        [Tooltip("연출 단계 길이(초). 휘두르기 → 명중(상태 변화마다) → 복귀가 끝나는 순간이 필수 연출 경계이고, 그때 원본에 반영된다. 잔광은 경계 뒤에도 이어진다")]
        [SerializeField] private PlaybackTiming timing = new PlaybackTiming();

        [Tooltip("행동 하나의 최대 재생 시간(초). 연출이 이 시간 안에 경계에 닿지 않으면 경계를 강제로 열고 에러를 남긴다")]
        [SerializeField, Min(0.1f)] private float maxPlaybackSeconds = 10f;

        [Tooltip("디버그 전용. 켜면 승인된 행동이 Queue 에 쌓이기만 하고 '다음 행동 실행' 버튼으로 하나씩 실행된다")]
        [SerializeField] private bool holdQueue = true;

        [Header("정의 에셋 (비우면 임시값)")]
        [SerializeField] private UnitDefinitionAsset allyDefinition;
        [SerializeField] private UnitDefinitionAsset enemyDefinition;
        [SerializeField] private CardDefinitionAsset attackCard;

        private const int MapWidth = 7;
        private const int MapHeight = 5;
        private const int CardsPerAlly = 3;

        private readonly List<string> messages = new List<string>();
        private readonly Dictionary<UnitId, string> labels = new Dictionary<UnitId, string>();
        private StagedPresenter presenter;
        private BoundaryWatchdog watchdog;
        private ActionManager manager;
        private BattleDisplay display;
        private MoveActionDefinition move;
        private CardActionDefinition card;
        private UnitId[] allies;
        private UnitId enemy;
        private UnitId selected;
        private CardId armedCard;
        private List<GridCoord> plannedPath;
        private Vector2 scroll;

        private void Awake() => ResetBattle();

        private void Update()
        {
            presenter.Advance(Time.deltaTime);
            watchdog.MaxSeconds = maxPlaybackSeconds;
            watchdog.Advance(Time.deltaTime);
            manager.HoldQueue = holdQueue;
            manager.Update();
        }

        private void ResetBattle()
        {
            var allyStats = allyDefinition != null ? allyDefinition.ToStats() : UnitDefinitionAsset.DefaultStats(10, 3, 0);
            var enemyStats = enemyDefinition != null ? enemyDefinition.ToStats() : UnitDefinitionAsset.DefaultStats(12, 3, 1);
            var cardDefinition = attackCard != null ? attackCard.ToDefinition() : CardDefinitionAsset.DefaultDefinition();

            var setup = new BattleSetup(MapWidth, MapHeight);
            allies = new[]
            {
                setup.AddUnit("debug-ally", Team.Player, allyStats, new GridCoord(1, 2)),
                setup.AddUnit("debug-ally", Team.Player, allyStats, new GridCoord(2, 2)),
            };
            enemy = setup.AddUnit("debug-enemy", Team.Enemy, enemyStats, new GridCoord(5, 2));
            setup.AddMapObject("wall", Fixed.FromInt(5), new GridCoord(3, 1));
            foreach (var ally in allies)
                for (int i = 0; i < CardsPerAlly; i++) setup.AddCard(cardDefinition.Id, ally, CardZone.Hand);
            setup.SetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player), 10);
            setup.SetTurn(Team.Player, 1);

            labels.Clear();
            labels[allies[0]] = "A1";
            labels[allies[1]] = "A2";
            labels[enemy] = "E";

            var log = new UnityBattleLog();
            var rules = BattleRules.Default;
            presenter = new StagedPresenter(() => timing, Add);
            watchdog = new BoundaryWatchdog(presenter, log) { MaxSeconds = maxPlaybackSeconds };
            manager = new ActionManager(setup.Build(null, rules.Numbers), new SeededRandom(1), null, watchdog, log, rules)
            {
                HoldQueue = holdQueue,
            };
            display = new BattleDisplay(manager);
            move = new MoveActionDefinition(rules);
            card = new CardActionDefinition(cardDefinition, rules, manager.Passives);
            selected = allies[0];
            plannedPath = null;
            armedCard = CardId.None;

            manager.ActionFinished += n =>
                Add($"반영: {n.Action} {n.Action.Status} — {string.Join(" / ", n.AppliedChanges)}" +
                    (n.Cancelled.Count > 0 ? $" (취소 {string.Join(",", n.Cancelled)})" : ""));
            manager.RequestRejected += n => Add($"거부: {n.Request.Definition.Name} — {n.Reason}");
            Add($"전투 초기화 (아군 이동 {allyStats.MoveBudget}칸·범위 {allyStats.AttackAreaSize}×{allyStats.AttackAreaSize}, " +
                $"카드 '{cardDefinition}' 계수 {cardDefinition.DamageCoefficient})");
        }

        private void RunCopyIsolationCheck()
        {
            var setup = new BattleSetup(4, 4);
            var stats = UnitDefinitionAsset.DefaultStats(10, 3, 0);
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

        private void SubmitMove()
        {
            var result = manager.Submit(MoveActionDefinition.Request(selected, Team.Player, plannedPath, manager.Rules));
            if (result.Accepted) Add($"이동 승인: {result.Id} {labels[selected]} → {plannedPath.Last()} ({plannedPath.Count}칸)");
            plannedPath = null;
        }

        private void SubmitCard(CardId cardId, TargetRef target, string targetLabel)
        {
            var result = manager.Submit(CardActionDefinition.Request(card, cardId, selected, Team.Player, target));
            if (!result.Accepted) return;
            Add($"카드 승인: {result.Id} {labels[selected]} → {targetLabel} ({card.Card})");
            armedCard = CardId.None;
        }

        private void Add(string message)
        {
            messages.Add($"{Time.time:0.0}s  {message}");
            if (messages.Count > 30) messages.RemoveAt(0);
        }

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 680, Screen.height - 20), GUI.skin.box);
            GUILayout.Label("Project S — 전투 코어 디버그 패널");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("사본 수정 → 원본 확인 (부록 A-1)")) RunCopyIsolationCheck();
            if (GUILayout.Button("전투 초기화")) ResetBattle();
            GUILayout.EndHorizontal();

            // 화면 값은 표시 창구로만 읽는다 (설계서 4.4). 후보 표시는 예상 장부 기준 (절대 규칙 7).
            var snapshot = display.Snapshot(Team.Player);
            var projected = manager.Project(Team.Player);

            GUILayout.BeginHorizontal();
            GUILayout.Label("유닛 선택:", GUILayout.Width(70));
            foreach (var ally in allies)
                if (GUILayout.Toggle(selected == ally, labels[ally], GUI.skin.button, GUILayout.Width(50)) && selected != ally)
                {
                    selected = ally;
                    plannedPath = null;
                    armedCard = CardId.None;
                }
            GUILayout.EndHorizontal();

            DrawGrid(snapshot, projected);

            GUILayout.BeginHorizontal();
            GUI.enabled = plannedPath != null;
            if (GUILayout.Button(plannedPath != null ? $"이동 확정 ({plannedPath.Count}칸)" : "이동 확정 (초록 칸을 고르세요)"))
                SubmitMove();
            GUI.enabled = true;
            if (plannedPath != null && GUILayout.Button("계획 취소", GUILayout.Width(80))) plannedPath = null;
            GUILayout.EndHorizontal();

            DrawHand(projected);

            GUILayout.Space(6);
            GUILayout.Label("유닛 — 현재 / 예상(예약된 행동이 모두 실행됐다고 가정)");
            foreach (var u in snapshot.Units)
            {
                string label = labels.TryGetValue(u.Id, out var l) ? l : u.Name;
                GUILayout.Label($"  {label} [{u.Team}]  HP {u.Hp}/{u.MaxHp}" +
                                (u.HasPendingChange ? $"  → 예상 HP {u.ProjectedHp}, 위치 {u.ProjectedPosition?.ToString() ?? "-"}" : "") +
                                (u.IsDefeated ? "  (쓰러짐)" : u.ProjectedDefeated ? "  (예상: 쓰러짐)" : "") +
                                (u.Team == Team.Player ? $"  {MoveText(snapshot, u.Id)}" : ""));
            }

            foreach (var o in snapshot.MapObjects)
                GUILayout.Label($"  {o.Kind} {o.Id}  HP {o.Hp}/{o.MaxHp}" +
                                (o.HasPendingChange ? $"  → 예상 HP {o.ProjectedHp}" : "") +
                                (o.IsDestroyed ? "  (파괴됨)" : o.ProjectedDestroyed ? "  (예상: 파괴)" : ""));

            var sp = snapshot.GetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player));
            GUILayout.Label($"SP 현재 {sp.Current}, 예약 {sp.Reserved}, 사용 가능 {sp.Available}");
            DrawQueueControls();
            foreach (var view in presenter.Views)
                GUILayout.Label($"재생: {view.Action}  [{view.Stage}]" + (view.BoundaryReached ? "  (경계 지남)" : ""));

            GUILayout.Space(6);
            scroll = GUILayout.BeginScrollView(scroll);
            for (int i = messages.Count - 1; i >= 0; i--) GUILayout.Label(messages[i]);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        private void DrawQueueControls()
        {
            GUILayout.BeginHorizontal();
            holdQueue = GUILayout.Toggle(holdQueue, "Queue 정지 (디버그)", GUILayout.Width(140));
            manager.HoldQueue = holdQueue;
            GUI.enabled = holdQueue && manager.Scheduler.Queued.Count > 0;
            if (GUILayout.Button($"다음 행동 실행 ({manager.Scheduler.Queued.Count}개 대기)", GUILayout.Width(200)))
                manager.ReleaseNext();
            GUI.enabled = true;
            GUILayout.EndHorizontal();
            GUILayout.Label($"Queue: {string.Join(", ", manager.Scheduler.Queued.Select(a => a.ToString()))}");
        }

        private void DrawGrid(DisplaySnapshot snapshot, ProjectedState projected)
        {
            bool aiming = armedCard.IsValid;
            var reachable = aiming ? new Dictionary<GridCoord, int>() : move.Reachable(projected, selected);
            var area = aiming ? new HashSet<GridCoord>(card.AttackArea(projected, Team.Player, selected)) : new HashSet<GridCoord>();
            var targets = aiming ? TargetsByTile(snapshot) : new Dictionary<GridCoord, (TargetRef target, string label)>();

            var occupants = new Dictionary<GridCoord, string>();
            foreach (var o in snapshot.MapObjects)
                if (o.Position.HasValue) occupants[o.Position.Value] = o.ProjectedDestroyed ? $"벽{o.Hp}→×" : $"벽{o.ProjectedHp}";
            foreach (var u in snapshot.Units)
            {
                string label = labels.TryGetValue(u.Id, out var l) ? l : "?";
                if (u.Position.HasValue && !u.IsDefeated) occupants[u.Position.Value] = u.ProjectedDefeated ? $"{label}†" : label;
                if (u.ProjectedPosition.HasValue && u.ProjectedPosition != u.Position && !occupants.ContainsKey(u.ProjectedPosition.Value))
                    occupants[u.ProjectedPosition.Value] = $"({label})";
            }

            var defaultColor = GUI.backgroundColor;
            for (int y = MapHeight - 1; y >= 0; y--)
            {
                GUILayout.BeginHorizontal();
                for (int x = 0; x < MapWidth; x++)
                {
                    var c = new GridCoord(x, y);
                    string text = occupants.TryGetValue(c, out var o) ? o
                        : reachable.TryGetValue(c, out var d) ? d.ToString() : "·";

                    bool onPath = plannedPath != null && plannedPath.Contains(c);
                    bool targetable = targets.TryGetValue(c, out var t) && CanTarget(projected, t.target);
                    GUI.backgroundColor = onPath ? Color.yellow
                        : targetable ? Color.red
                        : area.Contains(c) ? Color.cyan
                        : reachable.ContainsKey(c) ? Color.green
                        : defaultColor;

                    if (!GUILayout.Button(text, GUILayout.Width(52), GUILayout.Height(30))) continue;
                    if (aiming && targets.ContainsKey(c)) SubmitCard(armedCard, t.target, t.label);
                    else if (reachable.ContainsKey(c)) plannedPath = move.SuggestPath(projected, selected, c);
                }

                GUI.backgroundColor = defaultColor;
                GUILayout.EndHorizontal();
            }

            if (aiming)
                GUILayout.Label("하늘색: 예상 위치 기준 공격 범위 / 빨강: 지정할 수 있는 대상 (†: 예상으로 쓰러짐, 그래도 지정 가능)");
        }

        /// <summary>
        /// 칸마다 고를 수 있는 대상. 적 유닛은 예상 위치에, 예상으로 쓰러질 적은 지금 위치에 둔다.
        /// 범위 밖 대상도 넣어 둔다 — 누르면 최초 Validate 가 거부 사유를 보여준다.
        /// </summary>
        private Dictionary<GridCoord, (TargetRef target, string label)> TargetsByTile(DisplaySnapshot snapshot)
        {
            var targets = new Dictionary<GridCoord, (TargetRef, string)>();
            foreach (var o in snapshot.MapObjects)
                if (o.Position.HasValue && !o.IsDestroyed) targets[o.Position.Value] = (TargetRef.ForMapObject(o.Id), $"{o.Kind}");
            foreach (var u in snapshot.Units)
            {
                if (u.Team == Team.Player || u.IsDefeated) continue;
                var at = u.ProjectedPosition ?? u.Position;
                if (at.HasValue) targets[at.Value] = (TargetRef.ForUnit(u.Id), labels.TryGetValue(u.Id, out var l) ? l : u.Name);
            }

            return targets;
        }

        private bool CanTarget(ProjectedState projected, TargetRef target) =>
            ActionValidator.Validate(projected, CardActionDefinition.Request(card, armedCard, selected, Team.Player, target)).IsOk;

        private void DrawHand(ProjectedState projected)
        {
            var hand = projected.State.Cards.Zone(CardZone.Hand)
                .Where(id => projected.State.Cards.TryGet(id, out var c) && c.Owner == selected).ToList();

            // 카드에 띄우는 값은 최종 피해량 — 대상(E)까지 반영한 값과 대상 전 값을 함께 보여준다
            long withTarget = display.CardDamage(Team.Player, card, selected, enemy);
            long beforeTarget = display.CardDamage(Team.Player, card, selected);
            int cost = display.CardSpCost(Team.Player, card, selected);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"{labels[selected]} 패 {hand.Count}장:", GUILayout.Width(90));
            if (armedCard.IsValid && !hand.Contains(armedCard)) armedCard = CardId.None;
            foreach (var id in hand.Take(CardsPerAlly))
            {
                bool armed = armedCard == id;
                string text = $"{card.Card}{(armed ? " (대상 고르는 중)" : "")}\n피해 E {withTarget} · 벽 {beforeTarget} · SP {cost}";
                if (GUILayout.Toggle(armed, text, GUI.skin.button, GUILayout.Height(40)) != armed)
                {
                    armedCard = armed ? CardId.None : id;
                    plannedPath = null;
                }
            }
            GUILayout.EndHorizontal();
        }

        private static string MoveText(DisplaySnapshot snapshot, UnitId unit)
        {
            var count = snapshot.GetResource(ResourceKey.ForUnit(ResourceKind.MoveCount, unit));
            var budget = snapshot.GetResource(ResourceKey.ForUnit(ResourceKind.MoveBudget, unit));
            return $"이동 {count.Available}/{count.Current}회, 예산 {budget.Available}/{budget.Current}칸";
        }
    }
}
