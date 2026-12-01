using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Presentation.Definitions;

namespace ProjectS.Presentation.Debugging
{
    /// <summary>디버그 패널이 띄우는 전장 하나: 초기화된 장부 + 화면에 필요한 이름표·선택 가능한 유닛·카드 정의.</summary>
    internal sealed class DebugArena
    {
        public string Title;
        public BattleState State;
        public BattleRules Rules = BattleRules.Default;
        public PassiveCatalog Passives = PassiveCatalog.Empty;
        public IRandomSource Random = new SeededRandom(1);
        public readonly Dictionary<UnitId, string> Labels = new Dictionary<UnitId, string>();
        public UnitId[] Selectable = Array.Empty<UnitId>();

        /// <summary>카드 버튼에 '이 대상에게 쓰면 몇 피해'를 띄울 유닛.</summary>
        public UnitId CardTarget;

        public readonly List<CardDefinition> Cards = new List<CardDefinition>();

        /// <summary>적 턴에 임시 적 AI 를 돌릴지. 사례 전장은 끈다 — 사례가 적 요청을 직접 넣는다.</summary>
        public bool EnemyAI = true;
    }

    /// <summary>사례 전장을 짧게 만드는 도우미. 유닛은 모두 이동 4칸·공격 범위 3×3 [임시값].</summary>
    internal sealed class ArenaBuilder
    {
        private readonly DebugArena arena = new DebugArena();
        private readonly List<UnitId> allies = new List<UnitId>();
        public readonly BattleSetup Setup;

        public ArenaBuilder(string title, int width, int height)
        {
            arena.Title = title;
            Setup = new BattleSetup(width, height);
        }

        public UnitId Ally(string label, int x, int y, int hp = 10, int attack = 3, params string[] passives)
        {
            var id = Setup.AddUnit("ally", Team.Player, UnitDefinitionAsset.DefaultStats(hp, attack, 0), new GridCoord(x, y), passives);
            arena.Labels[id] = label;
            allies.Add(id);
            return id;
        }

        public UnitId Enemy(string label, int x, int y, int hp = 20, params string[] passives)
        {
            var id = Setup.AddUnit("enemy", Team.Enemy, UnitDefinitionAsset.DefaultStats(hp, 3, 0), new GridCoord(x, y), passives);
            arena.Labels[id] = label;
            if (!arena.CardTarget.IsValid) arena.CardTarget = id;
            return id;
        }

        public CardId Card(CardDefinition definition, UnitId owner)
        {
            if (arena.Cards.All(c => c.Id != definition.Id)) arena.Cards.Add(definition);
            return Setup.AddCard(definition.Id, owner, CardZone.Hand);
        }

