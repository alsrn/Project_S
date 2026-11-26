using System;
using System.Collections.Generic;

namespace ProjectS.Core.Passives
{
    /// <summary>
    /// 패시브 ID → 패시브 클래스, 상태이상 ID → 상태이상 클래스. 만든 뒤에는 바뀌지 않는다
    /// (두 클래스 모두 상태가 없으므로 공유해도 된다). 패시브가 붙이는 상태이상(PassiveBehavior.Statuses)은 자동으로 등록된다.
    /// 장부 밖의 정의 데이터다. 패시브와 캐릭터의 연결 방식은 [미정] (설계서 12.1).
    /// </summary>
    public sealed class PassiveCatalog
    {
        public static PassiveCatalog Empty { get; } = new PassiveCatalog(Array.Empty<PassiveBehavior>());

        private readonly Dictionary<string, PassiveBehavior> passives = new Dictionary<string, PassiveBehavior>();
        private readonly Dictionary<string, StatusBehavior> statuses = new Dictionary<string, StatusBehavior>();

        public PassiveCatalog(IEnumerable<PassiveBehavior> behaviors, IEnumerable<StatusBehavior> extraStatuses = null)
        {
            foreach (var behavior in behaviors)
            {
                if (passives.ContainsKey(behavior.Id))
                    throw new ArgumentException($"패시브 ID 중복: {behavior.Id}");
                passives.Add(behavior.Id, behavior);
                foreach (var status in behavior.Statuses) AddStatus(status);
            }

            if (extraStatuses != null)
                foreach (var status in extraStatuses) AddStatus(status);
        }

        public bool IsEmpty => passives.Count == 0 && statuses.Count == 0;

        public bool TryGet(string id, out PassiveBehavior behavior) => passives.TryGetValue(id, out behavior);

        public bool TryGetStatus(string id, out StatusBehavior behavior) => statuses.TryGetValue(id, out behavior);

        private void AddStatus(StatusBehavior status)
        {
            if (statuses.TryGetValue(status.Id, out var existing))
            {
                if (existing.GetType() != status.GetType())
                    throw new ArgumentException($"상태이상 ID 중복: {status.Id}");
                return;
            }

            statuses.Add(status.Id, status);
        }
    }
}
