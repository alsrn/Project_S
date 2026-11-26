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

        /// <summary>
        /// 발견 전까지 존재 자체를 숨기는 요소인지 (설계서 6.2). 현재는 덫뿐 [잠정] — 숨김 요소 = 덫으로 다룬다.
        /// 이 값은 '숨김 요소인가'라는 정의이고 바뀌지 않는다. 발견 여부는 장부의 발견 기록에 있다.
        /// 덫은 칸을 점유하지 않는다 (칸 위에 깔려 있고 유닛이 그 칸에 들어설 수 있다).
        /// </summary>
        public bool IsHidden { get; }

        /// <summary>덫이 이미 발동했는지. 발동한 덫은 남아 있지만 다시 작동하지 않는다 (CLAUDE.md 「v3 반영 전 변경」).</summary>
        public bool IsTriggered { get; internal set; }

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
            IsTriggered = source.IsTriggered;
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

        /// <summary>관측 장부에서 모르는 요소를 지울 때만 쓴다 (VisibilitySystem, 6.2).</summary>
        internal void Remove(MapObjectId id) => objects.Remove(id);
    }
}
