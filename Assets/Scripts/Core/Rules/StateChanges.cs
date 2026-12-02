using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 결과 묶음에 쌓이는 상태 변화 하나 (설계서 2.3, 2.4). 만들어진 뒤에는 바뀌지 않는다.
    /// 기록 형식: 수량(HP, 자원)은 최종값이 아니라 변화량, 위치·상태는 이전 값 → 새 값.
    /// 실제 쓰기는 각 하위 기록의 소유 로직이 한다. 사본 계산(문 1)과 결과 반영(문 2)이 같은 쓰기 함수를 쓰므로
    /// 사본에 적힌 결과와 원본에 반영된 결과가 어긋나지 않는다.
    /// </summary>
    public abstract class StateChange
    {
        /// <summary>
        /// 이 변화를 장부에 적는다. 규칙·연쇄·반응 지점을 호출하지 않는다.
        /// 정합성(대상이 있는지, 이전 값이 맞는지)이 어긋나면 아무것도 쓰지 않고 false.
        /// </summary>
        internal abstract bool Write(BattleState state, out string mismatch);
    }

    /// <summary>유닛 HP 변화량. 피해는 음수.</summary>
    public sealed class UnitHpChanged : StateChange
    {
        public UnitId Unit { get; }
        public Fixed Delta { get; }

        public UnitHpChanged(UnitId unit, Fixed delta)
        {
            Unit = unit;
            Delta = delta;
        }

        internal override bool Write(BattleState state, out string mismatch) => UnitState.WriteHp(state, this, out mismatch);
        public override string ToString() => $"{Unit} HP {(Delta >= Fixed.Zero ? "+" : "")}{Delta}";
    }

    /// <summary>유닛 쓰러짐 상태 이전 값 → 새 값.</summary>
    public sealed class UnitDefeatedChanged : StateChange
    {
        public UnitId Unit { get; }
        public bool Before { get; }
        public bool After { get; }

        public UnitDefeatedChanged(UnitId unit, bool before, bool after)
        {
            Unit = unit;
            Before = before;
            After = after;
        }

        internal override bool Write(BattleState state, out string mismatch) => UnitState.WriteDefeated(state, this, out mismatch);
        public override string ToString() => $"{Unit} 쓰러짐 {Before} → {After}";
    }

    /// <summary>
    /// 유닛 위치 이전 값 → 새 값. null 은 격자 밖 (사망으로 점유 해제 등).
    /// IsPassing: 다른 유닛이 있는 칸을 지나가는 중이라 점유는 하지 않는다 (아군 통과, 8.2).
    /// </summary>
    public sealed class UnitPositionChanged : StateChange
    {
        public UnitId Unit { get; }
        public GridCoord? From { get; }
        public GridCoord? To { get; }
        public bool IsPassing { get; }

        public UnitPositionChanged(UnitId unit, GridCoord? from, GridCoord? to, bool isPassing = false)
        {
            Unit = unit;
            From = from;
            To = to;
            IsPassing = isPassing;
        }

        internal override bool Write(BattleState state, out string mismatch) => GridSystem.WriteUnitPosition(state, this, out mismatch);
        public override string ToString() =>
            $"{Unit} 위치 {From?.ToString() ?? "격자 밖"} → {To?.ToString() ?? "격자 밖"}{(IsPassing ? " (통과)" : "")}";
    }

    /// <summary>맵 오브젝트 HP 변화량. 피해는 음수.</summary>
    public sealed class MapObjectHpChanged : StateChange
    {
        public MapObjectId MapObject { get; }
        public Fixed Delta { get; }

        public MapObjectHpChanged(MapObjectId mapObject, Fixed delta)
        {
            MapObject = mapObject;
            Delta = delta;
        }

        internal override bool Write(BattleState state, out string mismatch) => MapObjectState.WriteHp(state, this, out mismatch);
        public override string ToString() => $"{MapObject} HP {(Delta >= Fixed.Zero ? "+" : "")}{Delta}";
    }

    /// <summary>맵 오브젝트 파괴 상태 이전 값 → 새 값.</summary>
    public sealed class MapObjectDestroyedChanged : StateChange
    {
        public MapObjectId MapObject { get; }
        public bool Before { get; }
        public bool After { get; }

        public MapObjectDestroyedChanged(MapObjectId mapObject, bool before, bool after)
        {
            MapObject = mapObject;
            Before = before;
            After = after;
        }

        internal override bool Write(BattleState state, out string mismatch) =>
            MapObjectState.WriteDestroyed(state, this, out mismatch);
        public override string ToString() => $"{MapObject} 파괴 {Before} → {After}";
    }

    /// <summary>맵 오브젝트 위치 이전 값 → 새 값. null 은 격자 밖 (파괴로 점유 해제).</summary>
    public sealed class MapObjectPositionChanged : StateChange
    {
        public MapObjectId MapObject { get; }
        public GridCoord? From { get; }
        public GridCoord? To { get; }

        public MapObjectPositionChanged(MapObjectId mapObject, GridCoord? from, GridCoord? to)
        {
            MapObject = mapObject;
            From = from;
            To = to;
        }

        internal override bool Write(BattleState state, out string mismatch) =>
            GridSystem.WriteMapObjectPosition(state, this, out mismatch);
        public override string ToString() =>
            $"{MapObject} 위치 {From?.ToString() ?? "격자 밖"} → {To?.ToString() ?? "격자 밖"}";
    }

    /// <summary>덫 발동 상태 이전 값 → 새 값.</summary>
    public sealed class MapObjectTriggeredChanged : StateChange
    {
        public MapObjectId MapObject { get; }
        public bool Before { get; }
        public bool After { get; }

        public MapObjectTriggeredChanged(MapObjectId mapObject, bool before, bool after)
        {
            MapObject = mapObject;
            Before = before;
            After = after;
        }

        internal override bool Write(BattleState state, out string mismatch) =>
            MapObjectState.WriteTriggered(state, this, out mismatch);
        public override string ToString() => $"{MapObject} 발동 {Before} → {After}";
    }

    /// <summary>숨김 요소의 발견 (6.2). 발견 기록에 더한다 — 발견은 되돌리지 않는다.</summary>
    public sealed class MapObjectDiscovered : StateChange
    {
        public MapObjectId MapObject { get; }

        public MapObjectDiscovered(MapObjectId mapObject)
        {
            MapObject = mapObject;
        }

        internal override bool Write(BattleState state, out string mismatch) =>
            MapObjectState.WriteDiscovered(state, this, out mismatch);
        public override string ToString() => $"{MapObject} 발견";
    }

    /// <summary>적 패시브의 발견 (6.3). 발견 기록에 더한다 — 발견은 되돌리지 않는다.</summary>
    public sealed class PassiveDiscovered : StateChange
    {
        public PassiveDiscoveryKey Key { get; }

        public PassiveDiscovered(PassiveDiscoveryKey key)
        {
            Key = key;
        }

        internal override bool Write(BattleState state, out string mismatch) =>
            Visibility.VisibilitySystem.WritePassiveDiscovered(state, this, out mismatch);
        public override string ToString() => $"패시브 {Key} 발견";
    }

    /// <summary>패시브 상태 칸 이전 값 → 새 값 (12.2). null 은 칸이 없음.</summary>
    public sealed class PassiveSlotChanged : StateChange
    {
        public UnitId Unit { get; }
        public string Key { get; }
        public PassiveValue? Before { get; }
        public PassiveValue? After { get; }

        public PassiveSlotChanged(UnitId unit, string key, PassiveValue? before, PassiveValue? after)
        {
            Unit = unit;
            Key = key;
            Before = before;
            After = after;
        }

        internal override bool Write(BattleState state, out string mismatch) => UnitState.WritePassiveSlot(state, this, out mismatch);
        public override string ToString() => $"{Unit} 패시브 칸 {Key} {Before?.ToString() ?? "없음"} → {After?.ToString() ?? "없음"}";
    }

    /// <summary>상태이상 이전 값 → 새 값 (StatusId·출처가 같은 칸 하나). null 은 상태이상이 없음.</summary>
    public sealed class UnitStatusChanged : StateChange
    {
        public UnitId Unit { get; }
        public string StatusId { get; }
        public UnitId Source { get; }
        public StatusRecord? Before { get; }
        public StatusRecord? After { get; }

        public UnitStatusChanged(UnitId unit, string statusId, UnitId source, StatusRecord? before, StatusRecord? after)
        {
            Unit = unit;
            StatusId = statusId;
            Source = source;
            Before = before;
            After = after;
        }

        internal override bool Write(BattleState state, out string mismatch) => UnitState.WriteStatus(state, this, out mismatch);
        public override string ToString() => $"{Unit} 상태이상 {Before?.ToString() ?? "없음"} → {After?.ToString() ?? "없음"}";
    }

    /// <summary>턴 기록 이전 값 → 새 값 (진영과 턴 수).</summary>
    public sealed class TurnChanged : StateChange
    {
        public Team TeamBefore { get; }
        public Team TeamAfter { get; }
        public int NumberBefore { get; }
        public int NumberAfter { get; }

        public TurnChanged(Team teamBefore, Team teamAfter, int numberBefore, int numberAfter)
        {
            TeamBefore = teamBefore;
            TeamAfter = teamAfter;
            NumberBefore = numberBefore;
            NumberAfter = numberAfter;
        }

        internal override bool Write(BattleState state, out string mismatch) => TurnManager.WriteTurn(state, this, out mismatch);
        public override string ToString() => $"턴 {TeamBefore} {NumberBefore} → {TeamAfter} {NumberAfter}";
    }

    /// <summary>카드의 구역 이전 값 → 새 값 (예약 구역 → 버린 카드 등, 설계서 9.2).</summary>
    public sealed class CardMoved : StateChange
    {
        public CardId Card { get; }
        public CardZone From { get; }
        public CardZone To { get; }

        public CardMoved(CardId card, CardZone from, CardZone to)
        {
            Card = card;
            From = from;
            To = to;
        }

        internal override bool Write(BattleState state, out string mismatch) => CardSystem.WriteMove(state, this, out mismatch);
        public override string ToString() => $"{Card} {From} → {To}";
    }

    /// <summary>카드의 정의·주인 이전 값 → 새 값 (복제: 복제 카드가 고른 카드로 바뀐다).</summary>
    public sealed class CardRedefined : StateChange
    {
        public CardId Card { get; }
        public string DefinitionBefore { get; }
        public UnitId OwnerBefore { get; }
        public string DefinitionAfter { get; }
        public UnitId OwnerAfter { get; }

        public CardRedefined(CardId card, string definitionBefore, UnitId ownerBefore, string definitionAfter, UnitId ownerAfter)
        {
            Card = card;
            DefinitionBefore = definitionBefore;
            OwnerBefore = ownerBefore;
            DefinitionAfter = definitionAfter;
            OwnerAfter = ownerAfter;
        }

        internal override bool Write(BattleState state, out string mismatch) => CardSystem.WriteRedefine(state, this, out mismatch);
        public override string ToString() => $"{Card} {DefinitionBefore}({OwnerBefore}) → {DefinitionAfter}({OwnerAfter})";
    }

    /// <summary>'마지막으로 사용한 카드' 이전 값 → 새 값 (재충전).</summary>
    public sealed class LastUsedCardChanged : StateChange
    {
        public CardId Before { get; }
        public CardId After { get; }

        public LastUsedCardChanged(CardId before, CardId after)
        {
            Before = before;
            After = after;
        }

        internal override bool Write(BattleState state, out string mismatch) => CardSystem.WriteLastUsed(state, this, out mismatch);
        public override string ToString() => $"마지막 사용 카드 {Before} → {After}";
    }

    /// <summary>자원의 현재량·예약량 변화량. 예약분 소모는 현재 −n, 예약 −n 이다.</summary>
    public sealed class ResourceChanged : StateChange
    {
        public ResourceKey Key { get; }
        public int CurrentDelta { get; }
        public int ReservedDelta { get; }

        public ResourceChanged(ResourceKey key, int currentDelta, int reservedDelta)
        {
            Key = key;
            CurrentDelta = currentDelta;
            ReservedDelta = reservedDelta;
        }

        internal override bool Write(BattleState state, out string mismatch) => ResourceSystem.WriteChange(state, this, out mismatch);
        public override string ToString() => $"{Key} 현재 {CurrentDelta:+0;-0;0}, 예약 {ReservedDelta:+0;-0;0}";
    }
}
