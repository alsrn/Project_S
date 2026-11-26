using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 카드 영역 기록의 소유 로직 (설계서 9.2). 패턴은 ResourceSystem 과 같다.
    /// 예약 절차: Reserve(패 → 예약 구역) / Release(예약 구역 → 패 또는 버린 카드, 규칙 설정값).
    ///   원본에 바로 적용하는 단순 절차이고 반응 지점을 호출하지 않는다 (9.1).
    /// 문 1: ConsumeReserved — 실행되어 사용이 확정될 때 예약 구역 → 버린 카드.
    /// 문 2: WriteMove — 이전 구역이 장부와 같을 때만 옮긴다.
    /// TODO: 드로우 (덱 순서는 비공개 정보, 6.3).
    /// </summary>
    public static class CardSystem
    {
        // ---------------- 예약 절차 (원본) ----------------

        /// <summary>패에 있는 카드만 예약할 수 있다. 같은 카드를 두 번 예약할 수 없다 (9.2 [확정]).</summary>
        internal static bool Reserve(BattleState original, CardId card)
        {
            if (!original.Cards.TryGetZone(card, out var zone) || zone != CardZone.Hand) return false;
            Move(original, card, CardZone.Hand, CardZone.Reserved);
            return true;
        }

        /// <summary>실행 전 취소 (9.4). 갈 곳은 규칙 설정값 [잠정 · 디자인 확인: 패로 복귀].</summary>
        internal static void Release(BattleState original, CardId card, CardCancelDestination destination)
        {
            if (!original.Cards.TryGetZone(card, out var zone) || zone != CardZone.Reserved) return;
            Move(original, card, CardZone.Reserved, destination == CardCancelDestination.Hand ? CardZone.Hand : CardZone.Discard);
        }

        // ---------------- 문 1 ----------------

        public static void ConsumeReserved(RuleContext ctx, CardId card) =>
            ctx.Emit(new CardMoved(card, CardZone.Reserved, CardZone.Discard));

        // ---------------- 문 2 ----------------

        internal static bool WriteMove(BattleState state, CardMoved change, out string mismatch)
        {
            if (!state.Cards.TryGetZone(change.Card, out var zone))
            {
                mismatch = "카드가 장부에 없습니다";
                return false;
            }

            if (zone != change.From)
            {
                mismatch = $"이전 구역 불일치 (장부 {zone}, 기록 {change.From})";
                return false;
            }

            Move(state, change.Card, change.From, change.To);
            mismatch = null;
            return true;
        }

        private static void Move(BattleState state, CardId card, CardZone from, CardZone to)
        {
            state.Cards.MutableZone(from).Remove(card);
            state.Cards.MutableZone(to).Add(card);
        }
    }
}
