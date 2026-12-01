using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.State;
using UnityEngine;

namespace ProjectS.Presentation.Flow
{
    /// <summary>
    /// 저장 데이터 (JSON, Application.persistentDataPath/save.json). 전투 밖의 기록만 둔다:
    /// 깬 스테이지, 발견 기록 (6.2 덫은 스테이지별 오브젝트 ID, 6.3 적 패시브는 적 정의 ID + 패시브 ID), 마지막 편성.
    /// 발견 기록은 껐다 켜도 유지된다 (14.3.1 잠정값 '저장 데이터').
    /// 전투 상태는 여기 두지 않는다 — 전투 상태는 장부에만 있다 (절대 규칙 1).
    /// </summary>
    public sealed class SaveStore
    {
        [Serializable]
        private sealed class StageTraps
        {
            public string stageId;
            public List<int> mapObjects = new List<int>();
        }

        [Serializable]
        private sealed class PassiveKey
        {
            public string unit;
            public string passive;
        }

        [Serializable]
        private sealed class CommonCount
        {
            public string cardId;
            public int count;
        }

        [Serializable]
        private sealed class DeckSlot
        {
            public List<CommonCount> cards = new List<CommonCount>();
        }

        [Serializable]
        private sealed class Data
        {
            public int version = 1;
            public List<string> clearedStages = new List<string>();
            public List<StageTraps> traps = new List<StageTraps>();
            public List<PassiveKey> passives = new List<PassiveKey>();
            public List<string> lastParty = new List<string>();
            public List<CommonCount> lastCommonDeck = new List<CommonCount>();
            public List<DeckSlot> deckSlots = new List<DeckSlot>();
            public int selectedDeck;
        }

        /// <summary>덱 변경 창의 덱 슬롯 수 (시안 기준 5개) [임시 해석].</summary>
        public const int DeckSlotCount = 5;

        private readonly string path;
        private Data data = new Data();

        public SaveStore(string path)
        {
            this.path = path;
            Load();
        }

        public static SaveStore Default() => new SaveStore(Path.Combine(Application.persistentDataPath, "save.json"));

        public bool IsCleared(string stageId) => data.clearedStages.Contains(stageId);

        public void MarkCleared(string stageId)
        {
            if (!data.clearedStages.Contains(stageId)) data.clearedStages.Add(stageId);
            Save();
        }

        public IEnumerable<MapObjectId> DiscoveredMapObjects(string stageId) =>
            data.traps.FirstOrDefault(t => t.stageId == stageId)?.mapObjects.Select(v => new MapObjectId(v)) ??
            Enumerable.Empty<MapObjectId>();

        public IEnumerable<PassiveDiscoveryKey> DiscoveredPassives() =>
            data.passives.Select(p => new PassiveDiscoveryKey(p.unit, p.passive));

        /// <summary>전투가 끝날 때 발견 기록을 더한다 (지우지 않는다).</summary>
        public void AddDiscoveries(string stageId, IEnumerable<MapObjectId> mapObjects, IEnumerable<PassiveDiscoveryKey> passives)
        {
            var traps = data.traps.FirstOrDefault(t => t.stageId == stageId);
            if (traps == null) data.traps.Add(traps = new StageTraps { stageId = stageId });
            foreach (var id in mapObjects)
                if (!traps.mapObjects.Contains(id.Value)) traps.mapObjects.Add(id.Value);
            foreach (var key in passives)
                if (!data.passives.Any(p => p.unit == key.UnitDefinitionId && p.passive == key.PassiveId))
                    data.passives.Add(new PassiveKey { unit = key.UnitDefinitionId, passive = key.PassiveId });
            Save();
        }

        public IReadOnlyList<string> LastParty => data.lastParty;

        public int? LastCommonCount(string cardId) => data.lastCommonDeck.FirstOrDefault(c => c.cardId == cardId)?.count;

        public void RememberSelection(IEnumerable<string> party, IEnumerable<KeyValuePair<string, int>> commonDeck)
        {
            data.lastParty = party.ToList();
            data.lastCommonDeck = commonDeck.Select(p => new CommonCount { cardId = p.Key, count = p.Value }).ToList();
            Save();
        }

        public int SelectedDeck => Mathf.Clamp(data.selectedDeck, 0, DeckSlotCount - 1);

        /// <summary>덱 슬롯에 적힌 공용 카드 장 수. 저장한 적 없는 슬롯·카드는 null.</summary>
        public int? DeckSlotCopies(int slot, string cardId) =>
            slot >= 0 && slot < data.deckSlots.Count ? data.deckSlots[slot].cards.FirstOrDefault(c => c.cardId == cardId)?.count : null;

        /// <summary>덱 슬롯 전부와 고른 슬롯을 저장한다. 고른 슬롯은 '마지막 공용 덱'으로도 적는다.</summary>
        public void SaveDeckSlots(IReadOnlyList<IEnumerable<KeyValuePair<string, int>>> slots, int selected)
        {
            data.deckSlots = slots.Select(s => new DeckSlot { cards = s.Select(p => new CommonCount { cardId = p.Key, count = p.Value }).ToList() }).ToList();
            data.selectedDeck = Mathf.Clamp(selected, 0, DeckSlotCount - 1);
            if (data.selectedDeck < data.deckSlots.Count) data.lastCommonDeck = data.deckSlots[data.selectedDeck].cards.ToList();
            Save();
        }

        /// <summary>저장 데이터 지우기 (디버그용).</summary>
        public void Reset()
        {
            data = new Data();
            Save();
        }

        private void Load()
        {
            try
            {
                if (File.Exists(path)) data = JsonUtility.FromJson<Data>(File.ReadAllText(path)) ?? new Data();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[저장] 읽기 실패 — 새로 시작합니다: {e.Message}");
                data = new Data();
            }
        }

        private void Save()
        {
            try
            {
                File.WriteAllText(path, JsonUtility.ToJson(data, true));
            }
            catch (Exception e)
            {
                Debug.LogError($"[저장] 쓰기 실패: {e.Message}");
            }
        }
    }
}
