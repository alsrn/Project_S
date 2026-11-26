using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Core.Actions
{
    public enum ActionCategory
    {
        /// <summary>이동. 입력 승인 정책(4.5)과 같은 Actor 취소 규칙(10.2)의 대상</summary>
        Move,
        Card,
        /// <summary>주체 없는 시스템 행동 (턴 시작 처리 등, 7.2)</summary>
        System,
    }

    public enum ActionSource
    {
        Player,
        Enemy,
        System,
    }

    /// <summary>판단 결과. 실패하면 화면에 보여줄 사유를 담는다.</summary>
    public readonly struct Judgement
    {
        public readonly bool IsOk;
        public readonly string Reason;

        private Judgement(bool isOk, string reason)
        {
            IsOk = isOk;
            Reason = reason;
        }

        public static Judgement Ok => new Judgement(true, null);
        public static Judgement Fail(string reason) => new Judgement(false, reason);

        public override string ToString() => IsOk ? "OK" : Reason;
    }

    /// <summary>
    /// 판단 함수가 받는 장부와 그 장부의 종류 (설계서 4.6, 5.2). 판단 함수는 행동마다 하나이고, 장부 종류에 따라 갈리는 규칙은
    /// 이 맥락을 읽어 그 규칙의 판단 함수 한 곳에서 처리한다 (D5). 만드는 곳은 ActionValidator 와 QueueProjection 이다.
    /// </summary>
    public sealed class JudgeContext
    {
        private static readonly IReadOnlyDictionary<UnitId, GridCoord> NoExpectedDefeats = new Dictionary<UnitId, GridCoord>();

        private readonly IReadOnlyDictionary<UnitId, GridCoord> expectedDefeats;

        public BattleState State { get; }

        /// <summary>예상 장부(최초 Validate·후보 표시) 기준인지. Revalidate(원본)와 예상 계산 안의 재판단은 false.</summary>
        public bool IsProjected { get; }

        private JudgeContext(BattleState state, bool isProjected, IReadOnlyDictionary<UnitId, GridCoord> expectedDefeats)
        {
            State = state;
            IsProjected = isProjected;
            this.expectedDefeats = expectedDefeats ?? NoExpectedDefeats;
        }

        internal static JudgeContext ForLedger(BattleState state) => new JudgeContext(state, false, null);

        internal static JudgeContext ForProjected(ProjectedState projected) =>
            new JudgeContext(projected.State, true, projected.ExpectedDefeats);

        /// <summary>
        /// 예상 장부에서만 쓰러진 유닛인지 — 관측 장부(원본)에서는 살아 있다. 쓰러지기 직전 위치를 돌려준다.
        /// 카드 공격 대상 예외(CLAUDE.md 「v3 반영 전 변경」)가 쓴다. 원본 기준 판단에서는 언제나 false.
        /// </summary>
        public bool TryGetExpectedDefeat(UnitId unit, out GridCoord lastPosition) =>
            expectedDefeats.TryGetValue(unit, out lastPosition);
    }

    /// <summary>
    /// 행동 하나가 예약할 비용 한 항목 (설계서 9.1). 자원(SP·이동 횟수·이동 예산)이거나 카드 한 장이다.
    /// 모든 비용은 같은 예약 절차를 거친다 — 예약·소모·반환은 ActionManager / ActionExecution 이 종류별 소유 로직에 맡긴다.
    /// </summary>
    public readonly struct CostEntry
    {
        public readonly ResourceKey Key;
        public readonly int Amount;

        /// <summary>카드 비용이면 그 카드 (자원 비용이면 None)</summary>
        public readonly CardId Card;

        public CostEntry(ResourceKey key, int amount)
        {
            Key = key;
            Amount = amount;
            Card = CardId.None;
        }

        private CostEntry(CardId card)
        {
            Key = default;
            Amount = 0;
            Card = card;
        }

        public static CostEntry ForCard(CardId card) => new CostEntry(card);

        public bool IsCard => Card.IsValid;

        public override string ToString() => IsCard ? $"카드 {Card}" : $"{Key} {Amount}";
    }

    /// <summary>
    /// 행동의 인자: 누가(Source·Team·Actor), 무엇을 대상으로(Targets). 만든 뒤에는 바뀌지 않는다.
    /// Request 와 Instance 가 같은 인자를 공유한다 — 이미 확정된 행동이 UI 선택 상태에 따라 바뀌지 않는다 (4.1).
    /// Actor 가 없을 수 있다 (시스템 행동, 공용 카드).
    /// 이동의 Targets 는 확정 경로다: 출발 칸을 뺀 칸들을 순서대로 담은 타일 대상 (8.1).
    /// </summary>
    public sealed class ActionArgs
    {
        public ActionSource Source { get; }
        public Team Team { get; }
        public UnitId Actor { get; }
        public IReadOnlyList<TargetRef> Targets { get; }

        /// <summary>사용하는 카드 (카드 행동일 때)</summary>
        public CardId Card { get; }

        public ActionArgs(ActionSource source, Team team, UnitId actor, IEnumerable<TargetRef> targets = null,
            CardId card = default)
        {
            Source = source;
            Team = team;
            Actor = actor;
            Targets = Array.AsReadOnly(targets?.ToArray() ?? Array.Empty<TargetRef>());
            Card = card;
        }

        public override string ToString() =>
            $"{Source}/{Team} {Actor}{(Card.IsValid ? $" {Card}" : "")} → [{string.Join(", ", Targets)}]";
    }

    /// <summary>
    /// 행동의 정의 (설계서 4.1). 이동·카드·시스템 행동이 이것을 상속한다. 상태를 갖지 않는다.
    /// 세 함수는 실제 실행과 예상 계산이 같이 쓴다 (5.4).
    /// </summary>
    public abstract class ActionDefinition
    {
        public abstract string Name { get; }
        public abstract ActionCategory Category { get; }

        /// <summary>행동의 태그 (카드 태그 등). '행동 실행 전·후' 반응 지점이 받는다 (12.3).</summary>
        public virtual IReadOnlyList<string> Tags => Array.Empty<string>();

        /// <summary>
        /// 이 행동의 규칙 판단 함수 하나 (D5). 최초 Validate(예상 장부)와 Revalidate(원본)가 이 함수를 같이 쓴다.
        /// 장부를 바꾸지 않는다. 비용 잔량은 보지 않는다 (예약 절차가 따로 본다).
        /// 직접 부르지 말고 ActionValidator 를 거친다 — 관측·예상 장부 경계는 그쪽 타입이 지킨다.
        /// </summary>
        public abstract Judgement Judge(JudgeContext context, ActionArgs args);

        /// <summary>Commit 때 예약할 비용. 최초 Validate 와 같은 장부(예상 장부)로 계산해 Instance 에 고정한다.</summary>
        public virtual IReadOnlyList<CostEntry> GetCosts(BattleState state, ActionArgs args) => Array.Empty<CostEntry>();

        /// <summary>
        /// 사본 장부 위에서 행동을 끝까지 계산한다 (문 1). 연출과 무관하게 즉시 끝난다 (4.3).
        /// 실행 중 중단은 ctx.Interrupt(사유) 로 표시한다.
        /// </summary>
        public abstract void Execute(RuleContext ctx, ActionArgs args);

        public override string ToString() => Name;
    }

    /// <summary>하고 싶은 행동 (설계서 4.1). 제출은 언제나 받지만 승인 여부는 별개다.</summary>
    public sealed class ActionRequest
    {
        public ActionDefinition Definition { get; }
        public ActionArgs Args { get; }

        public ActionRequest(ActionDefinition definition, ActionArgs args)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Args = args ?? throw new ArgumentNullException(nameof(args));
        }

        public override string ToString() => $"{Definition.Name}({Args})";
    }
}
