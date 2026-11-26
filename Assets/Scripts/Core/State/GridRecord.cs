using System;
using System.Collections.Generic;

namespace ProjectS.Core.State
{
    public enum OccupantKind
    {
        None,
        Unit,
        MapObject,
    }

    /// <summary>타일 하나를 차지한 엔티티. 값 타입이라 복사해도 공유되지 않는다.</summary>
    public readonly struct OccupantRef : IEquatable<OccupantRef>
    {
        public readonly OccupantKind Kind;
        public readonly int Id;

        private OccupantRef(OccupantKind kind, int id)
        {
            Kind = kind;
            Id = id;
        }

        public static OccupantRef None => default;
        public static OccupantRef ForUnit(UnitId id) => new OccupantRef(OccupantKind.Unit, id.Value);
        public static OccupantRef ForMapObject(MapObjectId id) => new OccupantRef(OccupantKind.MapObject, id.Value);

        public bool IsEmpty => Kind == OccupantKind.None;
        public UnitId UnitId => Kind == OccupantKind.Unit ? new UnitId(Id) : UnitId.None;
        public MapObjectId MapObjectId => Kind == OccupantKind.MapObject ? new MapObjectId(Id) : MapObjectId.None;

        public bool Equals(OccupantRef other) => Kind == other.Kind && Id == other.Id;
        public override bool Equals(object obj) => obj is OccupantRef other && Equals(other);
        public override int GetHashCode() => ((int)Kind * 397) ^ Id;
        public override string ToString() => Kind switch
        {
            OccupantKind.Unit => UnitId.ToString(),
            OccupantKind.MapObject => MapObjectId.ToString(),
            _ => "-",
        };
    }

    /// <summary>
    /// 타일 속성. 벽·특수 타일 등 세부 기믹은 [미정] (설계서 8.2) — 필요한 만큼 필드를 늘린다.
    /// </summary>
    public readonly struct TileRecord
    {
        public readonly bool IsWalkable;

        public TileRecord(bool isWalkable)
        {
            IsWalkable = isWalkable;
        }
    }

    /// <summary>
    /// 격자 기록: 타일 속성, 점유, 유닛·오브젝트의 현재 위치. 변경 절차의 소유자는 GridSystem 이다.
    /// 위치(unitPositions/objectPositions)가 원본이고, occupants 는 위치에서 파생된 색인이다.
    /// 둘은 아래 internal 함수로만 함께 바뀐다.
    /// TODO: 다중 타일 오브젝트 (설계서 8.2 [미정]).
    /// </summary>
    public sealed class GridRecord
    {
        private readonly TileRecord[] tiles;
        private readonly OccupantRef[] occupants;
        private readonly Dictionary<UnitId, GridCoord> unitPositions;
        private readonly Dictionary<MapObjectId, GridCoord> objectPositions;

        public int Width { get; }
        public int Height { get; }

        internal GridRecord(int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException($"잘못된 격자 크기 {width}x{height}");
            Width = width;
            Height = height;
            tiles = new TileRecord[width * height];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = new TileRecord(true);
            occupants = new OccupantRef[width * height];
            unitPositions = new Dictionary<UnitId, GridCoord>();
            objectPositions = new Dictionary<MapObjectId, GridCoord>();
        }

        private GridRecord(GridRecord source)
        {
            Width = source.Width;
            Height = source.Height;
            tiles = (TileRecord[])source.tiles.Clone();
            occupants = (OccupantRef[])source.occupants.Clone();
            unitPositions = new Dictionary<UnitId, GridCoord>(source.unitPositions);
            objectPositions = new Dictionary<MapObjectId, GridCoord>(source.objectPositions);
        }

        internal GridRecord Clone() => new GridRecord(this);

        public bool IsInside(GridCoord c) => c.X >= 0 && c.X < Width && c.Y >= 0 && c.Y < Height;

        public TileRecord GetTile(GridCoord c) => tiles[Index(c)];

        public OccupantRef GetOccupant(GridCoord c) => IsInside(c) ? occupants[Index(c)] : OccupantRef.None;

        public bool TryGetPosition(UnitId unit, out GridCoord coord) => unitPositions.TryGetValue(unit, out coord);

        public bool TryGetPosition(MapObjectId mapObject, out GridCoord coord) => objectPositions.TryGetValue(mapObject, out coord);

        public bool IsOnGrid(UnitId unit) => unitPositions.ContainsKey(unit);

        /// <summary>이 칸에 놓인 맵 오브젝트 전부 (점유하는 벽과 점유하지 않는 덫 모두). ID 순서.</summary>
        public IEnumerable<MapObjectId> MapObjectsAt(GridCoord c)
        {
            var found = new List<MapObjectId>();
            foreach (var pair in objectPositions)
                if (pair.Value == c) found.Add(pair.Key);
            found.Sort((a, b) => a.Value.CompareTo(b.Value));
            return found;
        }

        // ---- GridSystem 전용 저수준 쓰기 (위치와 점유 색인을 함께 갱신) ----

        internal void SetTile(GridCoord c, TileRecord tile) => tiles[Index(c)] = tile;

        internal void PlaceUnit(UnitId unit, GridCoord c)
        {
            unitPositions[unit] = c;
            occupants[Index(c)] = OccupantRef.ForUnit(unit);
        }

        /// <summary>
        /// 다른 유닛이 있는 칸을 지나가는 중 (아군 통과, 설계서 8.2). 위치만 적고 점유 색인은 원래 유닛에게 둔다.
        /// 다음 칸으로 옮길 때 RemoveUnit 은 자기 점유가 아니므로 색인을 건드리지 않는다.
        /// </summary>
        internal void PlaceUnitPassing(UnitId unit, GridCoord c)
        {
            Index(c);
            unitPositions[unit] = c;
        }

        internal void RemoveUnit(UnitId unit)
        {
            if (!unitPositions.TryGetValue(unit, out var c)) return;
            unitPositions.Remove(unit);
            if (occupants[Index(c)].Equals(OccupantRef.ForUnit(unit))) occupants[Index(c)] = OccupantRef.None;
        }

        internal void PlaceMapObject(MapObjectId mapObject, GridCoord c)
        {
            objectPositions[mapObject] = c;
            occupants[Index(c)] = OccupantRef.ForMapObject(mapObject);
        }

        /// <summary>칸을 점유하지 않는 오브젝트(덫). 위치만 적는다 — 유닛이 그 칸에 들어설 수 있다.</summary>
        internal void PlaceFloorObject(MapObjectId mapObject, GridCoord c)
        {
            Index(c);
            objectPositions[mapObject] = c;
        }

        internal void RemoveMapObject(MapObjectId mapObject)
        {
            if (!objectPositions.TryGetValue(mapObject, out var c)) return;
            objectPositions.Remove(mapObject);
            if (occupants[Index(c)].Equals(OccupantRef.ForMapObject(mapObject))) occupants[Index(c)] = OccupantRef.None;
        }

        private int Index(GridCoord c)
        {
            if (!IsInside(c)) throw new ArgumentOutOfRangeException(nameof(c), $"맵 밖의 좌표 {c}");
            return c.Y * Width + c.X;
        }
    }
}
