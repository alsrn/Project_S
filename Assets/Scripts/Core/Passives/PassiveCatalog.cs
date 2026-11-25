using System;
using System.Collections.Generic;

namespace ProjectS.Core.Passives
{
    /// <summary>
    /// 패시브 ID → 패시브 클래스. 만든 뒤에는 바뀌지 않는다 (패시브 클래스는 상태가 없으므로 공유해도 된다).
    /// 장부 밖의 정의 데이터다. 패시브와 캐릭터의 연결 방식은 [미정] (설계서 12.1).
    /// </summary>
    public sealed class PassiveCatalog
    {
        public static PassiveCatalog Empty { get; } = new PassiveCatalog(Array.Empty<PassiveBehavior>());

        private readonly Dictionary<string, PassiveBehavior> passives = new Dictionary<string, PassiveBehavior>();

        public PassiveCatalog(IEnumerable<PassiveBehavior> behaviors)
        {
            foreach (var behavior in behaviors)
            {
                if (passives.ContainsKey(behavior.Id))
                    throw new ArgumentException($"패시브 ID 중복: {behavior.Id}");
                passives.Add(behavior.Id, behavior);
            }
        }

        public bool IsEmpty => passives.Count == 0;

        public bool TryGet(string id, out PassiveBehavior behavior) => passives.TryGetValue(id, out behavior);
    }
}
