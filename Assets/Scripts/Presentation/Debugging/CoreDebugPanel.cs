using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Diagnostics;
using ProjectS.Core.Display;
using ProjectS.Core.Passives;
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
    /// 설계서 13장 사례 A~G 버튼 (부록 A-11): 누르면 그 사례의 전장을 깔고 앞부분 요청을 넣은 뒤 Queue 를 멈춰 둔다.
    /// '다음 행동 실행'으로 따라가면 점검표(13장 검증 포인트)가 대기 → 통과/실패로 바뀐다. 정식 판정은 EditMode 테스트다.
    /// 사례 정의는 DebugScenarios.cs. '전투 초기화'는 아래의 기본 전장으로 돌아간다.
    ///
    /// 전장: 아군 2(A1, A2) · 적 2(E, E2) · 벽 1 · 숨겨진 덫 1 (4,2 — 화면 표기 (5,3)). 유닛을 고르고 초록 칸을 누르면 경로가 제안되고, '이동 확정'으로 요청한다.
    /// 카드를 누르면 대상 단계를 하나씩 고른다: 하늘색은 그 단계의 거리 조건(공격 범위 등, 예상 위치 기준), 빨강은 고를 수 있는 칸.
    /// 대상이 없는 카드는 누르는 즉시 요청한다. 카드 버튼에는 최종 피해량이 뜬다 (표시 창구, 4.4). 정의 에셋을 비워 두면 임시값을 쓴다.
    /// 공용 카드(주인 없음)는 어느 유닛을 골라도 패에 보이고, 시전자 없이 쓴다.
    /// Queue 정지(디버그 전용)를 켜 두면 승인된 행동은 Queue 에 쌓이기만 하고, '다음 행동 실행'을 눌러야 하나씩 실행된다.
    /// '턴 종료'를 누르면 적 턴이 되고, 임시 적 AI(SimpleEnemyAI)가 다가와 공격한 뒤 턴을 넘긴다. 적 이동은 재생 묶음으로 함께 움직인다.
    /// </summary>
    public sealed class CoreDebugPanel : MonoBehaviour
    {
        public enum CardOwner
        {
            A1,
            A2,
            [InspectorName("공용 (주인 없음)")] Shared,
        }

        [Serializable]
        public sealed class ExtraCard
        {
            public CardDefinitionAsset card;
            public CardOwner owner = CardOwner.Shared;
            [Min(1)] public int copies = 1;
        }

        [Tooltip("연출 단계 길이(초). 휘두르기 → 명중(상태 변화마다) → 복귀가 끝나는 순간이 필수 연출 경계이고, 그때 원본에 반영된다. 잔광은 경계 뒤에도 이어진다")]
        [SerializeField] private PlaybackTiming timing = new PlaybackTiming();

        [Tooltip("행동 하나의 최대 재생 시간(초). 연출이 이 시간 안에 경계에 닿지 않으면 경계를 강제로 열고 에러를 남긴다")]
        [SerializeField, Min(0.1f)] private float maxPlaybackSeconds = 10f;

        [Tooltip("디버그 전용. 켜면 승인된 행동이 Queue 에 쌓이기만 하고 '다음 행동 실행' 버튼으로 하나씩 실행된다")]
        [SerializeField] private bool holdQueue = true;

        [Tooltip("켜면 덫을 '이전 시도에서 발견한' 상태로 시작한다 (설계서 6.2). 처음부터 보이고, 예상 장부에서도 발동한다")]
        [SerializeField] private bool trapDiscoveredAtStart;

        [Header("정의 에셋 (비우면 임시값)")]
        [SerializeField] private UnitDefinitionAsset allyDefinition;
        [SerializeField] private UnitDefinitionAsset enemyDefinition;
        [SerializeField] private CardDefinitionAsset attackCard;

        [Tooltip("시험할 카드 에셋. 패에 넣는다. 비워 두면 예시 카드(뽑기·지정 이동·순간 이동·공용 고정 피해)를 넣는다")]
        [SerializeField] private List<ExtraCard> extraCards = new List<ExtraCard>();

        private const int DefaultMapWidth = 7;
        private const int DefaultMapHeight = 5;
        private const int AttackCardsPerAlly = 2;
        private const int DeckCards = 3;

        private readonly List<string> messages = new List<string>();
        private readonly Dictionary<UnitId, string> labels = new Dictionary<UnitId, string>();
        private readonly Dictionary<string, CardActionDefinition> cards = new Dictionary<string, CardActionDefinition>();
        private readonly List<TargetRef> chosen = new List<TargetRef>();
        private StagedPresenter presenter;
        private BoundaryWatchdog watchdog;
        private ActionManager manager;
        private BattleDisplay display;
        private MoveActionDefinition move;
        private UnitId[] allies;
        private UnitId cardTarget;
        private int mapWidth;
        private int mapHeight;
        private string arenaTitle;
        private SimpleEnemyAI ai;
        private bool aiEnabled;
        private int aiPlannedTurn;
        private DebugScenario scenario;
        private ScenarioRun run;

        /// <summary>OnGUI 안에서 전장을 바꾸면 레이아웃 단계와 그리기 단계의 컨트롤 수가 달라진다 — 다음 Update 에서 건다.</summary>
        private Func<DebugScenario> pendingScenario;
        private UnitId selected;
        private CardId armedCard;
        private List<GridCoord> plannedPath;
        private Vector2 scroll;

        private void Awake() => ResetBattle();

        private void Update()
        {
            if (pendingScenario != null)
            {
                StartScenario(pendingScenario);
                pendingScenario = null;
            }

            presenter.Advance(Time.deltaTime);
            watchdog.MaxSeconds = maxPlaybackSeconds;
            watchdog.Advance(Time.deltaTime);
            manager.HoldQueue = holdQueue;
            if (run != null) run.Frame++;
            manager.Update();
            if (run != null) scenario.OnFrame(run);

            // 적 턴: 앞선 처리가 모두 끝나 턴 시작이 반영되면 임시 AI 가 한 번 계획해 제출한다 (7.1)
            var turn = manager.Observe(Team.Player).State.Turn;
            if (aiEnabled && turn.ActiveTeam == Team.Enemy && manager.Scheduler.IsIdle && aiPlannedTurn != turn.TurnNumber)
            {
                aiPlannedTurn = turn.TurnNumber;
                int count = ai.TakeTurn(manager);
                Add($"적 AI: 요청 {count}개 + 턴 종료");
            }
        }

        // ---------------- 전투 준비 ----------------

        /// <summary>기본 전장으로 돌아간다.</summary>
        private void ResetBattle()
        {
            scenario = null;
            run = null;
            Install(DefaultArena());
        }

        /// <summary>사례 버튼: 사례 전장을 깔고 앞부분 요청을 넣은 뒤 Queue 를 멈춘다.</summary>
        private void StartScenario(Func<DebugScenario> factory)
        {
            var inputs = new ScenarioInputs
            {
                PreviousPassiveDiscoveries = manager != null ? manager.DiscoveredPassives.ToList() : new List<PassiveDiscoveryKey>(),
            };
            var next = factory();
            holdQueue = true;
            Install(next.Build(inputs));
            scenario = next;
            run = new ScenarioRun(manager, labels, Add);
            manager.ActionFinished += n =>
            {
                if (run != null && run.Manager == manager) scenario.OnFinished(run, n);
            };
            scenario.Prepare(run);
            Add($"{scenario.Title}: 준비 끝 — '다음 행동 실행'으로 진행");
        }

        private DebugArena DefaultArena()
        {
            var allyStats = allyDefinition != null ? allyDefinition.ToStats() : UnitDefinitionAsset.DefaultStats(10, 3, 0);
            var enemyStats = enemyDefinition != null ? enemyDefinition.ToStats() : UnitDefinitionAsset.DefaultStats(12, 3, 1);
            var attack = Load(attackCard) ?? CardDefinitionAsset.DefaultDefinition();

            var allyPassives = allyDefinition != null ? allyDefinition.PassiveIds : null;
            var enemyPassives = enemyDefinition != null ? enemyDefinition.PassiveIds : null;

            var arena = new DebugArena { Title = "기본 전장", Passives = SamplePassives.Catalog() };
            var setup = new BattleSetup(DefaultMapWidth, DefaultMapHeight);
            var a1 = setup.AddUnit("debug-ally", Team.Player, allyStats, new GridCoord(1, 2), allyPassives);
            var a2 = setup.AddUnit("debug-ally", Team.Player, allyStats, new GridCoord(2, 2), allyPassives);
            var e1 = setup.AddUnit("debug-enemy", Team.Enemy, enemyStats, new GridCoord(5, 2), enemyPassives);
            var e2 = setup.AddUnit("debug-enemy", Team.Enemy, enemyStats, new GridCoord(6, 4), enemyPassives);
            arena.Selectable = new[] { a1, a2 };
            arena.CardTarget = e1;
            // 다시 시작은 '다음 시도'로 본다: 이전 전투에서 발견한 적 패시브를 이어받는다 (6.3)
            if (manager != null)
                foreach (var key in manager.DiscoveredPassives) setup.MarkDiscovered(key);
            setup.AddMapObject("wall", Fixed.FromInt(5), new GridCoord(3, 1));
            var trap = setup.AddTrap(new GridCoord(4, 2));
            if (trapDiscoveredAtStart) setup.MarkDiscovered(trap);

            arena.Cards.Add(attack);
            foreach (var ally in arena.Selectable)
            {
                for (int i = 0; i < AttackCardsPerAlly; i++) setup.AddCard(attack.Id, ally, CardZone.Hand);
                for (int i = 0; i < DeckCards; i++) setup.AddCard(attack.Id, ally, CardZone.Deck);
            }

            foreach (var (definition, owner, copies) in ExtraCards())
            {
                arena.Cards.Add(definition);
                var ownerId = owner == CardOwner.Shared ? UnitId.None : arena.Selectable[(int)owner];
                for (int i = 0; i < copies; i++) setup.AddCard(definition.Id, ownerId, CardZone.Hand);
            }

            setup.SetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player), 10);
            setup.SetTurn(Team.Player, 1);

            arena.Labels[a1] = "A1";
            arena.Labels[a2] = "A2";
            arena.Labels[e1] = "E";
            arena.Labels[e2] = "E2";
            arena.State = setup.Build(arena.Passives, arena.Rules.Numbers);
            Add($"기본 전장 (아군 이동 {allyStats.MoveBudget}칸·범위 {allyStats.AttackAreaSize}×{allyStats.AttackAreaSize})");
            return arena;
        }

        /// <summary>전장 하나를 화면에 건다. 기본 전장과 사례 전장이 같은 절차를 쓴다.</summary>
        private void Install(DebugArena arena)
        {
            var rules = arena.Rules;
            cards.Clear();
            foreach (var definition in arena.Cards) Register(definition, rules);

            labels.Clear();
            foreach (var pair in arena.Labels) labels[pair.Key] = pair.Value;
            allies = arena.Selectable;
            cardTarget = arena.CardTarget;
            mapWidth = arena.State.Grid.Width;
            mapHeight = arena.State.Grid.Height;
            arenaTitle = arena.Title;
            aiEnabled = arena.EnemyAI;

            var log = new UnityBattleLog();
            presenter = new StagedPresenter(() => timing, Add);
            watchdog = new BoundaryWatchdog(presenter, log) { MaxSeconds = maxPlaybackSeconds };
            manager = new ActionManager(arena.State, arena.Random, arena.Passives, watchdog, log, rules)
            {
                HoldQueue = holdQueue,
            };
            display = new BattleDisplay(manager);
            move = new MoveActionDefinition(rules);
            ai = new SimpleEnemyAI(new SkillActionDefinition("적 기본 공격", SkillDefinition.BasicAttack(Fixed.FromPercent(100)), rules,
                manager.Passives), rules);
            aiPlannedTurn = -1;
            // 카드 행동은 ActionManager 와 같은 패시브 카탈로그로 만든다
            foreach (var id in cards.Keys.ToList()) cards[id] = new CardActionDefinition(cards[id].Card, rules, manager.Passives);
            selected = allies.Length > 0 ? allies[0] : UnitId.None;
            plannedPath = null;
            Disarm();

            manager.ActionFinished += n =>
                Add($"반영: {n.Action} {n.Action.Status} — {string.Join(" / ", n.AppliedChanges)}" +
                    (n.Cancelled.Count > 0 ? $" (취소 {string.Join(",", n.Cancelled)})" : ""));
            manager.RequestRejected += n => Add($"거부: {n.Request.Definition.Name} — {n.Reason}");
            manager.ActionFinished += n =>
            {
                if (n.AppliedChanges.OfType<MapObjectDiscovered>().Any())
                    Add($"발견 기록 (저장할 것): {string.Join(", ", manager.DiscoveredMapObjects)}");
            };
            manager.ActionFinished += n =>
            {
                if (n.AppliedChanges.OfType<PassiveDiscovered>().Any())
                    Add($"패시브 발견 (저장할 것): {string.Join(", ", manager.DiscoveredPassives)}");
            };
            Add($"전장: {arenaTitle} (카드 {string.Join(", ", cards.Values.Select(c => c.Card.Name))})");
        }

        private IEnumerable<(CardDefinition definition, CardOwner owner, int copies)> ExtraCards()
        {
            if (extraCards.Count == 0)
            {
                foreach (var sample in SampleCards()) yield return sample;
                yield break;
            }

            foreach (var entry in extraCards)
            {
                var definition = Load(entry.card);
                if (definition != null) yield return (definition, entry.owner, Mathf.Max(1, entry.copies));
            }
        }

        /// <summary>에셋 없이 시험할 수 있는 예시 카드. 값은 모두 임시값이다.</summary>
        private static IEnumerable<(CardDefinition, CardOwner, int)> SampleCards()
        {
            yield return (new CardDefinition("sample-frenzy", "광분 일격(태그 frenzy)", 1, Fixed.FromPercent(100),
                new[] { FrenzyPassive.CardTag }), CardOwner.A1, 3);

            yield return (new CardDefinition("sample-draw", "한 장 뽑기", 1,
                new SkillDefinition(null, new SkillEffect[] { new DrawCardsEffect(1) })), CardOwner.A1, 1);

            yield return (new CardDefinition("sample-shove", "지정 이동(경로 3)", 1,
                new SkillDefinition(
                    new[]
                    {
                        new TargetStep(TargetChoice.Unit, TeamRelation.Any, RangeBasis.CasterAttackArea),
                        new TargetStep(TargetChoice.Path, distance: 3, fromStep: 0),
                    },
                    new SkillEffect[] { new MoveAlongPathEffect(0, 1) })), CardOwner.A1, 1);

            yield return (new CardDefinition("sample-blink", "순간 이동(3칸)", 1,
                new SkillDefinition(
                    new[]
                    {
                        new TargetStep(TargetChoice.Unit, TeamRelation.Self),
                        new TargetStep(TargetChoice.Tile, range: RangeBasis.FromStepUnit, distance: 3, fromStep: 0),
                    },
                    new SkillEffect[] { new TeleportEffect(0, 1) })), CardOwner.A2, 1);

            yield return (new CardDefinition("sample-bolt", "공용: 고정 피해 3", 2,
                new SkillDefinition(
                    new[] { new TargetStep(TargetChoice.UnitOrMapObject, TeamRelation.Enemy, RangeBasis.None) },
                    new SkillEffect[] { new FixedDamageEffect(0, Fixed.FromInt(3)) })), CardOwner.Shared, 1);
        }

        private CardDefinition Load(CardDefinitionAsset asset)
        {
            if (asset == null) return null;
            try
            {
                return asset.ToDefinition();
            }
            catch (ArgumentException e)
            {
                Debug.LogError($"[카드 정의 오류] {asset.name}: {e.Message}", asset);
                return null;
            }
        }

        private void Register(CardDefinition definition, BattleRules rules)
        {
            if (cards.TryGetValue(definition.Id, out var existing) && !ReferenceEquals(existing.Card, definition))
                Debug.LogWarning($"[디버그 패널] 카드 ID '{definition.Id}' 가 겹칩니다 — 먼저 넣은 정의를 씁니다");
            if (!cards.ContainsKey(definition.Id)) cards[definition.Id] = new CardActionDefinition(definition, rules);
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

        // ---------------- 요청 ----------------

        private void SubmitMove()
        {
            var result = manager.Submit(MoveActionDefinition.Request(selected, Team.Player, plannedPath, manager.Rules));
            if (result.Accepted) Add($"이동 승인: {result.Id} {labels[selected]} → {plannedPath.Last()} ({plannedPath.Count}칸)");
            plannedPath = null;
        }

        private void SubmitCard(ProjectedState projected)
        {
            var (definition, caster) = Armed(projected);
            var result = manager.Submit(CardActionDefinition.Request(definition, armedCard, caster, Team.Player, chosen));
            if (result.Accepted)
                Add($"카드 승인: {result.Id} {Label(caster)} {definition.Card} → [{string.Join(", ", chosen.Select(TargetText))}]");
            Disarm();
        }

        private void Arm(CardId card, ProjectedState projected)
        {
            armedCard = card;
            chosen.Clear();
            plannedPath = null;
            var (definition, _) = Armed(projected);
            if (definition.Card.Skill.Steps.Count == 0) SubmitCard(projected);
        }

        private void Disarm()
        {
            armedCard = CardId.None;
            chosen.Clear();
        }

        /// <summary>고른 카드의 행동 정의와 시전자. 주인 있는 카드는 주인, 공용 카드는 시전자 없음.</summary>
        private (CardActionDefinition definition, UnitId caster) Armed(ProjectedState projected)
        {
            projected.State.Cards.TryGet(armedCard, out var record);
            return (cards[record.DefinitionId], record.Owner);
        }

        private void Add(string message)
        {
            messages.Add($"{Time.time:0.0}s  {message}");
            if (messages.Count > 30) messages.RemoveAt(0);
        }

        // ---------------- 화면 ----------------

        private void OnGUI()
        {
            GUILayout.BeginArea(new Rect(10, 10, 720, Screen.height - 20), GUI.skin.box);
            GUILayout.Label("Project S — 전투 코어 디버그 패널");

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("사본 수정 → 원본 확인 (부록 A-1)")) RunCopyIsolationCheck();
            if (GUILayout.Button("전투 초기화 (기본 전장)")) ResetBattle();
            GUILayout.EndHorizontal();

            DrawScenarioPanel();

            var turnNow = manager.Observe(Team.Player).State.Turn;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"턴 {turnNow.TurnNumber} — {(turnNow.ActiveTeam == Team.Player ? "플레이어" : "적")} 턴", GUILayout.Width(160));
            GUI.enabled = turnNow.ActiveTeam == Team.Player;
            if (GUILayout.Button("턴 종료 (Queue 뒤에 종료 표식)", GUILayout.Width(220)))
            {
                var result = manager.EndTurn(Team.Player);
                Add(result.Accepted ? "턴 종료 요청" : $"턴 종료 거부: {result.Reason}");
                Disarm();
                plannedPath = null;
            }

            GUI.enabled = true;
            GUILayout.EndHorizontal();

            // 화면 값은 표시 창구로만 읽는다 (설계서 4.4). 후보 표시는 예상 장부 기준 (절대 규칙 7).
            var snapshot = display.Snapshot(Team.Player);
            var projected = manager.Project(Team.Player);
            if (armedCard.IsValid && !projected.State.Cards.Zone(CardZone.Hand).Contains(armedCard)) Disarm();

            if (allies.Length == 0 || !selected.IsValid)
            {
                DrawGrid(snapshot, projected);
                DrawStatus(snapshot);
                return;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("유닛 선택:", GUILayout.Width(70));
            foreach (var ally in allies)
                if (GUILayout.Toggle(selected == ally, labels[ally], GUI.skin.button, GUILayout.Width(50)) && selected != ally)
                {
                    selected = ally;
                    plannedPath = null;
                    Disarm();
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
            DrawStatus(snapshot);
        }

        private void DrawStatus(DisplaySnapshot snapshot)
        {
            GUILayout.Space(6);
            GUILayout.Label("유닛 — 현재 / 예상(예약된 행동이 모두 실행됐다고 가정)");
            foreach (var u in snapshot.Units)
            {
                GUILayout.Label($"  {Label(u.Id)} [{u.Team}]  HP {u.Hp}/{u.MaxHp}" +
                                (u.HasPendingChange ? $"  → 예상 HP {u.ProjectedHp}, 위치 {u.ProjectedPosition?.ToString() ?? "-"}" : "") +
                                (u.IsDefeated ? "  (쓰러짐)" : u.ProjectedDefeated ? "  (예상: 쓰러짐)" : "") +
                                (u.Team == Team.Player ? $"  {MoveText(snapshot, u.Id)}" : "") + PassiveText(u.Id));
            }

            foreach (var o in snapshot.MapObjects.Where(o => o.IsTrap))
                GUILayout.Label($"  덫 {o.Id} {o.Position}  {(o.IsTriggered ? "발동함 (다시 작동하지 않음)" : "발견됨, 아직 발동 안 함")}");
            foreach (var o in snapshot.MapObjects.Where(o => !o.IsTrap))
                GUILayout.Label($"  {o.Kind} {o.Id}  HP {o.Hp}/{o.MaxHp}" +
                                (o.HasPendingChange ? $"  → 예상 HP {o.ProjectedHp}" : "") +
                                (o.IsDestroyed ? "  (파괴됨)" : o.ProjectedDestroyed ? "  (예상: 파괴)" : ""));

            var sp = snapshot.GetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player));
            var current = manager.Observe(Team.Player).State.Cards;
            GUILayout.Label($"SP 현재 {sp.Current}, 예약 {sp.Reserved}, 사용 가능 {sp.Available}   " +
                            $"덱 {current.Zone(CardZone.Deck).Count} · 버린 카드 {current.Zone(CardZone.Discard).Count}");
            DrawQueueControls();
            if (manager.Scheduler.PlayingGroup.Count > 1)
                GUILayout.Label($"재생 묶음: {string.Join(", ", manager.Scheduler.PlayingGroup)}");
            foreach (var view in presenter.Views)
                GUILayout.Label($"재생: {view.Action}  [{view.Stage}]" + (view.BoundaryReached ? "  (경계 지남)" : ""));

            GUILayout.Space(6);
            scroll = GUILayout.BeginScrollView(scroll);
            for (int i = messages.Count - 1; i >= 0; i--) GUILayout.Label(messages[i]);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        /// <summary>사례 버튼 줄과, 사례가 걸려 있으면 안내문과 점검표.</summary>
        private void DrawScenarioPanel()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("사례 (13장):", GUILayout.Width(80));
            for (int i = 0; i < DebugScenarios.All.Length; i++)
                if (GUILayout.Button(DebugScenarios.Keys[i], GUILayout.Width(DebugScenarios.Keys[i].Length > 2 ? 90 : 32)))
                    pendingScenario = DebugScenarios.All[i];
            GUILayout.EndHorizontal();

            if (scenario == null) return;
            GUILayout.Label(scenario.Title);
            GUILayout.Label(scenario.Guide);
            var defaultColor = GUI.contentColor;
            foreach (var check in scenario.Checks)
            {
                GUI.contentColor = check.State == CheckState.Pass ? Color.green : check.State == CheckState.Fail ? Color.red : defaultColor;
                string mark = check.State == CheckState.Pass ? "[통과]" : check.State == CheckState.Fail ? "[실패]" : "[대기]";
                GUILayout.Label($"  {mark} {check.Label}{(check.Detail != null ? $" — {check.Detail}" : "")}");
            }

            GUI.contentColor = defaultColor;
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
            var reachable = aiming || !selected.IsValid ? new Dictionary<GridCoord, int>() : move.Reachable(projected, selected);
            var area = new HashSet<GridCoord>();
            var candidates = new Dictionary<GridCoord, List<TargetRef>>();
            TargetStep step = null;
            if (aiming)
            {
                var (definition, caster) = Armed(projected);
                step = definition.Card.Skill.Steps[chosen.Count];
                area.UnionWith(definition.StepRange(projected, Team.Player, caster, chosen));
                candidates = Candidates(snapshot, projected, definition, caster, step);
            }

            var occupants = new Dictionary<GridCoord, string>();
            foreach (var o in snapshot.MapObjects)
                if (o.Position.HasValue) occupants[o.Position.Value] = MapObjectText(o);
            foreach (var u in snapshot.Units)
            {
                string label = Label(u.Id);
                if (u.Position.HasValue && !u.IsDefeated) occupants[u.Position.Value] = u.ProjectedDefeated ? $"{label}†" : label;
                if (u.ProjectedPosition.HasValue && u.ProjectedPosition != u.Position && !occupants.ContainsKey(u.ProjectedPosition.Value))
                    occupants[u.ProjectedPosition.Value] = $"({label})";
            }

            var chosenTiles = new HashSet<GridCoord>(chosen.Where(t => t.Kind == TargetKind.Tile).Select(t => t.Coord));
            var defaultColor = GUI.backgroundColor;
            for (int y = mapHeight - 1; y >= 0; y--)
            {
                GUILayout.BeginHorizontal();
                for (int x = 0; x < mapWidth; x++)
                {
                    var c = new GridCoord(x, y);
                    string text = occupants.TryGetValue(c, out var o) ? o
                        : reachable.TryGetValue(c, out var d) ? d.ToString() : "·";

                    bool onPath = plannedPath != null && plannedPath.Contains(c);
                    GUI.backgroundColor = onPath || chosenTiles.Contains(c) ? Color.yellow
                        : candidates.ContainsKey(c) ? Color.red
                        : area.Contains(c) ? Color.cyan
                        : reachable.ContainsKey(c) ? Color.green
                        : defaultColor;

                    if (!GUILayout.Button(text, GUILayout.Width(52), GUILayout.Height(30))) continue;
                    if (aiming) Pick(projected, snapshot, step, c, candidates);
                    else if (reachable.ContainsKey(c)) plannedPath = move.SuggestPath(projected, selected, c);
                }

                GUI.backgroundColor = defaultColor;
                GUILayout.EndHorizontal();
            }

            if (aiming)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label($"단계 {chosen.Count + 1}/{Armed(projected).definition.Card.Skill.Steps.Count}: {Describe(step)}  " +
                                "(하늘색: 거리 조건, 빨강: 고를 수 있는 칸, †: 예상으로 쓰러짐)");
                if (GUILayout.Button("카드 취소", GUILayout.Width(80))) Disarm();
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>
        /// 이 단계에서 고를 수 있는 칸과 그 칸을 고르면 덧붙일 대상. 부분 검사(4.6)를 통과한 것만 넣는다.
        /// 적 유닛은 예상 위치에, 예상으로 쓰러질 적은 지금 위치에 둔다.
        /// </summary>
        private Dictionary<GridCoord, List<TargetRef>> Candidates(DisplaySnapshot snapshot, ProjectedState projected,
            CardActionDefinition definition, UnitId caster, TargetStep step)
        {
            var result = new Dictionary<GridCoord, List<TargetRef>>();
            for (int y = 0; y < mapHeight; y++)
            for (int x = 0; x < mapWidth; x++)
            {
                var c = new GridCoord(x, y);
                foreach (var pick in PicksAt(snapshot, projected, definition, caster, step, c))
                {
                    var trial = chosen.Concat(pick).ToList();
                    if (!definition.CheckPartial(projected, armedCard, caster, Team.Player, trial).IsOk) continue;
                    result[c] = pick;
                    break;
                }
            }

            return result;
        }

        private IEnumerable<List<TargetRef>> PicksAt(DisplaySnapshot snapshot, ProjectedState projected,
            CardActionDefinition definition, UnitId caster, TargetStep step, GridCoord c)
        {
            switch (step.Choice)
            {
                case TargetChoice.Tile:
                    yield return new List<TargetRef> { TargetRef.ForTile(c) };
                    yield break;
                case TargetChoice.Path:
                    var path = definition.SuggestPath(projected, Team.Player, caster, chosen, c);
                    if (path != null) yield return path.Select(TargetRef.ForTile).ToList();
                    yield break;
            }

            if (step.PicksUnit)
                foreach (var u in snapshot.Units)
                    if (!u.IsDefeated && (u.ProjectedPosition ?? u.Position) == c)
                        yield return new List<TargetRef> { TargetRef.ForUnit(u.Id) };
            if (step.PicksMapObject)
                foreach (var o in snapshot.MapObjects)
                    if (!o.IsDestroyed && o.Position == c)
                        yield return new List<TargetRef> { TargetRef.ForMapObject(o.Id) };
        }

        private void Pick(ProjectedState projected, DisplaySnapshot snapshot, TargetStep step, GridCoord c,
            Dictionary<GridCoord, List<TargetRef>> candidates)
        {
            if (candidates.TryGetValue(c, out var pick)) chosen.AddRange(pick);
            else
            {
                // 고를 수 없는 칸: 첫 후보로 최초 Validate 를 돌려 거부 사유를 보여준다
                var (definition, caster) = Armed(projected);
                var first = PicksAt(snapshot, projected, definition, caster, step, c).FirstOrDefault();
                if (first == null) return;
                var reason = definition.CheckPartial(projected, armedCard, caster, Team.Player, chosen.Concat(first).ToList());
                Add($"고를 수 없음: {reason}");
                return;
            }

            if (chosen.Count >= Armed(projected).definition.Card.Skill.Steps.Count ||
                step.Choice == TargetChoice.Path)
                SubmitCard(projected);
        }

        private void DrawHand(ProjectedState projected)
        {
            var hand = projected.State.Cards.Zone(CardZone.Hand)
                .Where(id => projected.State.Cards.TryGet(id, out var c) && (c.Owner == selected || !c.Owner.IsValid)).ToList();

            GUILayout.Label($"{labels[selected]} 패 {hand.Count}장 (공용 포함):");
            int column = 0;
            GUILayout.BeginHorizontal();
            foreach (var id in hand)
            {
                projected.State.Cards.TryGet(id, out var record);
                var definition = cards[record.DefinitionId];
                bool armed = armedCard == id;
                if (GUILayout.Toggle(armed, CardText(definition, record, armed), GUI.skin.button, GUILayout.Width(170),
                        GUILayout.Height(44)) != armed)
                {
                    if (armed) Disarm();
                    else Arm(id, projected);
                }

                if (++column % 4 != 0) continue;
                GUILayout.EndHorizontal();
                GUILayout.BeginHorizontal();
            }

            GUILayout.EndHorizontal();
        }

        /// <summary>카드에 띄우는 값은 최종 피해량 (표시 창구) — 피해 효과가 있으면 E 를 대상으로 한 값과 대상 전 값.</summary>
        private string CardText(CardActionDefinition definition, CardRecord record, bool armed)
        {
            var caster = record.Owner;
            string owner = caster.IsValid ? "" : "[공용] ";
            string damage = definition.Card.Skill.Effects.OfType<DamageEffect>().Any() && cardTarget.IsValid
                ? $" · 피해 {Label(cardTarget)} {display.CardDamage(Team.Player, definition, caster, cardTarget)} (대상 전 {display.CardDamage(Team.Player, definition, caster)})"
                : "";
            return $"{owner}{definition.Card}{(armed ? " ◀" : "")}\nSP {display.CardSpCost(Team.Player, definition, caster)}{damage}";
        }

        /// <summary>칸 표기. 덫은 유닛이 그 위에 서 있으면 유닛 표기가 덮는다.</summary>
        private static string MapObjectText(MapObjectDisplay o) =>
            o.IsTrap ? (o.IsTriggered ? "덫×" : "덫!")
            : o.ProjectedDestroyed ? $"벽{o.Hp}→×" : $"벽{o.ProjectedHp}";

        private string Label(UnitId id) => !id.IsValid ? "공용" : labels.TryGetValue(id, out var l) ? l : id.ToString();

        private string TargetText(TargetRef t) => t.Kind == TargetKind.Unit ? Label(t.Unit) : t.ToString();

        private static string Describe(TargetStep step) => step.Choice switch
        {
            TargetChoice.Unit => $"유닛 ({step.Relation})",
            TargetChoice.MapObject => "벽",
            TargetChoice.UnitOrMapObject => $"유닛({step.Relation}) 또는 벽",
            TargetChoice.Tile => "타일",
            _ => $"경로의 도착 칸 (최대 {step.Distance}칸)",
        };

        /// <summary>관측 장부(플레이어 기준)에 보이는 패시브와 상태이상. 발견하지 않은 적 패시브는 보이지 않는다 (6.3).</summary>
        private string PassiveText(UnitId unit)
        {
            if (!manager.Observe(Team.Player).State.Units.TryGet(unit, out var record)) return "";
            string passives = record.PassiveIds.Count > 0 ? $"  패시브[{string.Join(",", record.PassiveIds)}]" : "";
            string slots = record.PassiveSlots.Count > 0
                ? $" 칸[{string.Join(",", record.PassiveSlots.OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}"))}]"
                : "";
            string statuses = record.Statuses.Count > 0 ? $"  상태[{string.Join(",", record.Statuses)}]" : "";
            return passives + slots + statuses;
        }

        private static string MoveText(DisplaySnapshot snapshot, UnitId unit)
        {
            var count = snapshot.GetResource(ResourceKey.ForUnit(ResourceKind.MoveCount, unit));
            var budget = snapshot.GetResource(ResourceKey.ForUnit(ResourceKind.MoveBudget, unit));
            return $"이동 {count.Available}/{count.Current}회, 예산 {budget.Available}/{budget.Current}칸";
        }
    }
}
