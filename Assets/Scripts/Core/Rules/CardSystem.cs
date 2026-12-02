using System.Collections.Generic;
using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 카드 영역 기록의 소유 로직 (설계서 9.2). 패턴은 ResourceSystem 과 같다.
    /// 예약 절차: Reserve(패 → 예약 구역) / Release(예약 구역 → 패 또는 버린 카드, 규칙 설정값).
    ///   원본에 바로 적용하는 단순 절차이고 반응 지점을 호출하지 않는다 (9.1).
    /// 문 1: ConsumeReserved — 실행되어 사용이 확정될 때 예약 구역 → 버린 카드.
    ///   Draw — 덱 맨 위 → 패. 덱이 비면 버린 더미를 실행 맥락의 무작위로 섞어 덱으로 (섞은 순서대로 기록되므로 문 2 가 그대로 재현한다).
    /// 문 2: WriteMove — 이전 구역이 장부와 같을 때만 옮긴다. 옮긴 카드는 그 구역의 맨 뒤에 붙는다.
    ///   DiscardExcess — 패 한도를 넘는 만큼 먼저 뽑은 카드(패의 앞쪽)부터 버린 카드로.
    /// 덱 순서는 비공개 정보다 (6.3). 패의 순서는 들어온 순서다 (예약이 풀려 돌아온 카드는 맨 뒤).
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

        /// <summary>
        /// 사용 확정: 예약 구역 → 버린 카드, 그리고 '마지막으로 사용한 카드'로 적는다 (재충전).
        /// 효과가 이미 카드를 다른 곳으로 옮겼으면(복제는 패로 돌아간다) 옮기지 않는다.
        /// </summary>
        public static void ConsumeReserved(RuleContext ctx, CardId card)
        {
            var cards = ctx.State.Cards;
            if (cards.TryGetZone(card, out var zone) && zone == CardZone.Reserved)
                ctx.Emit(new CardMoved(card, CardZone.Reserved, CardZone.Discard));
            if (cards.LastUsed != card) ctx.Emit(new LastUsedCardChanged(cards.LastUsed, card));
        }

        /// <summary>카드를 지금 구역에서 to 로 옮긴다 (효과용). 장부에 없거나 이미 그 구역이면 아무것도 하지 않는다.</summary>
        public static void Move(RuleContext ctx, CardId card, CardZone to)
        {
            if (!ctx.State.Cards.TryGetZone(card, out var from) || from == to) return;
            ctx.Emit(new CardMoved(card, from, to));
        }

        /// <summary>카드의 정의·주인을 바꾼다 (복제).</summary>
        public static void Redefine(RuleContext ctx, CardId card, string definitionId, UnitId owner)
        {
            if (!ctx.State.Cards.TryGet(card, out var record)) return;
            if (record.DefinitionId == definitionId && record.Owner == owner) return;
            ctx.Emit(new CardRedefined(card, record.DefinitionId, record.Owner, definitionId, owner));
        }

        /// <summary>패에서 count 장을 실행 맥락의 무작위로 골라 버린다 (전략 변경). 버린 장수를 돌려준다.</summary>
        public static int DiscardRandom(RuleContext ctx, int count)
        {
            var hand = new List<CardId>(ctx.State.Cards.Zone(CardZone.Hand));
            int discarded = 0;
            for (; discarded < count && hand.Count > 0; discarded++)
            {
                int i = ctx.Random.Range(hand.Count);
                ctx.Emit(new CardMoved(hand[i], CardZone.Hand, CardZone.Discard));
                hand.RemoveAt(i);
            }

            return discarded;
        }

        /// <summary>카드를 count 장 뽑는다. 덱과 버린 더미가 모두 비면 남은 만큼만 뽑는다. 실제로 뽑은 장수를 돌려준다.</summary>
        public static int Draw(RuleContext ctx, int count)
        {
            int drawn = 0;
            for (int i = 0; i < count; i++)
            {
                var deck = ctx.State.Cards.Zone(CardZone.Deck);
                if (deck.Count == 0)
                {
                    ShuffleDiscardIntoDeck(ctx);
                    deck = ctx.State.Cards.Zone(CardZone.Deck);
                    if (deck.Count == 0) break;
                }

                ctx.Emit(new CardMoved(deck[0], CardZone.Deck, CardZone.Hand));
                drawn++;
            }

            return drawn;
        }

        /// <summary>패가 limit 장을 넘으면 넘는 만큼 먼저 뽑은 카드부터 버린다. 버린 장수를 돌려준다.</summary>
        public static int DiscardExcess(RuleContext ctx, int limit)
        {
            var hand = new List<CardId>(ctx.State.Cards.Zone(CardZone.Hand));
            int excess = hand.Count - limit;
            for (int i = 0; i < excess; i++) ctx.Emit(new CardMoved(hand[i], CardZone.Hand, CardZone.Discard));
            return excess > 0 ? excess : 0;
        }

        private static void ShuffleDiscardIntoDeck(RuleContext ctx)
        {
            var pile = new List<CardId>(ctx.State.Cards.Zone(CardZone.Discard));
            for (int i = pile.Count - 1; i > 0; i--)
            {
                int j = ctx.Random.Range(i + 1);
                (pile[i], pile[j]) = (pile[j], pile[i]);
            }

            foreach (var card in pile) ctx.Emit(new CardMoved(card, CardZone.Discard, CardZone.Deck));
        }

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

        internal static bool WriteRedefine(BattleState state, CardRedefined change, out string mismatch)
        {
            if (!state.Cards.TryGet(change.Card, out var record))
            {
                mismatch = "카드가 장부에 없습니다";
                return false;
            }

            if (record.DefinitionId != change.DefinitionBefore || record.Owner != change.OwnerBefore)
            {
                mismatch = $"이전 값 불일치 (장부 {record.DefinitionId}, 기록 {change.DefinitionBefore})";
                return false;
            }

            state.Cards.Replace(new CardRecord(change.Card, change.DefinitionAfter, change.OwnerAfter));
            mismatch = null;
            return true;
        }

        internal static bool WriteLastUsed(BattleState state, LastUsedCardChanged change, out string mismatch)
        {
            if (state.Cards.LastUsed != change.Before)
            {
                mismatch = $"이전 값 불일치 (장부 {state.Cards.LastUsed}, 기록 {change.Before})";
                return false;
            }

            state.Cards.LastUsed = change.After;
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
