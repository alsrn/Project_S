using ProjectS.Core.Passives;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    public enum RuleMode
    {
        /// <summary>실제 사본 계산. 결과 묶음은 연출 후 원본에 반영된다.</summary>
        Actual,
        /// <summary>예상 계산. 결과 묶음은 버린다.</summary>
        Projection,
    }

    /// <summary>
    /// 문 1(규칙 경유 변경)의 실행 맥락 (설계서 2.3, 5.4).
    /// 생성할 때 받은 장부를 스스로 복사하므로, 이 맥락으로는 원본을 바꿀 수 없다.
    /// 실제 계산과 예상 계산은 같은 규칙 코드를 쓰고, 이 맥락의 Mode·Random 만 다르다.
    /// 규칙이 만든 변화는 Emit 을 거쳐 사본에 적히고 결과 묶음에 순서대로 쌓인다.
    /// </summary>
    public sealed class RuleContext
    {
        /// <summary>
        /// 반응 연쇄 깊이 상한 (설계서 11.3). 정상 플레이에서는 닿지 않는 값이다 [구현 재량].
        /// 게임디자인상의 연쇄 제한(같은 반응은 한 행동에 1회 등)과는 별개인 기술적 안전망이다.
        /// </summary>
        public const int MaxReactionDepth = 16;

        private int reactionDepth;
        private bool depthLimitReported;

        /// <summary>계산용 사본 장부. 읽기는 자유롭고, 쓰기는 소유 로직의 문 1 함수로만 한다.</summary>
        public BattleState State { get; }
        public RuleMode Mode { get; }
        public IRandomSource Random { get; }
        public PassiveCatalog Passives { get; }

        /// <summary>행동한 쪽 진영 (설계서 12.5). 시스템 행동은 현재 턴의 진영이다.</summary>
        public Team ActingTeam { get; internal set; }

        internal ResultBundle Bundle { get; } = new ResultBundle();
        internal IBattleLog Log { get; }
        internal bool DepthLimitReached => depthLimitReported;

        internal RuleContext(BattleState source, RuleMode mode, IRandomSource random, PassiveCatalog passives, IBattleLog log)
        {
            State = source.Clone();
            Mode = mode;
            Random = random;
            Passives = passives ?? PassiveCatalog.Empty;
            Log = log ?? new NullBattleLog();
        }

        /// <summary>소유 로직이 만든 변화를 사본에 적고 결과 묶음에 기록한다.</summary>
        internal void Emit(StateChange change)
        {
            if (!change.Write(State, out var mismatch))
            {
                // 문 1 은 방금 읽은 사본에 쓰므로 실패하면 규칙 코드의 버그다.
                Log.Error($"[문 1 사본 쓰기 실패] {change}: {mismatch}");
                return;
            }

            Bundle.Add(change);
        }

        /// <summary>
        /// 수치 계산에서 수정값을 낸 패시브 (StatCalculator 의 onPassiveUsed). 적 패시브면 발견 기록을 남긴다 (6.3).
        /// 규칙 코드가 실제 계산 중에 최종 수치를 구할 때 넘긴다.
        /// </summary>
        internal System.Action<UnitId, string> PassiveUsed =>
            passiveUsed ??= (unit, passiveId) => Visibility.VisibilitySystem.DiscoverPassive(this, unit, passiveId);

        private System.Action<UnitId, string> passiveUsed;

        /// <summary>현재 행동을 '실행 중 중단'으로 표시한다. 이미 적힌 변화는 유지된다.</summary>
        public void Interrupt(string reason) => Bundle.Interrupt(reason);

        /// <summary>
        /// 반응 지점 진입. 깊이 상한에 닿으면 false — 호출자는 반응을 실행하지 않는다.
        /// 상한 도달은 버그로 보고 한 번만 에러 로그를 남긴다.
        /// </summary>
        internal bool TryEnterReaction(string reactionPoint)
        {
            if (reactionDepth >= MaxReactionDepth)
            {
                if (!depthLimitReported)
                {
                    depthLimitReported = true;
                    Log.Error($"[연쇄 깊이 상한] '{reactionPoint}' 에서 깊이 {MaxReactionDepth} 에 도달해 연쇄를 멈췄습니다 ({Mode})");
                }

                return false;
            }

            reactionDepth++;
            return true;
        }

        internal void ExitReaction() => reactionDepth--;
    }
}
