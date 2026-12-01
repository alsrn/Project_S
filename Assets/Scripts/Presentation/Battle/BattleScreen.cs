using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Display;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Playback;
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
    }

    /// <summary>
    /// 전투 화면 하나 (1.2 의 '전투' 단계). 입력을 받아 요청을 만들고, 표시 창구 값으로 전장·UI 를 그린다.
    ///
    /// 조작:
    /// - 아군 말 클릭 = 선택. 파란 칸 = 갈 수 있는 칸 (예상 장부 기준, 8.1). 칸에 마우스를 올리면 경로가 보이고, 클릭하면 그 경로로 이동 요청.
    /// - 카드 클릭 = 카드 고르기. 주황 칸 = 거리 조건, 빨간 칸 = 고를 수 있는 대상. 대상을 다 고르면 바로 요청한다 (4.6).
    ///   '자기 자신' 단계는 자동으로 고른다. 경로 단계는 목적지를 클릭한다.
    /// - 오른쪽 클릭·Esc = 카드 취소 / 선택 해제. Tab = 다음 아군. 적 말 클릭 = 정보 보기.
    /// - 요청은 Queue 에 쌓인다. 앞 행동이 재생되는 동안에도 다음 행동을 예약할 수 있다 (4.5 의 이동 연출 중 이동 거부 정책은 그대로).
    ///
    /// 규칙 판정은 하지 않는다. 후보 표시는 행동 정의의 후보 표시 함수(예상 장부)를 쓰고, 승인 여부는 ActionManager 가 정한다.
    /// </summary>
    public sealed class BattleScreen : MonoBehaviour
    {
        /// <summary>전투가 끝나고 플레이어가 결과 화면에서 '결산'을 눌렀다. 발견 기록은 Session.Manager 에서 읽어 저장한다 (6.2, 6.3).</summary>
        public event Action<BattleScreen, BattleReport> Finished;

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
            hud.SetQueueVisible(showQueue);

            var log = new UnityBattleLog();
            presenter = new BoardPresenter(board, hud, built, rig.Shake);
            watchdog = new BoundaryWatchdog(presenter, log) { MaxSeconds = 15f };
            session = new BattleSession(built, watchdog, log);
            session.Manager.RequestRejected += n =>
            {
                if (n.Request.Args.Source == ActionSource.Player) hud.Toast(n.Reason);
            };

            rig.Fit(built.Stage.Width, built.Stage.Height);

            selected = built.Party.FirstOrDefault();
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

            if (armed.IsValid && !session.Hand().Contains(armed)) Disarm();
            if (selected.IsValid && snapshot.TryGetUnit(selected, out var sel) && sel.IsDefeated) selected = UnitId.None;

            if (!session.IsOver) HandleInput(snapshot, projected);
            board.SetMarks(session.IsOver ? null : Marks(snapshot, projected));

            RefreshHud(snapshot, projected, dt);
        }

        // ---------------- 입력 ----------------

        private void HandleInput(DisplaySnapshot snapshot, ProjectedState projected)
        {
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) Cancel();
                if (keyboard.tabKey.wasPressedThisFrame) CycleAlly(snapshot);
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
            if (mouse.rightButton.wasPressedThisFrame) Cancel();
            if (overUi || !hovered.HasValue || !mouse.leftButton.wasPressedThisFrame) return;

            if (armed.IsValid) PickTarget(hovered.Value, snapshot, projected);
            else ClickBoard(hovered.Value, snapshot, projected);
        }

        private void ClickBoard(GridCoord c, DisplaySnapshot snapshot, ProjectedState projected)
        {
            var unit = UnitAt(snapshot, c, includeExpectedDefeat: false);
            if (unit.IsValid)
            {
                selected = unit;
                return;
            }

            if (IsMovable(selected, snapshot) && session.IsPlayerTurn(projected))
            {
                var path = session.Move.SuggestPath(projected, selected, c);
                if (path != null && session.Move.Reachable(projected, selected).ContainsKey(c))
                {
                    session.Manager.Submit(MoveActionDefinition.Request(selected, Team.Player, path, session.Rules));
                    return;
                }
            }

            selected = UnitId.None;
        }

        private void OnCardClicked(CardId card)
        {
            if (session.IsOver) return;
            if (armed == card)
            {
                Disarm();
                return;
            }

            var projected = session.Manager.Project(Team.Player);
            if (!session.TryGetCard(projected.State, card, out var action, out var caster)) return;
            armed = card;
            chosen.Clear();
            if (caster.IsValid) selected = caster;
            AutoPickSelf(action, caster);
            if (chosen.Count >= action.Card.Skill.Steps.Count) SubmitCard(action, caster);
        }

        /// <summary>'자기 자신' 단계는 고를 것이 하나뿐이라 바로 채운다.</summary>
        private void AutoPickSelf(CardActionDefinition action, UnitId caster)
        {
            var steps = action.Card.Skill.Steps;
            while (chosen.Count < steps.Count && steps[chosen.Count].Choice == TargetChoice.Unit &&
                   steps[chosen.Count].Relation == TeamRelation.Self && caster.IsValid)
                chosen.Add(TargetRef.ForUnit(caster));
        }

        private void PickTarget(GridCoord c, DisplaySnapshot snapshot, ProjectedState projected)
        {
            if (!session.TryGetCard(projected.State, armed, out var action, out var caster)) return;
            var steps = action.Card.Skill.Steps;
            if (chosen.Count >= steps.Count) return;
            var step = steps[chosen.Count];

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
            if (session.IsOver) return;
            var result = session.Manager.EndTurn(Team.Player);
            if (result.Accepted) Disarm();
        }

        private void Cancel()
        {
            if (armed.IsValid) Disarm();
            else selected = UnitId.None;
        }

        private void Disarm()
        {
            armed = CardId.None;
            chosen.Clear();
        }

        private void CycleAlly(DisplaySnapshot snapshot)
        {
            var alive = built.Party.Where(id => snapshot.TryGetUnit(id, out var u) && !u.IsDefeated).ToList();
            if (alive.Count == 0) return;
            int index = alive.IndexOf(selected);
            selected = alive[(index + 1) % alive.Count];
            if (board.Unit(selected) is { } view) rig.Focus(view.WorldPosition);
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
            if (!session.IsPlayerTurn(projected)) return marks;

            if (armed.IsValid)
            {
                if (!session.TryGetCard(projected.State, armed, out var action, out var caster)) return marks;
                var steps = action.Card.Skill.Steps;
                foreach (var t in chosen.Where(t => t.Kind == TargetKind.Unit))
                    if (snapshot.TryGetUnit(t.Unit, out var u) && u.ProjectedPosition.HasValue) marks[u.ProjectedPosition.Value] = TileMark.Chosen;
                if (chosen.Count >= steps.Count) return marks;

                var step = steps[chosen.Count];
                var range = action.StepRange(projected, Team.Player, caster, chosen);
                if (step.Choice == TargetChoice.Path)
                {
                    foreach (var c in range) marks[c] = TileMark.Reach;
                    if (hovered.HasValue && action.SuggestPath(projected, Team.Player, caster, chosen, hovered.Value) is { } path)
                        foreach (var c in path) marks[c] = TileMark.Path;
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

            if (!IsMovable(selected, snapshot)) return marks;
            var reach = session.Move.Reachable(projected, selected);
            foreach (var c in reach.Keys) marks[c] = TileMark.Reach;
            if (hovered.HasValue && reach.ContainsKey(hovered.Value))
            {
                var path = session.Move.SuggestPath(projected, selected, hovered.Value);
                if (path != null)
                    foreach (var c in path) marks[c] = TileMark.Path;
            }

            return marks;
        }

        // ---------------- 화면 값 ----------------

        private void RefreshHud(DisplaySnapshot snapshot, ProjectedState projected, float dt)
        {
            var stage = built.Stage;
            var turn = projected.State.Turn;
            var spKey = ResourceKey.ForTeam(ResourceKind.Sp, Team.Player);
            var sp = snapshot.GetResource(spKey);
            string limit = stage.TurnLimit > 0 ? $" / {stage.TurnLimit}" : "";
            hud.SetTop($"<size=28><b>{stage.DisplayName}</b></size>\n<color=#a0a6b0>{stage.Mission}</color>",
                $"턴 {turn.TurnNumber}{limit} · {(turn.ActiveTeam == Team.Player ? "플레이어 턴" : "적 턴")}",
                $"SP {sp.Available} / {stage.SpMax}");

            bool playerTurn = session.IsPlayerTurn(projected) && !session.IsOver;
            hud.SetEndTurn(playerTurn, playerTurn ? "턴 종료" : "적 턴");
            hud.SetQueue(QueueLines());

            foreach (var view in board.Units)
            {
                view.SetSelected(view.Id == selected);
                hud.SetUnitLabel(view.Id, built.Label(view.Id), view.WorldPosition, view.gameObject.activeSelf,
                    view.Team == Team.Player ? new Color(0.8f, 0.9f, 1f) : new Color(1f, 0.8f, 0.75f));
            }

            built.UnitAssets.TryGetValue(selected, out var selectedAsset);
            hud.SetUnitInfo(selected.IsValid ? UnitInfo(snapshot, selected) : null, selectedAsset != null ? selectedAsset.BoardSprite : null);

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

        private List<HandCard> HandCards(DisplaySnapshot snapshot, ProjectedState projected, int spAvailable, bool playerTurn)
        {
            var cards = new List<HandCard>();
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

                var detail = new StringBuilder();
                if (damage > 0) detail.Append($"피해 {damage}\n");
                if (asset != null && !string.IsNullOrEmpty(asset.Description)) detail.Append(asset.Description);
                cards.Add(new HandCard(id, action.Card.Name, cost, caster.IsValid ? built.Label(caster) : "공용", detail.ToString(),
                    asset != null ? asset.Art : null, playerTurn && ownerAlive && cost <= spAvailable, id == armed));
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

        private string UnitInfo(DisplaySnapshot snapshot, UnitId id)
        {
            if (!snapshot.TryGetUnit(id, out var u)) return null;
            var detail = session.Display.Detail(Team.Player, id);
            if (detail == null) return null;

            var sb = new StringBuilder();
            sb.Append($"<size=22><b>{built.Label(id)}</b></size>  <color=#a0a6b0>{(u.Team == Team.Player ? "아군" : "적")}</color>\n");
            sb.Append($"HP {u.Hp} / {u.MaxHp}");
            if (u.ProjectedHp != u.Hp) sb.Append($"  <color=#f3c04d>(예상 {u.ProjectedHp})</color>");
            sb.Append($"\n공격력 {detail.Attack}   방어력 {detail.Defense}\n");
            sb.Append($"공격 범위 {detail.AttackAreaSize}×{detail.AttackAreaSize}");
            if (u.Team == Team.Player) sb.Append($"   이동 {detail.MoveLeft}칸{(detail.MoveCountLeft > 0 ? "" : " (이동 끝)")}");
            sb.Append('\n');
            if (detail.PassiveIds.Count > 0) sb.Append($"패시브: {string.Join(", ", detail.PassiveIds.Select(GameText.Passive))}\n");
            else if (u.Team == Team.Enemy) sb.Append("<color=#8a8f99>패시브: ?</color>\n");
            if (detail.Statuses.Count > 0)
                sb.Append("상태: " + string.Join(", ", detail.Statuses.Select(s =>
                    $"{GameText.Status(s.StatusId, session.Manager.Passives)}{(s.Stacks > 1 ? $"×{s.Stacks}" : "")}({s.RemainingTurns}턴)")));
            return sb.ToString();
        }

        private void OnDestroy()
        {
            if (hud != null) Destroy(hud.gameObject);
        }
    }
}
