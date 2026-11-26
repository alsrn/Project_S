using System;
using System.Collections.Generic;

namespace ProjectS.Core.State
{
    /// <summary>카드 한 장. Owner 가 없으면 공용 카드.</summary>
    public readonly struct CardRecord
    {
        public readonly CardId Id;
        public readonly string DefinitionId;
        public readonly UnitId Owner;

        public CardRecord(CardId id, string definitionId, UnitId owner)
        {
            Id = id;
            DefinitionId = definitionId;
            Owner = owner;
        }
    }

    public enum CardZone
    {
        Deck,
        Hand,
        /// <summary>Commit 한 카드가 실행될 때까지 머무는 구역 (설계서 9.2)</summary>
        Reserved,
        Discard,
    }

    /// <summary>
    /// 카드 영역 기록: 덱·패·예약 구역·버린 카드. 변경 절차의 소유자는 CardSystem 이다.
    /// 덱 순서는 비공개 정보다 (설계서 6.3). 현재는 플레이어 카드만 둔다.
    /// </summary>
    public sealed class CardZoneRecord
    {
        private readonly Dictionary<CardId, CardRecord> cards;
        private readonly List<CardId> deck;
        private readonly List<CardId> hand;
        private readonly List<CardId> reserved;
        private readonly List<CardId> discard;
        private int lastIssuedId;

        internal CardZoneRecord()
        {
            cards = new Dictionary<CardId, CardRecord>();
            deck = new List<CardId>();
            hand = new List<CardId>();
            reserved = new List<CardId>();
            discard = new List<CardId>();
        }

        private CardZoneRecord(CardZoneRecord source)
        {
            cards = new Dictionary<CardId, CardRecord>(source.cards);
            deck = new List<CardId>(source.deck);
            hand = new List<CardId>(source.hand);
            reserved = new List<CardId>(source.reserved);
            discard = new List<CardId>(source.discard);
            lastIssuedId = source.lastIssuedId;
        }

        internal CardZoneRecord Clone() => new CardZoneRecord(this);

        public bool TryGet(CardId id, out CardRecord card) => cards.TryGetValue(id, out card);

        public IReadOnlyList<CardId> Zone(CardZone zone) => MutableZone(zone);

        /// <summary>카드가 지금 있는 구역. 장부에 없는 카드면 false.</summary>
        public bool TryGetZone(CardId id, out CardZone zone)
        {
            foreach (CardZone z in Enum.GetValues(typeof(CardZone)))
            {
                if (!MutableZone(z).Contains(id)) continue;
                zone = z;
                return true;
            }

            zone = default;
            return false;
        }

        internal List<CardId> MutableZone(CardZone zone) => zone switch
        {
            CardZone.Deck => deck,
            CardZone.Hand => hand,
            CardZone.Reserved => reserved,
            CardZone.Discard => discard,
            _ => throw new ArgumentOutOfRangeException(nameof(zone)),
        };

        internal CardId IssueId() => new CardId(++lastIssuedId);

        /// <summary>관측 장부에서 카드 영역을 통째로 지울 때만 쓴다 (적 진영의 관측 장부, 6.3).</summary>
        internal void ClearAll()
        {
            cards.Clear();
            deck.Clear();
            hand.Clear();
            reserved.Clear();
            discard.Clear();
        }

        internal void Add(CardRecord card, CardZone zone)
        {
            cards.Add(card.Id, card);
            MutableZone(zone).Add(card.Id);
        }
    }
}
