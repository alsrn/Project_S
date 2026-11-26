using System;

namespace ProjectS.Core.Rules
{
    /// <summary>다른 유닛이 있는 칸을 지나갈 수 있는지.</summary>
    public enum PassRule
    {
        Pass,
        Block,
    }

    /// <summary>
    /// 이동 통과 규칙 [잠정] (CLAUDE.md 「v3 반영 전 변경」, 설계서 8.2). 멈출 수 있는 곳은 언제나 빈 칸뿐이다.
    /// 벽 같은 맵 오브젝트는 지나갈 수 없다 (8.2 v1 유지).
    /// </summary>
    public sealed class MovementRules
    {
        /// <summary>현재 잠정값: 아군 칸은 통과, 적 칸은 막힘.</summary>
        public static readonly MovementRules Default = new MovementRules(PassRule.Pass, PassRule.Block);

        public PassRule AllyUnit { get; }
        public PassRule EnemyUnit { get; }

        public MovementRules(PassRule allyUnit, PassRule enemyUnit)
        {
            AllyUnit = allyUnit;
            EnemyUnit = enemyUnit;
        }
    }

    /// <summary>예약된 카드가 실행 전에 취소됐을 때 갈 곳 (설계서 9.2, 9.4).</summary>
    public enum CardCancelDestination
    {
        Hand,
        Discard,
    }

    /// <summary>턴 시작 처리의 수치 [임시값] (7.2). 개별 수치는 [미정] (14.3.2) — 값을 바꿔도 구조는 바뀌지 않는다.</summary>
    public sealed class TurnRules
    {
        /// <summary>임시값: 플레이어 턴 시작 시 SP 를 10 으로, 패가 5장이 될 때까지 뽑는다.</summary>
        public static readonly TurnRules Default = new TurnRules(10, 5);

        public int SpMax { get; }
        public int HandSize { get; }

        public TurnRules(int spMax, int handSize)
        {
            if (spMax < 0) throw new ArgumentOutOfRangeException(nameof(spMax));
            if (handSize < 0) throw new ArgumentOutOfRangeException(nameof(handSize));
            SpMax = spMax;
            HandSize = handSize;
        }
    }

    /// <summary>
    /// 전투 규칙 설정값 묶음. 불변이며 생성자로 전달한다 (CLAUDE.md 절대 규칙 12).
    /// 잠정값을 코드에 박지 않고 여기서 받는다 — 값을 바꿔도 구조는 바뀌지 않는다.
    /// </summary>
    public sealed class BattleRules
    {
        public static readonly BattleRules Default =
            new BattleRules(NumberRules.Default, MovementRules.Default, CardCancelDestination.Hand);

        public NumberRules Numbers { get; }
        public MovementRules Movement { get; }

        /// <summary>[잠정 · 디자인 확인] 취소 사유와 상관없이 패로 복귀 (9.2).</summary>
        public CardCancelDestination CardCancel { get; }

        public TurnRules Turn { get; }

        public BattleRules(NumberRules numbers, MovementRules movement, CardCancelDestination cardCancel, TurnRules turn = null)
        {
            Numbers = numbers ?? throw new ArgumentNullException(nameof(numbers));
            Movement = movement ?? throw new ArgumentNullException(nameof(movement));
            CardCancel = cardCancel;
            Turn = turn ?? TurnRules.Default;
        }
    }
}
