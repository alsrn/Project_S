using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectS.Core.State
{
    /// <summary>
    /// 맵 오브젝트 하나 (벽, 덫 등): HP·상태·숨김 여부. 변경 절차의 소유자는 MapObjectState 다.
    /// 위치는 격자 기록에 있다. 세부 효과는 [미정] (설계서 8.2).
    /// </summary>
    public sealed class MapObjectRecord
    {
        public MapObjectId Id { get; }
        public string Kind { get; }
        public Fixed MaxHp { get; }
        public Fixed Hp { get; internal set; }
        public bool IsDestroyed { get; internal set; }

        /// <summary>발견 전까지 존재 자체를 숨기는 요소인지 (설계서 6.2). 현재는 덫뿐 [잠정].</summary>
        public bool IsHidden { get; }

        internal MapObjectRecord(MapObjectId id, string kind, Fixed maxHp, bool isHidden)
        {
            Id = id;
            Kind = kind ?? throw new ArgumentNullException(nameof(kind));
            MaxHp = maxHp;
            Hp = maxHp;
            IsHidden = isHidden;
        }

        private MapObjectRecord(MapObjectRecord source)
        {
            Id = source.Id;
            Kind = source.Kind;
            MaxHp = source.MaxHp;
            Hp = source.Hp;
            IsDestroyed = source.IsDestroyed;
            IsHidden = source.IsHidden;
        }

        internal MapObjectRecord Clone() => new MapObjectRecord(this);

        public override string ToString() => $"{Kind}#{Id}";
    }

    public sealed class MapObjectsRecord
    {
        private readonly Dictionary<MapObjectId, MapObjectRecord> objects;
        private int lastIssuedId;

        internal MapObjectsRecord()
        {
            objects = new Dictionary<MapObjectId, MapObjectRecord>();
        }

        private MapObjectsRecord(MapObjectsRecord source)
        {
            objects = new Dictionary<MapObjectId, MapObjectRecord>(source.objects.Count);
            foreach (var pair in source.objects) objects.Add(pair.Key, pair.Value.Clone());
            lastIssuedId = source.lastIssuedId;
        }

        internal MapObjectsRecord Clone() => new MapObjectsRecord(this);

        public int Count => objects.Count;

        public IEnumerable<MapObjectRecord> All => objects.Values.OrderBy(o => o.Id);

        public bool TryGet(MapObjectId id, out MapObjectRecord mapObject) => objects.TryGetValue(id, out mapObject);

        public MapObjectRecord Get(MapObjectId id) =>
            objects.TryGetValue(id, out var mapObject) ? mapObject : throw new KeyNotFoundException($"오브젝트 {id} 가 장부에 없습니다");

        internal MapObjectId IssueId() => new MapObjectId(++lastIssuedId);

        internal void Add(MapObjectRecord mapObject) => objects.Add(mapObject.Id, mapObject);
    }
}
