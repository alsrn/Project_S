using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Actions
{
    /// <summary>
    /// 긴급 탈출 장치 [임시 규칙]: 고른 아군을 격자 밖으로 회수한다. 회수된 유닛은 쓰러진 것이 아니다(전멸 판정에서 살아 있음).
    /// 다음 플레이어 턴부터 다시 배치할 수 있다 (RedeployActionDefinition, 회수 표식 RecalledStatus 가 그때 사라진다).
    /// </summary>
    public sealed class RecallEffect : UnitTargetEffect, IStatusSource
    {
        private static readonly RecalledStatus Marker = new RecalledStatus();

        public RecallEffect(int target) : base(target)
        {
        }

        public IEnumerable<StatusBehavior> Statuses => new StatusBehavior[] { Marker };

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var unit = Resolve(use);
            if (!ctx.State.Units.TryGet(unit, out var u) || u.IsDefeated || !ctx.State.Grid.IsOnGrid(unit)) return;
            GridSystem.RemoveUnit(ctx, unit);
            UnitState.SetStatus(ctx, unit, new StatusRecord(RecalledStatus.StatusId, UnitId.None, 1));
        }

        public override string ToString() => $"회수 → {Describe}";
    }

    /// <summary>
    /// 재충전: 마지막으로 사용한 카드(CardZoneRecord.LastUsed)를 버린 카드에서 패로 가져온다.
    /// 그 카드가 버린 카드에 없거나(덱으로 섞였거나 복제로 패에 있음) 'no-recharge' 태그(카노의 정조준)면 쓸 수 없다.
    /// </summary>
    public sealed class RechargeEffect : SkillEffect
    {
        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) => null;

        public override string Check(JudgeContext context, SkillUse use) => Target(context.State, use, out _);

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            if (Target(ctx.State, use, out var card) == null) CardSystem.Move(ctx, card, CardZone.Hand);
        }

        private static string Target(BattleState state, SkillUse use, out CardId card)
        {
            card = state.Cards.LastUsed;
            if (!card.IsValid || !state.Cards.TryGet(card, out var record)) return "다시 가져올 카드가 없습니다";
            if (use.Rules.Cards.HasTag(record.DefinitionId, CardBook.NoRecharge)) return "그 카드는 다시 가져올 수 없습니다";
            return state.Cards.TryGetZone(card, out var zone) && zone == CardZone.Discard ? null : "다시 가져올 카드가 버린 카드에 없습니다";
        }

        public override string ToString() => "재충전 (마지막 사용 카드 → 패)";
    }

    /// <summary>
    /// 복제: 쓰는 카드가 고른 패의 카드와 같은 카드(정의·주인)로 바뀌어 패로 돌아간다. 바뀐 채로 전투 끝까지 간다 [임시].
    /// 'no-copy' 태그 카드(복제 자신, 카노의 정조준)는 고를 수 없다 — 패에 복제뿐이면 쓸 수 없다.
    /// </summary>
    public sealed class CopyCardEffect : SkillEffect
    {
        public int CardStep { get; }

        public CopyCardEffect(int cardStep)
        {
            CardStep = cardStep;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) => RequireStep(steps, CardStep, TargetChoice.HandCard);

        public override string Check(JudgeContext context, SkillUse use)
        {
            if (use.Targets.Count <= CardStep) return null;
            if (!context.State.Cards.TryGet(use.Single(CardStep).Card, out var record)) return "카드가 없습니다";
            return use.Rules.Cards.HasTag(record.DefinitionId, CardBook.NoCopy) ? "그 카드는 복제할 수 없습니다" : null;
        }

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            if (!use.Card.IsValid || !ctx.State.Cards.TryGet(use.Single(CardStep).Card, out var source)) return;
            CardSystem.Redefine(ctx, use.Card, source.DefinitionId, source.Owner);
            CardSystem.Move(ctx, use.Card, CardZone.Hand);
        }

        public override string ToString() => $"복제 ← 단계 {CardStep}";
    }

    /// <summary>패의 카드 단계에서 고른 카드를 모두 버린다 (큰 거 한 방). 그새 패를 떠난 카드는 건너뛴다.</summary>
    public sealed class DiscardChosenEffect : SkillEffect
    {
        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            steps.Any(s => s.Choice == TargetChoice.HandCard) ? null : "패의 카드 단계가 없습니다";

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            foreach (var card in use.ChosenCards.ToList())
                if (ctx.State.Cards.TryGetZone(card, out var zone) && zone == CardZone.Hand)
                    CardSystem.Move(ctx, card, CardZone.Discard);
        }

        public override string ToString() => "고른 카드 버리기";
    }

    /// <summary>패에서 무작위로 Count 장 버린다 (전략 변경). 무작위라 예상 계산에서는 반영하지 않는다 (5.2, 카드 뽑기와 같다).</summary>
    public sealed class DiscardRandomEffect : SkillEffect
    {
        public int Count { get; }

        public DiscardRandomEffect(int count)
        {
            Count = count;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) => Count > 0 ? null : "버릴 장수는 1 이상";

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            if (ctx.Mode == RuleMode.Projection) return;
            CardSystem.DiscardRandom(ctx, Count);
        }

        public override string ToString() => $"무작위 {Count}장 버리기";
    }

    /// <summary>
    /// 줄 고정 피해 (기총 난사): 첫 타일 단계의 칸을 지나는 가로줄(두 번째 칸이 같은 가로줄일 때) 또는 세로줄 위의
    /// 진영 조건에 맞는 유닛과 공격할 수 있는 맵 오브젝트(벽)에 고정 피해. 유닛은 동시 발동 순서, 그다음 오브젝트.
    /// </summary>
    public sealed class LineFixedDamageEffect : SkillEffect
    {
        public int OriginStep { get; }
        public int DirectionStep { get; }
        public TeamRelation Relation { get; }
        public Fixed Amount { get; }

        public LineFixedDamageEffect(int originStep, int directionStep, TeamRelation relation, Fixed amount)
        {
            OriginStep = originStep;
            DirectionStep = directionStep;
            Relation = relation;
            Amount = amount;
        }

        internal override string CheckDefinition(IReadOnlyList<TargetStep> steps) =>
            RequireStep(steps, OriginStep, TargetChoice.Tile) ?? RequireStep(steps, DirectionStep, TargetChoice.Tile);

        /// <summary>줄 위의 칸인지. 두 칸이 같은 가로줄이면 가로줄, 아니면 세로줄.</summary>
        public static bool OnLine(GridCoord origin, GridCoord direction, GridCoord c) =>
            direction.Y == origin.Y ? c.Y == origin.Y : c.X == origin.X;

        public override void Apply(RuleContext ctx, SkillUse use)
        {
            var origin = use.Single(OriginStep).Coord;
            var direction = use.Single(DirectionStep).Coord;
            var state = ctx.State;

            var units = PassiveRunner.InReactionOrder(state, use.Team, state.Units.All.Select(u => u.Id))
                .Where(u => !u.IsDefeated && state.Grid.TryGetPosition(u.Id, out var c) && OnLine(origin, direction, c) && Matches(u, use))
                .Select(u => u.Id).ToList();
            foreach (var unit in units)
                UnitState.ApplyDamage(ctx, unit, DamageFormula.FixedAmount(Amount), new DamageInfo(use.Caster));

            var objects = state.MapObjects.All
                .Where(o => MapObjectState.IsAttackable(o) && state.Grid.TryGetPosition(o.Id, out var c) && OnLine(origin, direction, c))
                .Select(o => o.Id).ToList();
            foreach (var o in objects)
                MapObjectState.ApplyDamage(ctx, o, DamageFormula.FixedAmount(Amount), new DamageInfo(use.Caster));
        }

        private bool Matches(UnitRecord unit, SkillUse use) => Relation switch
        {
            TeamRelation.Enemy => unit.Team != use.Team,
            TeamRelation.Ally => unit.Team == use.Team,
            _ => true,
        };

        public override string ToString() => $"줄 {Relation} 고정 피해 {Amount}";
    }

    /// <summary>
    /// 패의 카드 버리기 (2026-12-03 [임시]): 플레이어가 자기 턴에 패의 카드 한 장을 비용 없이 버린다 (유틸 카드만 쌓였을 때).
    /// 카드 사용이 아니다 — 예약 구역을 거치지 않고, '마지막으로 사용한 카드'(재충전)도 바뀌지 않는다. 대상: [카드].
    /// </summary>
    public sealed class DiscardCardActionDefinition : ActionDefinition
    {
        public static readonly DiscardCardActionDefinition Instance = new DiscardCardActionDefinition();

        public override string Name => "카드 버리기";
        public override ActionCategory Category => ActionCategory.Card;

        public static ActionRequest Request(CardId card, Team team = Team.Player) =>
            new ActionRequest(Instance, new ActionArgs(ActionSource.Player, team, UnitId.None, new[] { TargetRef.ForCard(card) }));

        public override Judgement Judge(JudgeContext context, ActionArgs args)
        {
            if (args.Targets.Count != 1 || args.Targets[0].Kind != TargetKind.Card) return Judgement.Fail("버릴 카드가 필요합니다");
            return context.State.Cards.TryGetZone(args.Targets[0].Card, out var zone) && zone == CardZone.Hand
                ? Judgement.Ok
                : Judgement.Fail("패에 있는 카드만 버릴 수 있습니다");
        }

        public override void Execute(RuleContext ctx, ActionArgs args) => CardSystem.Move(ctx, args.Targets[0].Card, CardZone.Discard);
    }

    /// <summary>
    /// 재배치 (긴급 탈출 장치로 회수한 아군) [임시 규칙]: 플레이어 턴에, 회수 표식이 사라진 격자 밖의 살아 있는 아군을
    /// 배치 가능 칸 중 멈출 수 있는 칸에 놓는다. HP 는 최대 HP 의 절반이 되고, 그 턴의 이동 횟수·예산을 새로 채운다.
    /// 시전자가 없는 행동이다 (격자 밖 유닛은 행동 주체가 될 수 없으므로). 대상: [유닛, 타일].
    /// </summary>
    public sealed class RedeployActionDefinition : ActionDefinition
    {
        private readonly HashSet<GridCoord> deployTiles;
        private readonly BattleRules rules;
        private readonly PassiveCatalog passives;

        public RedeployActionDefinition(IEnumerable<GridCoord> deployTiles, BattleRules rules = null, PassiveCatalog passives = null)
        {
            this.deployTiles = new HashSet<GridCoord>(deployTiles ?? Enumerable.Empty<GridCoord>());
            this.rules = rules ?? BattleRules.Default;
            this.passives = passives ?? PassiveCatalog.Empty;
        }

        public override string Name => "재배치";
        public override ActionCategory Category => ActionCategory.Card;

        public IReadOnlyCollection<GridCoord> DeployTiles => deployTiles;

        public static ActionRequest Request(RedeployActionDefinition definition, UnitId unit, GridCoord tile, Team team = Team.Player) =>
            new ActionRequest(definition, new ActionArgs(ActionSource.Player, team, UnitId.None,
                new[] { TargetRef.ForUnit(unit), TargetRef.ForTile(tile) }));

        /// <summary>지금 다시 배치할 수 있는 유닛인지 (격자 밖, 살아 있음, 회수 표식 없음).</summary>
        public static bool CanRedeploy(BattleState state, UnitId unit, Team team) =>
            state.Units.TryGet(unit, out var u) && u.Team == team && !u.IsDefeated && !state.Grid.IsOnGrid(unit) &&
            !UnitState.FindStatus(u, RecalledStatus.StatusId, UnitId.None).HasValue;

        /// <summary>격자 밖에서 돌아오기를 기다리는 유닛인지 (회수 표식이 아직 있어도).</summary>
        public static bool IsRecalled(BattleState state, UnitId unit) =>
            state.Units.TryGet(unit, out var u) && !u.IsDefeated && !state.Grid.IsOnGrid(unit);

        /// <summary>후보 표시용: 이 유닛을 놓을 수 있는 칸 (예상 장부).</summary>
        public List<GridCoord> Tiles(BattleState state, UnitId unit) =>
            deployTiles.Where(c => GridSystem.CanStop(state, unit, c, rules.Movement)).OrderBy(c => c.Y).ThenBy(c => c.X).ToList();

        public override Judgement Judge(JudgeContext context, ActionArgs args)
        {
            if (args.Targets.Count != 2 || args.Targets[0].Kind != TargetKind.Unit || args.Targets[1].Kind != TargetKind.Tile)
                return Judgement.Fail("재배치할 유닛과 칸이 필요합니다");
            var state = context.State;
            var unit = args.Targets[0].Unit;
            if (state.Units.TryGet(unit, out var u) && UnitState.FindStatus(u, RecalledStatus.StatusId, UnitId.None).HasValue)
                return Judgement.Fail("회수한 다음 턴부터 다시 배치할 수 있습니다");
            if (!CanRedeploy(state, unit, args.Team)) return Judgement.Fail("다시 배치할 수 있는 유닛이 아닙니다");
            var tile = args.Targets[1].Coord;
            if (!deployTiles.Contains(tile)) return Judgement.Fail("배치 가능 칸이 아닙니다");
            return GridSystem.CanStop(state, unit, tile, rules.Movement) ? Judgement.Ok : Judgement.Fail($"{tile} 에 놓을 수 없습니다");
        }

        public override void Execute(RuleContext ctx, ActionArgs args)
        {
            var unit = args.Targets[0].Unit;
            var tile = args.Targets[1].Coord;
            if (!ctx.State.Units.TryGet(unit, out var u)) return;

            ctx.Emit(new UnitPositionChanged(unit, null, tile));
            var half = u.BaseStats.MaxHp * Fixed.FromPercent(50);
            if (half != u.Hp) ctx.Emit(new UnitHpChanged(unit, half - u.Hp));

            SetCurrent(ctx, ResourceKey.ForUnit(ResourceKind.MoveCount, unit), ResourceSystem.TurnMoveCount);
            SetCurrent(ctx, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit),
                ResourceSystem.TurnMoveBudget(ctx.State, passives, rules.Numbers, args.Team, unit));

            MapObjectState.OnUnitEntered(ctx, unit, tile);
            PassiveRunner.OnTileEntered(ctx, unit, tile);
        }

        private static void SetCurrent(RuleContext ctx, ResourceKey key, int value)
        {
            if (!ctx.State.Resources.Has(key)) return;
            int delta = value - ctx.State.Resources.Get(key).Current;
            if (delta != 0) ctx.Emit(new ResourceChanged(key, delta, 0));
        }
    }
}