        public DebugArena Build(PassiveCatalog passives = null, IRandomSource random = null, Team turn = Team.Player, int sp = 10)
        {
            Setup.SetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player), sp);
            Setup.SetTurn(turn, 1);
            arena.Passives = passives ?? PassiveCatalog.Empty;
            arena.Random = random ?? new SeededRandom(1);
            arena.State = Setup.Build(arena.Passives, arena.Rules.Numbers);
            arena.Selectable = allies.ToArray();
            arena.EnemyAI = false;
            return arena;
        }
    }

    internal enum CheckState
    {
        Waiting,
        Pass,
        Fail,
    }

    /// <summary>점검표의 한 줄 (설계서 13장 '검증 포인트'). 한 번 실패하면 실패로 남는다. 정식 판정은 EditMode 테스트(ScenarioTests)다.</summary>
    internal sealed class ScenarioCheck
    {
        public string Label { get; }
        public CheckState State { get; private set; }
        public string Detail { get; private set; }

        public ScenarioCheck(string label)
        {
            Label = label;
        }

        public void Pass(string detail = null)
        {
            if (State != CheckState.Waiting) return;
            State = CheckState.Pass;
            Detail = detail;
        }

        public void Fail(string detail)
        {
            if (State == CheckState.Fail) return;
            State = CheckState.Fail;
            Detail = detail;
        }

        public void Expect(bool ok, string failDetail, string passDetail = null)
        {
            if (ok) Pass(passDetail);
            else Fail(failDetail);
        }
    }

    /// <summary>사례 하나가 실행되는 동안 패널이 건네주는 것. 사례는 이것으로만 요청을 넣고 장부를 본다 (관측·예상 장부, Queue).</summary>
    internal sealed class ScenarioRun
    {
        private readonly Action<string> log;

        public ActionManager Manager { get; }
        public IReadOnlyDictionary<UnitId, string> Labels { get; }

        /// <summary>지금이 몇 번째 Update 인지. '같은 경계에서 한 번에' 같은 점검에 쓴다.</summary>
        public int Frame { get; internal set; }

        public ScenarioRun(ActionManager manager, IReadOnlyDictionary<UnitId, string> labels, Action<string> log)
        {
            Manager = manager;
            Labels = labels;
            this.log = log;
        }

        public BattleState Seen => Manager.Observe(Team.Player).State;
        public BattleState Projected => Manager.Project(Team.Player).State;

        public CardActionDefinition CardAction(CardDefinition card) => new CardActionDefinition(card, Manager.Rules, Manager.Passives);

        /// <summary>요청을 넣고 승인되면 Queue 의 행동을 돌려준다. 결과는 로그에 남긴다.</summary>
        public ActionInstance Submit(ActionRequest request, string what)
        {
            var result = Manager.Submit(request);
            Log(result.Accepted ? $"사례: {what} 승인" : $"사례: {what} 거부 — {result.Reason}");
            return result.Accepted ? Manager.Scheduler.Queued.FirstOrDefault(a => a.Id == result.Id) : null;
        }

        public SubmitResult TrySubmit(ActionRequest request, string what)
        {
            var result = Manager.Submit(request);
            Log(result.Accepted ? $"사례: {what} 승인" : $"사례: {what} 거부 — {result.Reason}");
            return result;
        }

        public void Log(string message) => log(message);

        public GridCoord? Position(BattleState state, UnitId unit) =>
            state.Grid.TryGetPosition(unit, out var c) ? c : (GridCoord?)null;
    }

    /// <summary>
    /// 설계서 13장 사례 하나 (부록 A-11). 버튼을 누를 때마다 새로 만든다 — 유닛 ID 와 점검 결과는 이 실행에만 속한다
    /// (화면 쪽 기록이지 전투 상태가 아니다).
    /// Build 로 전장을 깔고, Prepare 로 사례의 앞부분 요청을 넣는다. 그 뒤는 Queue 정지 상태에서 '다음 행동 실행'으로 따라간다.
    /// </summary>
    internal abstract class DebugScenario
    {
        private readonly List<ScenarioCheck> checks = new List<ScenarioCheck>();

        public abstract string Key { get; }
        public abstract string Title { get; }
        public abstract string Guide { get; }
        public IReadOnlyList<ScenarioCheck> Checks => checks;

        public abstract DebugArena Build(ScenarioInputs inputs);
        public abstract void Prepare(ScenarioRun run);

        /// <summary>매 Update 뒤에 부른다 (재생 중 불변 조건, 재생 중 입력 등).</summary>
        public virtual void OnFrame(ScenarioRun run) { }

        /// <summary>행동 하나가 끝나 원본에 반영된 직후 (필수 연출 경계).</summary>
        public virtual void OnFinished(ScenarioRun run, ActionFinishedNotice notice) { }

        protected ScenarioCheck Check(string label)
        {
            var check = new ScenarioCheck(label);
            checks.Add(check);
            return check;
        }

        protected static CardDefinition BasicCard(int sp = 0) =>
            new CardDefinition("basic", "기본 공격", sp, Fixed.FromPercent(100));
    }

    /// <summary>앞선 전투에서 넘겨받는 것 (사례 G 의 '다음 시도').</summary>
    internal sealed class ScenarioInputs
    {
        public IReadOnlyList<PassiveDiscoveryKey> PreviousPassiveDiscoveries = Array.Empty<PassiveDiscoveryKey>();
    }

    internal static class DebugScenarios
    {
        public static readonly Func<DebugScenario>[] All =
        {
            () => new ScenarioA(),
            () => new ScenarioB(),
            () => new ScenarioC(),
            () => new ScenarioD(),
            () => new ScenarioE(),
            () => new ScenarioF(),
            () => new ScenarioG(false),
            () => new ScenarioG(true),
        };

        public static readonly string[] Keys = All.Select(f => f().Key).ToArray();
    }

    // ---------------- 디버그 대역 (실제 게임 규칙이 아니다) ----------------

    /// <summary>치명타 대역 (사례 C): 확률로 같은 대상에게 추가 피해. 추가 피해는 공격자 없는 피해라 다시 반응하지 않는다.</summary>
    internal sealed class DebugCritPassive : PassiveBehavior
    {
        public const string PassiveId = "debug-crit";
        private static readonly Fixed Chance = Fixed.FromPercent(50);
        private static readonly Fixed Bonus = Fixed.FromInt(3);

        public override string Id => PassiveId;

        public override void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent damage)
        {
            if (damage.Attacker != owner || !ctx.Random.Roll(Chance)) return;
            UnitState.ApplyDamage(ctx, damage.Target, Bonus, new DamageInfo(UnitId.None));
        }
    }

    /// <summary>가시 (사례 G, 설계서 13.7 의 설명용 예시): 피해를 받은 후 공격자에게 2 피해.</summary>
    internal sealed class DebugThornsPassive : PassiveBehavior
    {
        public const string PassiveId = "debug-thorns";
        private static readonly Fixed Damage = Fixed.FromInt(2);

        public override string Id => PassiveId;

        public override void AfterDamageTaken(RuleContext ctx, UnitId owner, DamageEvent e)
        {
            if (e.Target != owner || !e.Attacker.IsValid) return;
            UnitState.ApplyDamage(ctx, e.Attacker, Damage, new DamageInfo(owner));
        }
    }

    /// <summary>실제 계산의 확률 판정이 언제나 성공하는 무작위 (사례 C). 예상 계산은 따로 확률 미발동 기준이다 (5.2).</summary>
    internal sealed class AlwaysSucceedRandom : IRandomSource
    {
        public bool Roll(Fixed chance) => chance > Fixed.Zero;
        public int Range(int maxExclusive) => 0;
    }

    // ---------------- 사례 ----------------

    /// <summary>13.1 벽을 공격하고 그 너머로 이동.</summary>
    internal sealed class ScenarioA : DebugScenario
    {
        private UnitId a;
        private MapObjectId wall;
        private ActionInstance attack, walk;
        private readonly GridCoord goal = new GridCoord(3, 1);
        private ScenarioCheck projectedBreak, beyondAccepted, reserved, untilBoundary, revalidated;

        public override string Key => "A";
        public override string Title => "사례 A — 벽을 공격하고 그 너머로 이동 (13.1)";
        public override string Guide =>
            "A1 이 앞의 벽(HP 3)을 기본 공격(3)으로 부수는 예약을 하고, 이어서 벽 칸을 지나 너머로 가는 이동을 예약해 두었다.\n" +
            "격자의 벽은 예상으로 '→×', A1 의 예상 위치는 (A1) 로 보인다. '다음 행동 실행'을 두 번 눌러 공격 → 이동 순서로 따라간다.";

        public override DebugArena Build(ScenarioInputs inputs)
        {
            var b = new ArenaBuilder(Title, 5, 3);
            a = b.Ally("A1", 0, 1);
            b.Enemy("E", 4, 2);
            wall = b.Setup.AddMapObject("wall", Fixed.FromInt(3), new GridCoord(1, 1));
            b.Setup.AddMapObject("wall", Fixed.FromInt(99), new GridCoord(1, 0));
            b.Setup.AddMapObject("wall", Fixed.FromInt(99), new GridCoord(1, 2));
            b.Card(BasicCard(), a);
            projectedBreak = Check("예상 장부: 벽 파괴와 점유 해제");
            beyondAccepted = Check("벽 너머 이동의 최초 Validate 는 예상 장부 기준 → 승인");
            reserved = Check("이동 Commit: 이동 예산 3칸 예약");
            untilBoundary = Check("원본의 벽은 공격의 필수 연출 경계 전까지 그대로");
            revalidated = Check("이동 차례에 원본으로 Revalidate → 벽 너머 도착");
            return b.Build();
        }

        public override void Prepare(ScenarioRun run)
        {
            var card = run.Seen.Cards.Zone(CardZone.Hand).First();
            attack = run.Submit(CardActionDefinition.Request(run.CardAction(BasicCard()), card, a, Team.Player,
                TargetRef.ForMapObject(wall)), "A1 벽 공격");

            var p = run.Projected;
            projectedBreak.Expect(p.MapObjects.Get(wall).IsDestroyed && p.Grid.GetOccupant(new GridCoord(1, 1)).IsEmpty,
                "예상 장부에서 벽이 남아 있다");

            walk = run.Submit(MoveActionDefinition.Request(a, Team.Player,
                new[] { new GridCoord(1, 1), new GridCoord(2, 1), goal }, run.Manager.Rules), "A1 벽 너머 이동");
            beyondAccepted.Expect(walk != null, "이동이 거부됐다");
            reserved.Expect(run.Seen.Resources.Get(ResourceKey.ForUnit(ResourceKind.MoveBudget, a)).Reserved == 3, "예약량이 3 이 아니다");
        }

        public override void OnFrame(ScenarioRun run)
        {
            if (attack != null && !attack.IsFinished && run.Seen.MapObjects.Get(wall).IsDestroyed)
                untilBoundary.Fail("경계 전에 원본 벽이 파괴됐다");
        }

        public override void OnFinished(ScenarioRun run, ActionFinishedNotice n)
        {
            if (n.Action == attack) untilBoundary.Expect(run.Seen.MapObjects.Get(wall).IsDestroyed, "공격 반영 뒤에도 벽이 남아 있다");
            if (n.Action == walk)
                revalidated.Expect(n.Action.Status == ActionStatus.Completed && run.Position(run.Seen, a) == goal,
                    $"이동 {n.Action.Status} ({n.Action.Reason})");
        }
    }

    /// <summary>13.2 이동 중 덫 발동.</summary>
    internal sealed class ScenarioB : DebugScenario
    {
        private UnitId a;
        private MapObjectId trap;
        private ActionInstance walk, followUp;
        private ScenarioCheck projectedNoTrap, followAccepted, hiddenUntilBoundary, atOnce, nowVisible;

        public override string Key => "B";
        public override string Title => "사례 B — 이동 중 덫 발동 (13.2)";
        public override string Guide =>
            "A1 이 오른쪽으로 3칸 가는 이동과, 도착 위치에서 E 를 치는 카드를 예약해 두었다. 경로 가운데 칸에 숨겨진 덫이 있다.\n" +
            "미리보기에는 덫이 없어 A1 이 끝까지 간다고 예상한다. '다음 행동 실행'을 눌러 이동 연출이 끝나는 순간을 본다.";

        public override DebugArena Build(ScenarioInputs inputs)
        {
            var b = new ArenaBuilder(Title, 5, 3);
            a = b.Ally("A1", 0, 1);
            b.Enemy("E", 4, 2);
            trap = b.Setup.AddTrap(new GridCoord(2, 1));
            b.Card(BasicCard(), a);
            projectedNoTrap = Check("예상 장부에서 덫은 발동하지 않는다 (목적지 도착 예상)");
            followAccepted = Check("후속 카드는 예상 위치 기준으로 승인");
            hiddenUntilBoundary = Check("덫 연출 전에는 관측 장부·Queue 어디에도 덫이 드러나지 않는다");
            atOnce = Check("경계에서 한 번에: 덫 칸에서 멈춤, 예산 0, 덫 발견, 후속 취소");
            nowVisible = Check("다시 계산한 관측 장부에 덫이 보인다");
            return b.Build();
        }

        public override void Prepare(ScenarioRun run)
        {
            walk = run.Submit(MoveActionDefinition.Request(a, Team.Player,
                new[] { new GridCoord(1, 1), new GridCoord(2, 1), new GridCoord(3, 1) }, run.Manager.Rules), "A1 이동 3칸");
            projectedNoTrap.Expect(run.Position(run.Projected, a) == new GridCoord(3, 1), "예상 위치가 목적지가 아니다");

            var card = run.Seen.Cards.Zone(CardZone.Hand).First();
            followUp = run.Submit(CardActionDefinition.Request(run.CardAction(BasicCard()), card, a, Team.Player,
                run.Labels.First(p => p.Value == "E").Key), "A1 → E 카드");
            followAccepted.Expect(followUp != null, "후속 카드가 거부됐다");
        }

        public override void OnFrame(ScenarioRun run)
        {
            if (walk == null || walk.IsFinished) return;
            if (run.Seen.MapObjects.TryGet(trap, out _)) hiddenUntilBoundary.Fail("경계 전에 관측 장부에 덫이 보인다");
            if (followUp != null && followUp.Status != ActionStatus.Queued) hiddenUntilBoundary.Fail("경계 전에 후속 카드가 취소됐다");
        }

        public override void OnFinished(ScenarioRun run, ActionFinishedNotice n)
        {
            if (n.Action != walk) return;
            hiddenUntilBoundary.Pass();
            var seen = run.Seen;
            bool stopped = run.Position(seen, a) == new GridCoord(2, 1);
            bool budgetZero = ResourceSystem.Available(seen, ResourceKey.ForUnit(ResourceKind.MoveBudget, a)) == 0;
            bool discovered = n.AppliedChanges.OfType<MapObjectDiscovered>().Any();
            bool cancelled = n.Cancelled.Contains(followUp);
            atOnce.Expect(stopped && budgetZero && discovered && cancelled,
                $"멈춤 {stopped}, 예산 0 {budgetZero}, 발견 {discovered}, 후속 취소 {cancelled}");
            nowVisible.Expect(seen.MapObjects.TryGet(trap, out _), "관측 장부에 덫이 없다");
        }
    }

    /// <summary>13.3 예상보다 강한 치명타.</summary>
    internal sealed class ScenarioC : DebugScenario
    {
        private UnitId e;
        private ActionInstance first, followUp, other;
        private ScenarioCheck projectedNoCrit, followAccepted, critKills, followFails, otherKept;

        public override string Key => "C";
        public override string Title => "사례 C — 예상보다 강한 치명타 (13.3)";
        public override string Guide =>
            "A1 은 치명타 대역 패시브(50%, +3)를 가졌고, 이 사례의 실제 계산은 확률이 언제나 성공하도록 해 두었다.\n" +
            "예약: A1 → E(HP 6), A2 → E, A1 → E2. 미리보기는 치명타 미발동 기준이라 E 가 HP 3 으로 산다고 본다. '다음 행동 실행'으로 따라간다.";

        public override DebugArena Build(ScenarioInputs inputs)
        {
            var b = new ArenaBuilder(Title, 5, 3);
            var a1 = b.Ally("A1", 1, 1, passives: DebugCritPassive.PassiveId);
            var a2 = b.Ally("A2", 2, 1);
            e = b.Enemy("E", 1, 2, hp: 6);
            b.Enemy("E2", 2, 2);
            b.Card(BasicCard(), a1);
            b.Card(BasicCard(), a1);
            b.Card(BasicCard(), a2);
            projectedNoCrit = Check("예상은 치명타 미발동 기준: E 예상 HP 3");
            followAccepted = Check("생존 예상이라 A2 의 후속 공격 예약 가능");
            critKills = Check("실제 치명타로 E 가 먼저 쓰러진다");
            followFails = Check("A2 의 후속 공격은 원본으로 Revalidate → 실행 전 실패");
            otherKept = Check("이동 실패가 아니므로 A1 → E2 공격은 그대로 실행");
            return b.Build(new PassiveCatalog(new PassiveBehavior[] { new DebugCritPassive() }), new AlwaysSucceedRandom());
        }

        public override void Prepare(ScenarioRun run)
        {
            var card = run.CardAction(BasicCard());
            var hand = run.Seen.Cards;
            UnitId Owner(CardId id) => hand.TryGet(id, out var r) ? r.Owner : UnitId.None;
            var ids = hand.Zone(CardZone.Hand).ToList();
            var a1 = run.Labels.First(p => p.Value == "A1").Key;
            var a2 = run.Labels.First(p => p.Value == "A2").Key;
            var e2 = run.Labels.First(p => p.Value == "E2").Key;
            var a1Cards = ids.Where(id => Owner(id) == a1).ToList();

            first = run.Submit(CardActionDefinition.Request(card, a1Cards[0], a1, Team.Player, e), "A1 → E");
            projectedNoCrit.Expect(run.Projected.Units.Get(e).Hp == Fixed.FromInt(3), $"예상 HP {run.Projected.Units.Get(e).Hp}");
            followUp = run.Submit(CardActionDefinition.Request(card, ids.First(id => Owner(id) == a2), a2, Team.Player, e), "A2 → E");
            followAccepted.Expect(followUp != null, "후속 공격이 거부됐다");
            other = run.Submit(CardActionDefinition.Request(card, a1Cards[1], a1, Team.Player, e2), "A1 → E2");
        }

        public override void OnFinished(ScenarioRun run, ActionFinishedNotice n)
        {
            if (n.Action == first) critKills.Expect(run.Seen.Units.Get(e).IsDefeated, "E 가 살아 있다");
            if (n.Action == followUp) followFails.Expect(n.Action.Status == ActionStatus.Failed, $"상태 {n.Action.Status}");
            if (n.Action == other) otherKept.Expect(n.Action.Status == ActionStatus.Completed, $"상태 {n.Action.Status}");
        }
    }

    /// <summary>13.4 예상 이동 후 카드 사용.</summary>
    internal sealed class ScenarioD : DebugScenario
    {
        private UnitId a, e;
        private ActionInstance walk, card;
        private readonly GridCoord start = new GridCoord(2, 3), goal = new GridCoord(5, 3);
        private ScenarioCheck nowOutOfRange, projectedAccepted, originalDuring, appliedAtBoundary, revalidated;

        public override string Key => "D";
        public override string Title => "사례 D — 예상 이동 후 카드 사용 (13.4)";
        public override string Guide =>
            "A1 이 오른쪽으로 3칸 가는 이동을 예약했고, 그 예상 위치에서 E 를 치는 카드를 예약했다 (지금 위치에서는 범위 밖).\n" +
            "'다음 행동 실행'으로 이동 연출 중 원본 위치가 그대로인지, 경계에서 바뀌는지, 카드가 원본 위치로 다시 판정되는지 본다.";

        public override DebugArena Build(ScenarioInputs inputs)
        {
            var b = new ArenaBuilder(Title, 8, 4);
            a = b.Ally("A1", start.X, start.Y);
            e = b.Enemy("E", 6, 3);
            b.Card(BasicCard(), a);
            nowOutOfRange = Check("지금 위치에서는 카드가 범위 밖 → 거부");
            projectedAccepted = Check("이동 예약 뒤: 카드의 최초 Validate 는 예상 위치 기준 → 승인");
            originalDuring = Check("이동 연출 중에도 원본 위치는 그대로");
            appliedAtBoundary = Check("이동의 경계에서 원본 위치가 목적지로 반영");
            revalidated = Check("카드 차례에 원본 위치로 Revalidate → 실행");
            return b.Build();
        }

        public override void Prepare(ScenarioRun run)
        {
            var definition = run.CardAction(BasicCard());
            var id = run.Seen.Cards.Zone(CardZone.Hand).First();
            var before = run.TrySubmit(CardActionDefinition.Request(definition, id, a, Team.Player, e), "A1 → E (이동 전, 확인용)");
            nowOutOfRange.Expect(!before.Accepted, "이동 전인데 승인됐다");

            walk = run.Submit(MoveActionDefinition.Request(a, Team.Player,
                new[] { new GridCoord(3, 3), new GridCoord(4, 3), goal }, run.Manager.Rules), "A1 이동 3칸");
            card = run.Submit(CardActionDefinition.Request(definition, id, a, Team.Player, e), "A1 → E (예상 위치 기준)");
            projectedAccepted.Expect(card != null, "카드가 거부됐다");
        }

        public override void OnFrame(ScenarioRun run)
        {
            if (walk != null && walk.Status == ActionStatus.Playing && run.Position(run.Seen, a) != start)
                originalDuring.Fail("연출 중 원본 위치가 바뀌었다");
        }

        public override void OnFinished(ScenarioRun run, ActionFinishedNotice n)
        {
            if (n.Action == walk)
            {
                originalDuring.Pass();
                appliedAtBoundary.Expect(run.Position(run.Seen, a) == goal, $"위치 {run.Position(run.Seen, a)}");
            }

            if (n.Action == card) revalidated.Expect(n.Action.Status == ActionStatus.Completed, $"상태 {n.Action.Status} ({n.Action.Reason})");
        }
    }

    /// <summary>13.5 연출 재생 중 입력.</summary>
    internal sealed class ScenarioE : DebugScenario
    {
        private UnitId a, b, c, e;
        private ActionInstance walk, bCard;
        private bool inputSent;
        private ScenarioCheck projectedDuring, cardAccepted, spReserved, moveRejected, appliedAtBoundary, spKept;

        public override string Key => "E";
        public override string Title => "사례 E — 연출 재생 중 입력 (13.5)";
        public override string Guide =>
            "A1 이 숨겨진 덫이 있는 경로로 이동하도록 예약해 두었다. '다음 행동 실행'을 누르면 이동 연출이 시작되고,\n" +
            "그 순간 사례가 A2 의 카드(SP 2)와 A3 의 이동을 자동으로 제출한다 — 카드는 승인, 이동은 거부(플레이어 유닛 이동 연출 중)되어야 한다.";

        public override DebugArena Build(ScenarioInputs inputs)
        {
            var builder = new ArenaBuilder(Title, 6, 3);
            a = builder.Ally("A1", 0, 0);
            b = builder.Ally("A2", 0, 2);
            c = builder.Ally("A3", 5, 2);
            e = builder.Enemy("E", 1, 2);
            builder.Setup.AddTrap(new GridCoord(2, 0));
            builder.Card(BasicCard(sp: 2), b);
            projectedDuring = Check("재생 중에도 예상은 공개 정보 기준: A1 목적지 도착 예상");
            cardAccepted = Check("재생 중 A2 카드 요청 → 승인");
            spReserved = Check("A2 카드의 SP 2 가 원본에 즉시 예약");
            moveRejected = Check("재생 중 A3 이동 요청 → 사유와 함께 거부, 거부 기록");
            appliedAtBoundary = Check("경계에서 A1 의 위치(덫 칸)·덫이 한 번에 반영");
            spKept = Check("A1 반영 뒤에도 A2 카드의 SP 예약 유지 (변화량 기록)");
            return builder.Build(sp: 5);
        }

        public override void Prepare(ScenarioRun run)
        {
            walk = run.Submit(MoveActionDefinition.Request(a, Team.Player,
                new[] { new GridCoord(1, 0), new GridCoord(2, 0), new GridCoord(3, 0) }, run.Manager.Rules), "A1 이동 3칸");
        }

        private int SpReserved(ScenarioRun run) => run.Seen.Resources.Get(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player)).Reserved;

        public override void OnFrame(ScenarioRun run)
        {
            if (inputSent || walk == null || !run.Manager.Scheduler.IsPlayerMovePlaying) return;
            inputSent = true;

            projectedDuring.Expect(run.Position(run.Projected, a) == new GridCoord(3, 0), "예상 위치가 목적지가 아니다");

            var id = run.Seen.Cards.Zone(CardZone.Hand).First();
            bCard = run.Submit(CardActionDefinition.Request(run.CardAction(BasicCard(sp: 2)), id, b, Team.Player, e), "(재생 중) A2 → E");
            cardAccepted.Expect(bCard != null, "카드가 거부됐다");
            spReserved.Expect(SpReserved(run) == 2, $"SP 예약 {SpReserved(run)}");

            int rejectedBefore = run.Manager.RejectedMovesWhilePlaying;
            var move = run.TrySubmit(MoveActionDefinition.Request(c, Team.Player, new[] { new GridCoord(4, 2) }, run.Manager.Rules),
                "(재생 중) A3 이동");
            moveRejected.Expect(!move.Accepted && move.Reason != null && run.Manager.RejectedMovesWhilePlaying == rejectedBefore + 1,
                "이동이 승인됐거나 거부 기록이 없다");
        }

        public override void OnFinished(ScenarioRun run, ActionFinishedNotice n)
        {
            if (n.Action != walk) return;
            appliedAtBoundary.Expect(run.Position(run.Seen, a) == new GridCoord(2, 0) && n.AppliedChanges.OfType<MapObjectDiscovered>().Any(),
                $"위치 {run.Position(run.Seen, a)}");
            spKept.Expect(inputSent && SpReserved(run) == 2, $"SP 예약 {SpReserved(run)}");
        }
    }

    /// <summary>13.6 적 이동 묶음.</summary>
    internal sealed class ScenarioF : DebugScenario
    {
        private UnitId e1, e2, e3;
        private readonly List<ActionInstance> moves = new List<ActionInstance>();
        private readonly Dictionary<UnitId, GridCoord?> startPositions = new Dictionary<UnitId, GridCoord?>();
        private readonly HashSet<int> finishFrames = new HashSet<int>();
        private int finished;
        private ScenarioCheck oneGroup, untilBoundary, serial, atOnce;

        public override string Key => "F";
        public override string Title => "사례 F — 적 이동 묶음 (13.6)";
        public override string Guide =>
            "적 턴. E1·E2·E3 의 이동을 연속으로 넣었다. E2 의 도착 칸은 지금 E1 이 서 있는 칸이다 — 묶음 안에서 E1 이 먼저 비켜야 멈출 수 있다.\n" +
            "'다음 행동 실행' 한 번에 세 이동이 한 묶음으로 동시에 재생되고, 끝에 한 번에 반영된다. 그 뒤 턴 종료가 이어진다.";

        public override DebugArena Build(ScenarioInputs inputs)
        {
            var b = new ArenaBuilder(Title, 6, 3);
            b.Ally("A1", 0, 1);
            e1 = b.Enemy("E1", 4, 0);
            e2 = b.Enemy("E2", 5, 1);
            e3 = b.Enemy("E3", 5, 2);
            oneGroup = Check("세 이동이 하나의 재생 묶음으로 동시에 재생");
            untilBoundary = Check("묶음 반영 전까지 원본 위치는 그대로");
            serial = Check("판정은 직렬: E2 가 E1 이 비운 칸에 멈춘다");
            atOnce = Check("묶음의 경계에서 세 이동이 한 번에 반영");
            return b.Build(turn: Team.Enemy);
        }

        public override void Prepare(ScenarioRun run)
        {
            void Move(UnitId unit, string what, params GridCoord[] path)
            {
                var action = run.Submit(MoveActionDefinition.Request(unit, Team.Enemy, path, run.Manager.Rules, ActionSource.Enemy), what);
                if (action != null) moves.Add(action);
            }

            foreach (var id in new[] { e1, e2, e3 }) startPositions[id] = run.Position(run.Seen, id);
            Move(e1, "E1 이동", new GridCoord(4, 1));
            Move(e2, "E2 이동 (E1 의 지금 칸으로)", new GridCoord(5, 0), new GridCoord(4, 0));
            Move(e3, "E3 이동", new GridCoord(4, 2));
            var end = run.Manager.EndTurn(Team.Enemy);
            run.Log(end.Accepted ? "사례: 적 턴 종료 예약 (묶음 뒤)" : $"사례: 적 턴 종료 거부 — {end.Reason}");
        }

        public override void OnFrame(ScenarioRun run)
        {
            var group = run.Manager.Scheduler.PlayingGroup;
            if (group.Count == 0 || !moves.Contains(group[0])) return;
            oneGroup.Expect(moves.All(group.Contains), $"묶음 {group.Count}개");
            foreach (var pair in startPositions)
                if (run.Position(run.Seen, pair.Key) != pair.Value) untilBoundary.Fail("반영 전에 원본 위치가 바뀌었다");
        }

        public override void OnFinished(ScenarioRun run, ActionFinishedNotice n)
        {
            if (!moves.Contains(n.Action)) return;
            finishFrames.Add(run.Frame);
            if (++finished < moves.Count) return;

            untilBoundary.Pass();
            serial.Expect(run.Position(run.Seen, e2) == new GridCoord(4, 0), $"E2 위치 {run.Position(run.Seen, e2)}");
            atOnce.Expect(finishFrames.Count == 1 && moves.Count == 3, $"반영된 Update 수 {finishFrames.Count}");
        }
    }

    /// <summary>13.7 패시브 연쇄와 미리보기. 두 번째 버튼은 첫 실행의 발견 기록을 넘겨받은 '다음 시도'.</summary>
    internal sealed class ScenarioG : DebugScenario
    {
        private readonly bool retry;
        private UnitId a, e, e2;
        private ActionInstance first, followUp;
        private ScenarioCheck hidden, previewAlive, followAccepted, actualDies, followFails, discovered;
        private ScenarioCheck carried, visible, previewDies, followRejected;

        public ScenarioG(bool retry)
        {
            this.retry = retry;
        }

        public override string Key => retry ? "G 다음 시도" : "G";
        public override string Title => retry
            ? "사례 G (다음 시도) — 발견한 패시브는 미리보기에 반영 (13.7)"
            : "사례 G — 패시브 연쇄와 미리보기, 발견 전 (13.7)";
        public override string Guide => retry
            ? "앞 실행에서 발견한 가시를 넘겨받아 같은 전장을 다시 깔았다. 이번에는 미리보기에 가시 연쇄가 보여 A1 이 쓰러질 것으로 예상하고,\n" +
              "A1 의 후속 요청은 최초 Validate 에서 거부된다. ('G' 를 끝까지 실행한 뒤에 눌러야 기록이 이어진다)"
            : "E·E2 는 가시(피해를 받은 후 공격자에게 2)를 가졌지만 아직 발견하지 않았다. HP 2 인 A1 이 E 공격과 E2 공격을 예약했다.\n" +
              "미리보기는 A1 이 산다고 본다. '다음 행동 실행'으로 실제 결과를 보고, 끝나면 'G 다음 시도'를 누른다.";

        public override DebugArena Build(ScenarioInputs inputs)
        {
            var b = new ArenaBuilder(Title, 5, 3);
            a = b.Ally("A1", 1, 1, hp: 2);
            e = b.Enemy("E", 1, 2, 10, DebugThornsPassive.PassiveId);
            e2 = b.Enemy("E2", 2, 2, 10, DebugThornsPassive.PassiveId);
            b.Card(BasicCard(), a);
            b.Card(BasicCard(), a);

            if (retry)
            {
                foreach (var key in inputs.PreviousPassiveDiscoveries) b.Setup.MarkDiscovered(key);
                carried = Check("앞 실행의 발견 기록을 넘겨받았다");
                carried.Expect(inputs.PreviousPassiveDiscoveries.Any(k => k.PassiveId == DebugThornsPassive.PassiveId),
                    "넘겨받은 기록이 없다 — 'G' 를 먼저 끝까지 실행하세요");
                visible = Check("관측 장부에 E 의 가시가 보인다");
                previewDies = Check("미리보기에 가시 연쇄 반영: A1 쓰러짐 예상 (같은 코드)");
                followRejected = Check("예상상 쓰러진 A1 의 후속 요청 → 최초 Validate 에서 거부");
            }
            else
            {
                hidden = Check("발견하지 않은 가시는 관측 장부에 없다");
                previewAlive = Check("미리보기에 가시가 드러나지 않는다: A1 생존 예상");
                followAccepted = Check("생존 예상이라 A1 의 후속 요청 승인");
                actualDies = Check("실제 계산에서는 가시 발동 → A1 쓰러짐");
                followFails = Check("A1 의 남은 행동은 Revalidate 에서 실패");
                discovered = Check("첫 발동으로 발견 기록 → 관측 장부에 가시가 나타남");
            }

            return b.Build(new PassiveCatalog(new PassiveBehavior[] { new DebugThornsPassive() }));
        }

        public override void Prepare(ScenarioRun run)
        {
            var card = run.CardAction(BasicCard());
            var ids = run.Seen.Cards.Zone(CardZone.Hand).ToList();
            bool thornsSeen = run.Seen.Units.Get(e).PassiveIds.Contains(DebugThornsPassive.PassiveId);

            first = run.Submit(CardActionDefinition.Request(card, ids[0], a, Team.Player, e), "A1 → E");
            bool previewDead = run.Projected.Units.Get(a).IsDefeated;
            var second = run.TrySubmit(CardActionDefinition.Request(card, ids[1], a, Team.Player, e2), "A1 → E2 (후속)");

            if (retry)
            {
                visible.Expect(thornsSeen, "가시가 보이지 않는다");
                previewDies.Expect(previewDead, "A1 이 산다고 예상한다");
                followRejected.Expect(!second.Accepted, "후속 요청이 승인됐다");
                return;
            }

            hidden.Expect(!thornsSeen, "가시가 보인다");
            previewAlive.Expect(!previewDead, "A1 이 쓰러진다고 예상한다");
            followAccepted.Expect(second.Accepted, "후속 요청이 거부됐다");
            followUp = second.Accepted ? run.Manager.Scheduler.Queued.FirstOrDefault(x => x.Id == second.Id) : null;
        }

        public override void OnFinished(ScenarioRun run, ActionFinishedNotice n)
        {
            if (retry) return;
            if (n.Action == first)
            {
                actualDies.Expect(run.Seen.Units.Get(a).IsDefeated, "A1 이 살아 있다");
                discovered.Expect(run.Seen.Units.Get(e).PassiveIds.Contains(DebugThornsPassive.PassiveId),
                    $"발견 기록 [{string.Join(", ", run.Manager.DiscoveredPassives)}]");
            }

            if (n.Action == followUp) followFails.Expect(n.Action.Status == ActionStatus.Failed, $"상태 {n.Action.Status}");
        }
    }
}
