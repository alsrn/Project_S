using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Display;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Playback;
using ProjectS.Presentation.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace ProjectS.Presentation.Battle
{
    /// <summary>전투 결과 요약 (1.2 '정산'). 표시 창구 값으로 만든다.</summary>
    public sealed class BattleReport
    {
        public bool Victory;
        public string Reason;
        public int Turns;
        public int TurnLimit;
        public int EnemiesDefeated;
        public int EnemyCount;
        public readonly List<(string name, long hp, long maxHp, bool defeated)> Allies = new List<(string, long, long, bool)>();
        public int NewDiscoveries;

        /// <summary>결산 화면 왼쪽에 세울 스탠딩 일러스트 (살아남은 첫 아군, 없으면 첫 아군).</summary>
        public Sprite Hero;

        public bool AllEnemiesDefeated => EnemyCount > 0 && EnemiesDefeated >= EnemyCount;
        public bool AnyAllyAlive => Allies.Any(a => !a.defeated);
    }

    /// <summary>
    /// 전투 화면 하나 (1.2 의 '전투' 단계). 입력을 받아 요청을 만들고, 표시 창구 값으로 전장·UI 를 그린다.
    ///
    /// 조작:
    /// - 아군 말 클릭 = 선택. 파란 칸 = 갈 수 있는 칸 (예상 장부 기준, 8.1).
    ///   칸을 클릭할 때마다 경유지가 늘고(구간마다 최단 경로), 마지막 칸을 다시 클릭하거나 Enter 로 이동 요청. 오른쪽 클릭 = 마지막 경유지 취소.
    /// - 카드 클릭 = 카드 고르기 (카드 강조, 쓸 SP 깜빡임, 주인에게 카메라). 주황 칸 = 거리 조건, 빨간 칸 = 고를 수 있는 대상.
    ///   거리 제한이 없는 단계는 유닛이 있는 칸만 칠한다. 대상을 다 고르면 바로 요청한다 (4.6).
    ///   대상을 고르지 않는 카드(대상 없음·자기 자신)는 같은 카드를 한 번 더 누르거나 Enter 로 사용 확정 (2026-12-03).
    ///   '자기 자신' 단계는 자동으로 고른다. 경로 단계는 목적지를 클릭한다.
    /// - Esc = 진행 중인 것(경유지·카드·재배치) 취소, 없으면 메뉴 열기 / 메뉴가 열려 있으면 닫기.
    /// - 패의 카드를 고르는 카드(복제·큰 거 한 방)는 고른 뒤 패의 카드를 클릭(또는 숫자 키)해 대상으로 고른다.
    /// - 긴급 탈출 장치로 회수한 아군은 다음 턴부터 턴 종료 위의 '재배치' 버튼 → 배치 칸 클릭으로 다시 놓는다.
    /// - 오른쪽 클릭·Esc = 카드 취소 / 선택 해제. Tab = 다음 아군. 적 말 클릭 = 정보 보기.
    /// - 요청은 Queue 에 쌓인다. 앞 행동이 재생되는 동안에도 다음 행동을 예약할 수 있다 (4.5 의 이동 연출 중 이동 거부 정책은 그대로).
    ///
    /// 규칙 판정은 하지 않는다. 후보 표시는 행동 정의의 후보 표시 함수(예상 장부)를 쓰고, 승인 여부는 ActionManager 가 정한다.
    /// </summary>
    public sealed class BattleScreen : MonoBehaviour
    {
        /// <summary>전투가 끝나고 플레이어가 결과 화면에서 '결산'을 눌렀다. 발견 기록은 Session.Manager 에서 읽어 저장한다 (6.2, 6.3).</summary>
        public event Action<BattleScreen, BattleReport> Finished;

        /// <summary>메뉴의 '스테이지 나가기': 결산·기록 없이 나간다.</summary>
        public event Action<BattleScreen> Exited;

        private int discoveriesAtStart;

        private BattleSession session;
        private BuiltBattle built;
        private BoardView board;
        private BattleHud hud;
        private BoardPresenter presenter;
        private BoundaryWatchdog watchdog;
        private CameraRig rig;
        private Camera cam;

        private UnitId selected;
        private CardId armed;
        private readonly List<TargetRef> chosen = new List<TargetRef>();
        private GridCoord? hovered;
        private float handRefresh;
        private readonly List<GridCoord> waypoints = new List<GridCoord>();
        private readonly List<CardId> handOrder = new List<CardId>();
        private Team? pendingTurnFocus = Team.Player;

        /// <summary>이번 프레임에 플레이어가 조작할 수 있는지 (BattleSession.IsPlayerTurn, 전투가 끝나지 않음). 적 턴 연출 중에는 false.</summary>
        private bool controllable;

        /// <summary>고른 카드를 버릴지 확인하는 중 ('버리기'를 한 번 누름).</summary>
        private bool discarding;

        /// <summary>재배치할 칸을 고르는 중인 유닛 (긴급 탈출 장치). 없으면 None.</summary>
        private UnitId redeploying;

        /// <summary>유닛을 고르면 보이는 반경 (칸).</summary>
        private const float SelectRadius = 10f;

        public BattleSession Session => session;

        /// <param name="showQueue">Queue 목록 표시 (디버그용, 완성본에서는 끈다)</param>
        /// <param name="skin">화면 그림 모음 (없어도 된다)</param>
        public static BattleScreen Create(BattleLaunch launch, CameraRig rig, bool showQueue, UiSkinAsset skin = null)
        {
            var go = new GameObject("BattleScreen");
            var screen = go.AddComponent<BattleScreen>();
            screen.Init(launch, rig, showQueue, skin);
            return screen;
        }

        private void Init(BattleLaunch launch, CameraRig cameraRig, bool showQueue, UiSkinAsset skin)
        {
            rig = cameraRig;
            cam = rig.Camera;
            built = BattleBuilder.Build(launch);

            board = new GameObject("Board").AddComponent<BoardView>();
            board.transform.SetParent(transform, false);
            board.Build(built.Stage.Width, built.Stage.Height, built.Stage.GroundTile);

            hud = BattleHud.Create(cam, skin);
            hud.transform.SetParent(transform, false);
            hud.CardClicked += OnCardClicked;
            hud.EndTurnClicked += OnEndTurn;
            hud.ContinueClicked += () => Finished?.Invoke(this, Report());
            hud.ExitClicked += () => Exited?.Invoke(this);
            hud.RedeployClicked += OnRedeployClicked;
            hud.DiscardClicked += OnDiscardClicked;
            hud.SetQueueVisible(showQueue);

            var log = new UnityBattleLog();
            presenter = new BoardPresenter(board, hud, built, rig);
            watchdog = new BoundaryWatchdog(presenter, log) { MaxSeconds = 15f };
            session = new BattleSession(built, watchdog, log);
            session.Manager.RequestRejected += n =>
            {
                if (n.Request.Args.Source == ActionSource.Player) hud.Toast(n.Reason);
            };
            session.Manager.ActionFinished += n =>
            {
                // 실행 직전 다시 확인(Revalidate)에서 거부되면 기본 문구만 띄운다 (CLAUDE.md 「v3 반영 전 변경」)
                if (n.Action.Status == ActionStatus.Failed && n.Action.Args.Source == ActionSource.Player)
                    hud.Toast(n.Action.Definition.Category == ActionCategory.Move ? "이곳으로 이동할 수 없습니다"
                        : n.Action.Definition is RedeployActionDefinition ? "그 칸에 놓을 수 없습니다"
                        : n.Action.Definition is CardActionDefinition c && c.Card.Skill.Effects.OfType<DamageEffect>().Any() ? "대상을 공격할 수 없습니다"
                        : "카드를 사용할 수 없습니다");
                foreach (var turn in n.AppliedChanges.OfType<TurnChanged>()) pendingTurnFocus = turn.TeamAfter;
            };
            hud.MenuClicked += () => hud.ShowMenu(true);

            rig.Fit(built.Stage.Width, built.Stage.Height);

            selected = built.Party.FirstOrDefault();
            pendingTurnFocus = Team.Player;
            discoveriesAtStart = launch.DiscoveredMapObjects.Count + launch.DiscoveredPassives.Count;
            session.Begin();
        }

        private BattleReport Report()
        {
            var manager = session.Manager;
            var snapshot = session.Display.Snapshot(Team.Player);
            var report = new BattleReport
            {
                Victory = manager.Outcome.Result == StageResult.Victory,
                Reason = manager.Outcome.Reason,
                Turns = manager.Observe(Team.Player).State.Turn.TurnNumber,
                TurnLimit = built.Stage.TurnLimit,
                EnemyCount = built.Enemies.Count,
                EnemiesDefeated = built.Enemies.Count(id => snapshot.TryGetUnit(id, out var e) && e.IsDefeated),
                NewDiscoveries = Math.Max(0, manager.DiscoveredMapObjects.Count() + manager.DiscoveredPassives.Count() - discoveriesAtStart),
            };
            foreach (var id in built.Party)
                if (snapshot.TryGetUnit(id, out var u))
                    report.Allies.Add((built.Label(id), u.Hp, u.MaxHp, u.IsDefeated));

            Sprite PortraitOf(UnitId id) => built.UnitAssets.TryGetValue(id, out var a) && a != null ? a.Portrait : null;
            report.Hero = built.Party.Where(id => snapshot.TryGetUnit(id, out var u) && !u.IsDefeated).Select(PortraitOf).FirstOrDefault(p => p != null)
                          ?? built.Party.Select(PortraitOf).FirstOrDefault(p => p != null);
            return report;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            // 순서: 연출 진행(경계 도달) → 파이프라인(원본 반영) → 화면 다시 그리기. 같은 프레임에 반영과 다시 그리기가 일어난다.
            var keyboard = Keyboard.current;
            presenter.Speed = keyboard != null && keyboard.leftShiftKey.isPressed ? 3f : 1f;
            presenter.Advance(dt);
            watchdog.Advance(dt);
            session.Tick();

            var snapshot = session.Display.Snapshot(Team.Player);
            var projected = session.Manager.Project(Team.Player);
            board.Sync(snapshot, built);
            controllable = !session.IsOver && session.IsPlayerTurn(projected);
            if (!controllable)
            {
                // 턴 종료 전에 찍어 둔 경유지·카드가 적 턴 중에 Enter 로 예약되지 않게
                waypoints.Clear();
                if (armed.IsValid) Disarm();
                redeploying = UnitId.None;
            }

            if (armed.IsValid && !session.Hand().Contains(armed)) Disarm();
            if (selected.IsValid && snapshot.TryGetUnit(selected, out var sel) && sel.IsDefeated) selected = UnitId.None;

            if (pendingTurnFocus.HasValue && !presenter.IsPlaying)
            {
                FocusTeam(pendingTurnFocus.Value);
                pendingTurnFocus = null;
            }

            if (!session.IsOver) HandleInput(snapshot, projected);
            else board.SetHover(null);
            board.SetMarks(session.IsOver ? null : Marks(snapshot, projected));
            UpdateMovePreview(snapshot, projected);

            RefreshHud(snapshot, projected, dt);
        }

        // ---------------- 입력 ----------------

        private void HandleInput(DisplaySnapshot snapshot, ProjectedState projected)
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                // 확인 창은 자기 Esc 를 따로 처리한다 — 같은 프레임에 메뉴까지 닫히지 않게
                bool dialogBusy = ConfirmDialog.Current != null || ConfirmDialog.LastClosedFrame == Time.frameCount;
                if (keyboard.escapeKey.wasPressedThisFrame && !dialogBusy)
                {
                    if (hud.MenuShown) hud.ShowMenu(false);
                    else if (waypoints.Count > 0) waypoints.Clear();
                    else if (armed.IsValid || redeploying.IsValid) Cancel();
                    else hud.ShowMenu(true);
                }

                if (keyboard.tabKey.wasPressedThisFrame) CycleAlly(snapshot);
                if (keyboard.xKey.wasPressedThisFrame && armed.IsValid && !hud.MenuShown) OnDiscardClicked();
                bool enter = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
                if (enter && waypoints.Count > 0) ConfirmMove(projected);
                else if (enter && armed.IsValid && discarding && !hud.MenuShown) OnDiscardClicked();
                else if (enter && armed.IsValid && !hud.MenuShown) ConfirmArmed(projected);
                else if (enter && !armed.IsValid && !hud.MenuShown && controllable) OnEndTurn();

                // 숫자 키 1~9 = 패의 그 자리 카드 (시안의 카드 위 숫자)
                for (int i = 0; i < 9 && i < handOrder.Count; i++)
                    if (keyboard[Key.Digit1 + i].wasPressedThisFrame || keyboard[Key.Numpad1 + i].wasPressedThisFrame)
                    {
                        OnCardClicked(handOrder[i]);
                        break;
                    }
            }

            hovered = null;
            if (mouse == null) return;
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (!overUi)
            {
                var world = cam.ScreenToWorldPoint(mouse.position.ReadValue());
                if (board.TryCoordAt(world, out var c)) hovered = c;
            }

            board.SetHover(hovered);
            if (mouse.rightButton.wasPressedThisFrame)
            {
                if (waypoints.Count > 0) waypoints.RemoveAt(waypoints.Count - 1);
                else Cancel();
            }
            if (overUi || !hovered.HasValue || !mouse.leftButton.wasPressedThisFrame) return;

            if (redeploying.IsValid) PlaceRedeploy(hovered.Value, projected);
            else if (armed.IsValid && !discarding) PickTarget(hovered.Value, snapshot, projected);
            else ClickBoard(hovered.Value, snapshot, projected);
        }

        private void ClickBoard(GridCoord c, DisplaySnapshot snapshot, ProjectedState projected)
        {
            if (IsMovable(selected, snapshot) && controllable)
            {
                if (waypoints.Count > 0 && waypoints[waypoints.Count - 1] == c)
                {
                    ConfirmMove(projected);
                    return;
                }

                if (PlanReach(projected).ContainsKey(c))
                {
                    waypoints.Add(c);
                    return;
                }
            }

            var unit = UnitAt(snapshot, c, includeExpectedDefeat: false);
            if (unit.IsValid)
            {
                Select(unit);
                return;
            }

            if (waypoints.Count > 0) hud.Toast("그 칸으로는 갈 수 없습니다");
            else Select(UnitId.None);
        }

        /// <summary>고른 유닛이 바뀌면 경유지를 지우고, 그 유닛을 화면 가운데로 (반경 약 10칸, CLAUDE.md 카메라 연출 기준).</summary>
        private void Select(UnitId unit, bool focus = true)
        {
            if (unit != selected) waypoints.Clear();
            selected = unit;
            if (focus && unit.IsValid && board.Unit(unit) is { } view && view.Visible) rig.Frame(view.Center, SelectRadius);
        }

        /// <summary>다음 경유지로 고를 수 있는 칸: 마지막 경유지(없으면 지금 칸)에서 남은 예산으로 닿아 멈출 수 있는 칸.</summary>
        private Dictionary<GridCoord, int> PlanReach(ProjectedState projected)
        {
            if (waypoints.Count == 0) return session.Move.Reachable(projected, selected);
            var sofar = session.Move.SuggestPathVia(projected, selected, waypoints);
            if (sofar == null)
            {
                waypoints.Clear();
                return session.Move.Reachable(projected, selected);
            }

            return session.Move.ReachableAfter(projected, selected, waypoints[waypoints.Count - 1], sofar.Count);
        }

        private void ConfirmMove(ProjectedState projected)
        {
            var path = session.Move.SuggestPathVia(projected, selected, waypoints);
            waypoints.Clear();
            if (path == null)
            {
                hud.Toast("그 경로로는 갈 수 없습니다");
                return;
            }

            session.Manager.Submit(MoveActionDefinition.Request(selected, Team.Player, path, session.Rules));
        }

        /// <summary>
        /// 턴 시작 카메라: 그 진영 유닛들의 가운데로 줌인 — 한 유닛만 멀면 가까운 쪽 무리의 가운데, 모두 흩어져 있으면 1번 유닛.
        /// 줌은 처음 기준(캐릭터 하나가 화면 세로의 약 1/4.5)보다 시야를 TurnZoomWiden 배 넓힌다 (2026-12-01 조정). '멀다' = 8칸 넘게 [임시값].
        /// 적 턴이면 화면 가운데에 가장 가까운 적 하나를 정해, 그 적의 이동을 따라가게 한다.
        /// </summary>
        private void FocusTeam(Team team)
        {
            var order = team == Team.Player ? built.Party : built.Enemies;
            var views = order.Select(board.Unit).Where(v => v != null && v.Visible).ToList();
            presenter.TrackedUnit = UnitId.None;
            if (views.Count == 0) return;
            var center = ClusterCenter(views.Select(v => v.Center).ToList(), 8f);
            float height = views.Average(v => v.ArtHeight);
            rig.Frame(center, Mathf.Max(4f, height * 4.5f / 2f) * TurnZoomWiden);
            if (team == Team.Enemy)
                presenter.TrackedUnit = views.OrderBy(v => Vector2.Distance(v.Center, center)).First().Id;
        }

        /// <summary>턴 시작 줌의 시야 배율 (1.5~2배 요청 → 1.75) [임시 연출값].</summary>
        private const float TurnZoomWiden = 1.75f;

        /// <summary>서로 far 안으로 이어지는 가장 큰 무리의 가운데. 같으면 앞 순서 유닛이 든 무리, 모두 혼자면 첫 유닛.</summary>
        private static Vector3 ClusterCenter(List<Vector3> points, float far)
        {
            var group = new int[points.Count];
            for (int i = 0; i < group.Length; i++) group[i] = i;
            int Find(int i) => group[i] == i ? i : group[i] = Find(group[i]);
            for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
                if (Vector2.Distance(points[i], points[j]) <= far) group[Find(j)] = Find(i);

            var best = Enumerable.Range(0, points.Count).GroupBy(Find)
                .OrderByDescending(g => g.Count()).ThenBy(g => g.Min()).First().ToList();
            var sum = Vector3.zero;
            foreach (int i in best) sum += points[i];
            return sum / best.Count;
        }

        private void OnCardClicked(CardId card)
        {
            // 적 턴 연출 중에는 카드를 고르지 않는다 (예상은 이미 다음 플레이어 턴이라 막지 않으면 예약된다)
            if (!controllable) return;
            var projected = session.Manager.Project(Team.Player);
            if (armed == card && discarding)
            {
                Disarm();
                return;
            }

            if (armed == card)
            {
                // 대상을 다 고른(대상 없는·자기 자신) 카드는 한 번 더 누르면 사용 확정, 아니면 고르기 취소
                if (!ConfirmArmed(projected)) Disarm();
                return;
            }

            if (armed.IsValid && PickHandCard(card, projected)) return;
            redeploying = UnitId.None;
            if (!session.TryGetCard(projected.State, card, out var action, out var caster)) return;
            armed = card;
            chosen.Clear();
            waypoints.Clear();
            if (caster.IsValid) Select(caster);
            AutoPickSelf(action, caster);
        }

        /// <summary>고른 카드가 대상을 다 갖췄으면(대상 없음·자기 자신) 사용을 확정한다. 확정했으면 true.</summary>
        private bool ConfirmArmed(ProjectedState projected)
        {
            if (!armed.IsValid || !session.TryGetCard(projected.State, armed, out var action, out var caster)) return false;
            if (chosen.Count < action.Card.Skill.Steps.Count) return false;
            SubmitCard(action, caster);
            return true;
        }

        /// <summary>'자기 자신' 단계는 고를 것이 하나뿐이라 바로 채운다.</summary>
        private void AutoPickSelf(CardActionDefinition action, UnitId caster)
        {
            var steps = action.Card.Skill.Steps;
            while (chosen.Count < steps.Count && steps[chosen.Count].Choice == TargetChoice.Unit &&
                   steps[chosen.Count].Relation == TeamRelation.Self && caster.IsValid)
                chosen.Add(TargetRef.ForUnit(caster));
        }

        /// <summary>
        /// 고른 카드의 지금 단계가 '패의 카드'면 클릭한 카드를 대상으로 고른다 (복제·큰 거 한 방). 대상으로 처리했으면 true.
        /// 이미 고른 카드를 다시 누르면 그 선택을 되돌린다.
        /// </summary>
        private bool PickHandCard(CardId card, ProjectedState projected)
        {
            if (!session.TryGetCard(projected.State, armed, out var action, out var caster)) return false;
            var steps = action.Card.Skill.Steps;
            if (chosen.Count >= steps.Count || steps[chosen.Count].Choice != TargetChoice.HandCard) return false;

            int already = chosen.FindIndex(t => t.Kind == TargetKind.Card && t.Card == card);
            if (already >= 0)
            {
                chosen.RemoveRange(already, chosen.Count - already);
                return true;
            }

            var trial = chosen.Append(TargetRef.ForCard(card)).ToList();
            var judgement = action.CheckPartial(projected, armed, caster, Team.Player, trial);
            if (!judgement.IsOk)
            {
                hud.Toast(judgement.Reason);
                return true;
            }

            chosen.Add(TargetRef.ForCard(card));
            AutoPickSelf(action, caster);
            if (chosen.Count >= steps.Count) SubmitCard(action, caster);
            return true;
        }

        /// <summary>고른 카드의 다음 단계 안내 (패의 카드 고르기, 줄 방향 고르기). 안내할 것이 없으면 null.</summary>
        private string TargetHint(ProjectedState projected)
        {
            if (redeploying.IsValid) return $"{built.Label(redeploying)}: 배치 칸을 클릭하세요   우클릭: 취소";
            if (discarding) return "이 카드를 버릴까요?  '버리기 확인'·X·Enter: 버리기   우클릭·Esc: 취소";
            if (!armed.IsValid || !session.TryGetCard(projected.State, armed, out var action, out _)) return null;
            var steps = action.Card.Skill.Steps;
            if (chosen.Count >= steps.Count) return $"{action.Card.Name}: 카드를 한 번 더 누르거나 Enter 로 사용   우클릭·Esc: 취소";
            var step = steps[chosen.Count];
            if (step.Choice == TargetChoice.HandCard)
            {
                int total = steps.Count(s => s.Choice == TargetChoice.HandCard);
                int picked = chosen.Count(t => t.Kind == TargetKind.Card);
                return $"패에서 카드를 고르세요 ({picked}/{total})   우클릭: 취소";
            }

            if (step.Range == RangeBasis.SameLineAsStep) return "같은 가로줄·세로줄의 칸을 클릭해 방향을 고르세요";
            return null;
        }

        private void PickTarget(GridCoord c, DisplaySnapshot snapshot, ProjectedState projected)
        {
            if (!session.TryGetCard(projected.State, armed, out var action, out var caster)) return;
            var steps = action.Card.Skill.Steps;
            if (chosen.Count >= steps.Count) return;
            var step = steps[chosen.Count];
            if (step.Choice == TargetChoice.HandCard)
            {
                hud.Toast("패에서 카드를 고르세요");
                return;
            }

            if (step.Choice == TargetChoice.Path)
            {
                var path = action.SuggestPath(projected, Team.Player, caster, chosen, c);
                if (path == null)
                {
                    hud.Toast("그 칸으로 가는 경로가 없습니다");
                    return;
                }

                chosen.AddRange(path.Select(TargetRef.ForTile));
                SubmitCard(action, caster);
                return;
            }

            string reason = null;
            foreach (var candidate in Candidates(step, c, snapshot))
            {
                var trial = chosen.Append(candidate).ToList();
                var judgement = action.CheckPartial(projected, armed, caster, Team.Player, trial);
                if (!judgement.IsOk)
                {
                    reason ??= judgement.Reason;
                    continue;
                }

                chosen.Add(candidate);
                AutoPickSelf(action, caster);
                if (chosen.Count >= steps.Count) SubmitCard(action, caster);
                return;
            }

            hud.Toast(reason ?? "고를 수 있는 대상이 아닙니다");
        }

        private void SubmitCard(CardActionDefinition action, UnitId caster)
        {
            session.Manager.Submit(CardActionDefinition.Request(action, armed, caster, Team.Player, chosen.ToList()));
            Disarm();
        }

        private void OnEndTurn()
        {
            if (!controllable) return;
            var result = session.Manager.EndTurn(Team.Player);
            if (result.Accepted) Disarm();
        }

        private void Cancel()
        {
            if (redeploying.IsValid) redeploying = UnitId.None;
            else if (armed.IsValid) Disarm();
            else Select(UnitId.None);
        }

        // ---------------- 재배치 (긴급 탈출 장치) ----------------

        private void OnRedeployClicked(UnitId unit)
        {
            if (!controllable) return;
            if (redeploying == unit)
            {
                redeploying = UnitId.None;
                return;
            }

            Disarm();
            waypoints.Clear();
            redeploying = unit;
        }

        private void PlaceRedeploy(GridCoord c, ProjectedState projected)
        {
            if (!session.Redeploy.Tiles(projected.State, redeploying).Contains(c))
            {
                hud.Toast("배치 칸을 고르세요");
                return;
            }

            var unit = redeploying;
            redeploying = UnitId.None;
            if (session.Manager.Submit(RedeployActionDefinition.Request(session.Redeploy, unit, c)).Accepted) Select(unit, focus: false);
        }

        /// <summary>격자 밖에 있는 살아 있는 아군 (회수됨) — 재배치 버튼.</summary>
        private List<(UnitId, string, bool, bool)> RedeployButtons(ProjectedState projected, bool playerTurn)
        {
            var list = new List<(UnitId, string, bool, bool)>();
            foreach (var id in built.Party)
                if (RedeployActionDefinition.IsRecalled(projected.State, id))
                    list.Add((id, built.Label(id), playerTurn && RedeployActionDefinition.CanRedeploy(projected.State, id, Team.Player),
                        id == redeploying));
            if (redeploying.IsValid && !list.Any(u => u.Item1 == redeploying && u.Item3)) redeploying = UnitId.None;
            return list;
        }

        private void Disarm()
        {
            armed = CardId.None;
            chosen.Clear();
            discarding = false;
        }

        /// <summary>
        /// 고른 카드 버리기 (2026-12-03 [임시]): 첫 번째는 확인 상태, 두 번째에 비용 없이 버린다. 사용이 아니라 재충전 대상도 아니다.
        /// </summary>
        private void OnDiscardClicked()
        {
            if (session.IsOver || !armed.IsValid) return;
            if (!discarding)
            {
                chosen.Clear();
                discarding = true;
                return;
            }

            var card = armed;
            Disarm();
            session.Manager.Submit(DiscardCardActionDefinition.Request(card));
        }

        private void CycleAlly(DisplaySnapshot snapshot)
        {
            var alive = built.Party.Where(id => snapshot.TryGetUnit(id, out var u) && !u.IsDefeated).ToList();
            if (alive.Count == 0) return;
            int index = alive.IndexOf(selected);
            Select(alive[(index + 1) % alive.Count]);
        }

        // ---------------- 후보 ----------------

        /// <summary>
        /// 이 칸에서 고를 수 있을지도 모르는 대상. 유닛은 예상 위치로 찾고, 예상에서만 쓰러진 적은 쓰러지기 직전 위치(현재 위치)로 찾는다
        /// (CLAUDE.md 예상 사망 대상). 실제로 고를 수 있는지는 CheckPartial 이 정한다.
        /// </summary>
        private static IEnumerable<TargetRef> Candidates(TargetStep step, GridCoord c, DisplaySnapshot snapshot)
        {
            if (step.PicksUnit)
            {
                var unit = UnitAt(snapshot, c, includeExpectedDefeat: true);
                if (unit.IsValid) yield return TargetRef.ForUnit(unit);
            }

            if (step.PicksMapObject)
                foreach (var o in snapshot.MapObjects)
                    if (!o.IsTrap && !o.ProjectedDestroyed && o.Position == c)
                        yield return TargetRef.ForMapObject(o.Id);

            if (step.Choice == TargetChoice.Tile) yield return TargetRef.ForTile(c);
        }

        private static UnitId UnitAt(DisplaySnapshot snapshot, GridCoord c, bool includeExpectedDefeat)
        {
            foreach (var u in snapshot.Units)
                if (!u.ProjectedDefeated && u.ProjectedPosition == c)
                    return u.Id;
            if (includeExpectedDefeat)
                foreach (var u in snapshot.Units)
                    if (!u.IsDefeated && u.ProjectedDefeated && u.Position == c)
                        return u.Id;
            return UnitId.None;
        }

        private bool IsMovable(UnitId unit, DisplaySnapshot snapshot) =>
            unit.IsValid && snapshot.TryGetUnit(unit, out var u) && u.Team == Team.Player && !u.ProjectedDefeated;

        private Dictionary<GridCoord, TileMark> Marks(DisplaySnapshot snapshot, ProjectedState projected)
        {
            var marks = new Dictionary<GridCoord, TileMark>();
            if (!controllable) return marks;

            if (redeploying.IsValid)
            {
                foreach (var c in session.Redeploy.Tiles(projected.State, redeploying)) marks[c] = TileMark.Target;
                return marks;
            }

            if (armed.IsValid) return WithAreaPreview(CardMarks(snapshot, projected), snapshot, projected);

            if (!IsMovable(selected, snapshot)) return marks;
            var reach = PlanReach(projected);
            foreach (var c in reach.Keys) marks[c] = TileMark.Reach;
            var planned = waypoints.ToList();
            if (hovered.HasValue && reach.ContainsKey(hovered.Value)) planned.Add(hovered.Value);
            // 경로는 점선(UpdateMovePreview)으로 그린다. 칸 표시는 경유지만.
            foreach (var c in waypoints) marks[c] = TileMark.Chosen;
            return marks;
        }

        /// <summary>고른 카드의 칸 표시: 고른 대상, 지금 단계의 거리 조건·고를 수 있는 대상.</summary>
        private Dictionary<GridCoord, TileMark> CardMarks(DisplaySnapshot snapshot, ProjectedState projected)
        {
            var marks = new Dictionary<GridCoord, TileMark>();
            if (discarding || !session.TryGetCard(projected.State, armed, out var action, out var caster)) return marks;
            var steps = action.Card.Skill.Steps;
            foreach (var t in chosen.Where(t => t.Kind == TargetKind.Unit))
                if (snapshot.TryGetUnit(t.Unit, out var u) && u.ProjectedPosition.HasValue) marks[u.ProjectedPosition.Value] = TileMark.Chosen;
            foreach (var t in chosen.Where(t => t.Kind == TargetKind.Tile)) marks[t.Coord] = TileMark.Chosen;
            if (chosen.Count >= steps.Count) return marks;

            var step = steps[chosen.Count];
            if (step.Choice == TargetChoice.HandCard) return marks;
            // 줄 방향 고르기: 가리키는 칸이 줄 위면 그 줄 전체를 칠한다 (기총 난사)
            if (step.Range == RangeBasis.SameLineAsStep && chosen.Count > step.FromStep && hovered.HasValue)
            {
                var origin = chosen[step.FromStep].Coord;
                var h = hovered.Value;
                if (h != origin && (h.X == origin.X || h.Y == origin.Y))
                {
                    for (int y = 0; y < board.Height; y++)
                    for (int x = 0; x < board.Width; x++)
                    {
                        var c = new GridCoord(x, y);
                        if (LineFixedDamageEffect.OnLine(origin, h, c)) marks[c] = TileMark.Target;
                    }

                    return marks;
                }
            }
            var range = action.StepRange(projected, Team.Player, caster, chosen);
            if (step.Choice == TargetChoice.Path)
            {
                foreach (var c in range) marks[c] = TileMark.Reach;
                if (hovered.HasValue && action.SuggestPath(projected, Team.Player, caster, chosen, hovered.Value) is { } path)
                    foreach (var c in path) marks[c] = TileMark.Path;
                return marks;
            }

            // 거리 제한이 없는 단계: 맵 전체 대신 유닛(과 벽)이 있는 칸만 칠한다 — 유닛을 고르는 단계는 고를 수 있는 대상만,
            // 타일을 고르는 단계(포격·기총 난사)는 아군·적 유닛의 칸. 타일 단계는 빈 칸도 그대로 고를 수 있다.
            if (step.Range == RangeBasis.None)
            {
                var spots = snapshot.Units.Where(u => !u.IsDefeated)
                    .Select(u => u.ProjectedDefeated ? u.Position : u.ProjectedPosition)
                    .Where(p => p.HasValue).Select(p => p.Value).ToList();
                if (step.PicksMapObject)
                    spots.AddRange(snapshot.MapObjects.Where(o => !o.IsTrap && !o.ProjectedDestroyed && o.Position.HasValue)
                        .Select(o => o.Position.Value));
                foreach (var c in spots.Distinct())
                {
                    if (step.Choice == TargetChoice.Tile)
                    {
                        marks[c] = TileMark.Target;
                        continue;
                    }

                    foreach (var candidate in Candidates(step, c, snapshot))
                        if (action.CheckPartial(projected, armed, caster, Team.Player, chosen.Append(candidate).ToList()).IsOk)
                        {
                            marks[c] = TileMark.Target;
                            break;
                        }
                }

                return marks;
            }

            foreach (var c in range)
            {
                marks[c] = TileMark.Range;
                foreach (var candidate in Candidates(step, c, snapshot))
                    if (action.CheckPartial(projected, armed, caster, Team.Player, chosen.Append(candidate).ToList()).IsOk)
                    {
                        marks[c] = TileMark.Target;
                        break;
                    }
            }

            return marks;
        }

        /// <summary>
        /// 범위 효과 미리보기 (포격 등, 2026-12-19 피드백): 범위 효과의 기준 칸을 고르는 단계에서 고를 수 있는 칸을 가리키면,
        /// 그 칸을 가운데로 맞을 N×N 칸을 칠하고 그 안에 (예상 위치로) 서 있는 유닛 칸은 진하게.
        /// 모양은 실행과 같은 TargetEvaluator.IsInAttackArea. 진영 조건은 따지지 않는다 — 포격처럼 아군도 맞는 카드가 있다.
        /// </summary>
        private Dictionary<GridCoord, TileMark> WithAreaPreview(Dictionary<GridCoord, TileMark> marks, DisplaySnapshot snapshot,
            ProjectedState projected)
        {
            if (discarding || !hovered.HasValue || !session.TryGetCard(projected.State, armed, out var action, out var caster)) return marks;
            var steps = action.Card.Skill.Steps;
            int index = chosen.Count;
            if (index >= steps.Count || steps[index].Choice != TargetChoice.Tile) return marks;
            int size = action.Card.Skill.Effects.OfType<AreaEffect>().Where(e => e.TileStep == index).Select(e => e.Size).DefaultIfEmpty(0).Max();
            var center = hovered.Value;
            if (size < 1 || !action.CheckPartial(projected, armed, caster, Team.Player, chosen.Append(TargetRef.ForTile(center)).ToList()).IsOk)
                return marks;

            var occupied = new HashSet<GridCoord>(snapshot.Units.Where(u => !u.ProjectedDefeated && u.ProjectedPosition.HasValue)
                .Select(u => u.ProjectedPosition.Value));
            for (int y = 0; y < board.Height; y++)
            for (int x = 0; x < board.Width; x++)
            {
                var c = new GridCoord(x, y);
                if (TargetEvaluator.IsInAttackArea(center, size, c)) marks[c] = occupied.Contains(c) ? TileMark.Target : TileMark.Area;
            }

            return marks;
        }

        /// <summary>
        /// 이동 예약 미리보기 (경유지를 찍고 확정 전): 출발 칸 → 경유지(→ 가리키는 칸) 점선, 마지막 경유지에 반투명 말(이동 애니메이션),
        /// 그 자리에서의 공격 범위 (적이 서 있을 칸은 진하게). 경유지가 없으면 가리키는 칸까지의 점선만.
        /// </summary>
        private void UpdateMovePreview(DisplaySnapshot snapshot, ProjectedState projected)
        {
            if (!controllable || armed.IsValid || !IsMovable(selected, snapshot) ||
                !snapshot.TryGetUnit(selected, out var unit) || !unit.ProjectedPosition.HasValue)
            {
                board.SetMovePreview(null, null, null, null);
                return;
            }

            var reach = PlanReach(projected);
            var planned = waypoints.ToList();
            if (hovered.HasValue && reach.ContainsKey(hovered.Value) && (planned.Count == 0 || planned[planned.Count - 1] != hovered.Value))
                planned.Add(hovered.Value);
            var start = unit.ProjectedPosition.Value;
            var path = planned.Count > 0 ? session.Move.SuggestPathVia(projected, selected, planned) : null;
            var points = new List<GridCoord> { start };
            if (path != null) points.AddRange(path.SkipWhile(c => c == start));

            if (waypoints.Count == 0)
            {
                board.SetMovePreview(points.Count > 1 ? points : null, null, null, null);
                return;
            }

            var destination = waypoints[waypoints.Count - 1];
            int size = session.Display.Detail(Team.Player, selected)?.AttackAreaSize ?? 1;
            var enemyTiles = new HashSet<GridCoord>(snapshot.Units
                .Where(u => u.Team == Team.Enemy && !u.ProjectedDefeated && u.ProjectedPosition.HasValue).Select(u => u.ProjectedPosition.Value));
            var area = new Dictionary<GridCoord, bool>();
            for (int y = 0; y < board.Height; y++)
            for (int x = 0; x < board.Width; x++)
            {
                var c = new GridCoord(x, y);
                if (c != destination && TargetEvaluator.IsInAttackArea(destination, size, c)) area[c] = enemyTiles.Contains(c);
            }

            // 점선은 가리키는 칸까지 이어 그리고, 반투명 말·공격 범위는 마지막 경유지(확정될 목적지)에 둔다
            board.SetMovePreview(points.Count > 1 ? points : null, board.Unit(selected), destination, area);
        }

        // ---------------- 화면 값 ----------------

        private void RefreshHud(DisplaySnapshot snapshot, ProjectedState projected, float dt)
        {
            var stage = built.Stage;
            // 턴 표시는 원본(화면에 반영된 턴) 기준 — 예상은 적 턴 연출 중에도 이미 다음 플레이어 턴이다
            var turn = session.Manager.Observe(Team.Player).State.Turn;
            var spKey = ResourceKey.ForTeam(ResourceKind.Sp, Team.Player);
            var sp = snapshot.GetResource(spKey);
            int defeated = built.Enemies.Count(id => snapshot.TryGetUnit(id, out var e) && e.IsDefeated);
            var goals = new List<string> { $"{GameText.ObjectiveEnemies} ({defeated}/{built.Enemies.Count})" };
            if (stage.TurnLimit > 0) goals.Add(GameText.ObjectiveTurns(stage.TurnLimit));
            goals.Add(GameText.ObjectiveSurvive);
            hud.SetObjectives(goals);
            hud.SetTurn(turn.TurnNumber, stage.TurnLimit, turn.ActiveTeam == Team.Player);
            hud.SetSp(sp.Available, stage.SpMax, SpAfterArmed(projected, sp.Available, stage.SpMax));
            hud.SetMoveHint(waypoints.Count > 0);

            bool playerTurn = controllable;
            hud.SetTargetHint(playerTurn ? TargetHint(projected) : null);
            hud.SetDiscard(playerTurn && armed.IsValid, discarding);
            hud.SetRedeploy(RedeployButtons(projected, playerTurn));
            hud.SetEndTurn(playerTurn, playerTurn ? "턴 종료" : "적 턴");
            hud.SetQueue(QueueLines());

            foreach (var view in board.Units)
            {
                view.SetSelected(view.Id == selected);
                view.SetStacks(session.Display.Detail(Team.Player, view.Id)?.StackGauges);
                hud.SetUnitLabel(view.Id, built.Label(view.Id), view.LabelAnchor, view.gameObject.activeSelf,
                    view.Team == Team.Player ? new Color(0.8f, 0.9f, 1f) : new Color(1f, 0.8f, 0.75f));
            }

            hud.SetUnitPanel(selected.IsValid ? UnitPanelOf(snapshot, selected) : null);

            handRefresh -= dt;
            if (handRefresh <= 0f)
            {
                handRefresh = 0.15f;
                hud.SetHand(HandCards(snapshot, projected, sp.Available, playerTurn));
            }

            if (session.IsOver && !presenter.IsPlaying && !hud.ResultShown)
            {
                var outcome = session.Manager.Outcome;
                hud.ShowResult(outcome.Result == StageResult.Victory ? "승리" : "패배", outcome.Reason);
            }
        }

        /// <summary>
        /// 고른 카드를 쓴 뒤의 예상 SP: 비용을 빼고, SP 회복 효과는 턴 최대치까지 더한다 (RestoreSpEffect 와 같은 상한).
        /// 고른 카드가 없거나 버리기 확인 중이면 null.
        /// </summary>
        private int? SpAfterArmed(ProjectedState projected, int available, int max)
        {
            if (!armed.IsValid || discarding || !session.TryGetCard(projected.State, armed, out var action, out var caster)) return null;
            int after = available - session.Display.CardSpCost(Team.Player, action, caster);
            int gain = action.Card.Skill.Effects.OfType<RestoreSpEffect>().Sum(e => e.Amount);
            return gain > 0 ? Math.Min(max, after + gain) : after;
        }

        private List<HandCard> HandCards(DisplaySnapshot snapshot, ProjectedState projected, int spAvailable, bool playerTurn)
        {
            var cards = new List<HandCard>();
            handOrder.Clear();
            var state = session.Manager.Observe(Team.Player).State;
            foreach (var id in session.Hand())
            {
                if (!session.TryGetCard(state, id, out var action, out var caster)) continue;
                built.CardAssets.TryGetValue(action.Card.Id, out var asset);
                int cost = session.Display.CardSpCost(Team.Player, action, caster);
                bool ownerAlive = !caster.IsValid || (snapshot.TryGetUnit(caster, out var owner) && !owner.ProjectedDefeated);
                long damage = action.Card.Skill.Effects.OfType<DamageEffect>().Any()
                    ? session.Display.CardDamage(Team.Player, action, caster)
                    : 0;

                string description = asset != null ? asset.Description : "";
                int baseCost = asset != null ? asset.SpCost : cost;
                cards.Add(new HandCard(id, action.Card.Name, cost, baseCost, damage, caster.IsValid ? built.Label(caster) : "공용", description,
                    asset != null ? asset.Art : null, playerTurn && ownerAlive && cost <= spAvailable,
                    id == armed || chosen.Any(t => t.Kind == TargetKind.Card && t.Card == id)));
                handOrder.Add(id);
            }

            return cards;
        }

        private IEnumerable<string> QueueLines()
        {
            var scheduler = session.Manager.Scheduler;
            foreach (var a in scheduler.PlayingGroup) yield return $"<color=#f3c04d>▶ {Describe(a)}</color>";
            foreach (var a in scheduler.Queued) yield return $"· {Describe(a)}";
        }

        private string Describe(ActionInstance a)
        {
            string actor = a.Args.Actor.IsValid ? built.Label(a.Args.Actor) + " " : "";
            string target = "";
            if (a.Definition.Category == ActionCategory.Move && a.Args.Targets.Count > 0)
                target = $" → {a.Args.Targets[a.Args.Targets.Count - 1].Coord}";
            else if (a.Args.Targets.Count > 0 && a.Args.Targets[0].Kind == TargetKind.Unit)
                target = $" → {built.Label(a.Args.Targets[0].Unit)}";
            return $"{actor}{a.Definition.Name}{target}";
        }

        /// <summary>왼쪽 아래 유닛 정보 칸의 값. 아군은 스탠딩 일러스트를 얼굴 기준으로 자르고, 적은 말 그림.</summary>
        private UnitPanel UnitPanelOf(DisplaySnapshot snapshot, UnitId id)
        {
            if (!snapshot.TryGetUnit(id, out var u)) return null;
            var detail = session.Display.Detail(Team.Player, id);
            if (detail == null) return null;
            built.UnitAssets.TryGetValue(id, out var asset);
            bool ally = u.Team == Team.Player;
            var panel = new UnitPanel
            {
                Name = built.Label(id),
                Ally = ally,
                Hp = u.Hp,
                ProjectedHp = u.ProjectedHp,
                MaxHp = u.MaxHp,
                Attack = detail.Attack,
                Defense = detail.Defense,
                Move = ally ? detail.MoveCountLeft > 0 ? detail.MoveLeft.ToString() : "0" : asset != null ? asset.MoveTiles.ToString() : "-",
                Standing = asset != null && asset.Portrait != null,
                Portrait = asset == null ? null : asset.Portrait != null ? asset.Portrait : asset.BoardSprite,
                Face = asset != null ? asset.PortraitFace : Vector2.one * 0.5f,
                FaceSize = asset != null ? asset.PortraitFaceSize : 0.1f,
                PassiveUnknown = !ally && detail.PassiveIds.Count == 0,
            };
            panel.Passives.AddRange(detail.PassiveIds.Select(p => (GameText.Passive(p), GameText.PassiveDescription(p))));
            panel.PassiveIds.AddRange(detail.PassiveIds);
            foreach (var g in detail.StackGauges)
                panel.Stacks.Add((g.FromPassive ? GameText.Passive(g.Id) : GameText.Status(g.Id, session.Manager.Passives), g.Stacks, g.Max,
                    GameText.StackColor(g.Id)));
            foreach (var s in detail.Statuses)
            {
                string statusName = GameText.Status(s.StatusId, session.Manager.Passives);
                if (s.Amount > Fixed.Zero) statusName += $" {session.Manager.Rules.Numbers.ToDisplay(s.Amount)}";
                panel.Statuses.Add((statusName, StatusKind(s.StatusId), s.RemainingTurns, s.Stacks));
            }
            panel.Shield = u.Shield;
            return panel;
        }

        /// <summary>상태 아이콘 종류: 능력치를 올리는 기간 효과는 공격·방어·이동, 그 밖(약화·중독·재사용 대기 등)은 debuff 칸.</summary>
        private string StatusKind(string statusId)
        {
            if (session.Manager.Passives.TryGetStatus(statusId, out var guard) && (guard is ShieldStatus || guard is CounterStatus)) return "defense";
            if (!session.Manager.Passives.TryGetStatus(statusId, out var behavior) || behavior.IsDebuff ||
                !(behavior is StatModifierStatus m) || m.IsMarker) return "debuff";
            return m.Stat == StatKind.Defense ? "defense" : m.Stat == StatKind.MoveBudget ? "move" : "attack";
        }

        private void OnDestroy()
        {
            if (hud != null) Destroy(hud.gameObject);
        }
    }
}
