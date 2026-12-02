namespace ProjectS.Core.Actions
{
    public enum TargetKind
    {
        Unit,
        Tile,
        MapObject,
        /// <summary>패의 카드 한 장 (복제·버릴 카드 고르기)</summary>
        Card,
    }

    /// <summary>
    /// 확정된 대상 하나 (설계서 4.6). 유닛 대상은 유닛 ID 를, 타일 대상은 확정 좌표를, 카드 대상은 카드 ID 를 유지한다.
    /// TODO(4.6): Snapshot / Reacquire 정책이 필요해지면 행동 정의에 선언한다.
    /// </summary>
    public readonly struct TargetRef
    {
        public readonly TargetKind Kind;
        public readonly UnitId Unit;
        public readonly MapObjectId MapObject;
        public readonly GridCoord Coord;
        public readonly CardId Card;

        private TargetRef(TargetKind kind, UnitId unit, MapObjectId mapObject, GridCoord coord, CardId card = default)
        {
            Kind = kind;
            Unit = unit;
            MapObject = mapObject;
            Coord = coord;
            Card = card;
        }

        public static TargetRef ForUnit(UnitId unit) => new TargetRef(TargetKind.Unit, unit, MapObjectId.None, default);
        public static TargetRef ForTile(GridCoord coord) => new TargetRef(TargetKind.Tile, UnitId.None, MapObjectId.None, coord);
        public static TargetRef ForMapObject(MapObjectId id) => new TargetRef(TargetKind.MapObject, UnitId.None, id, default);
        public static TargetRef ForCard(CardId card) => new TargetRef(TargetKind.Card, UnitId.None, MapObjectId.None, default, card);

        public override string ToString() => Kind switch
        {
            TargetKind.Unit => Unit.ToString(),
            TargetKind.MapObject => MapObject.ToString(),
            TargetKind.Card => Card.ToString(),
            _ => Coord.ToString(),
        };
    }
}
