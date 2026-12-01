using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Presentation.Battle;
using ProjectS.Presentation.Definitions;
using UnityEngine;

namespace ProjectS.Presentation.Flow
{
    public enum FlowPhase
    {
        StageSelect,
        Party,
        Deck,
        Placement,
        Battle,
        Settlement,
    }

    /// <summary>
    /// 현재 진행 단계의 소유자 (설계서 1.2 StageFlowController): 스테이지 선택 → 캐릭터 편성 → 공용 덱 편성 → 배치 → 전투 → 결산.
    /// 화면은 한 번에 하나만 둔다. 승패 판정은 하지 않는다 — 전투의 StageRuleEvaluator 결과를 받아 단계만 바꾼다.
    /// 발견 기록과 깬 스테이지는 결산으로 넘어갈 때 저장한다 (6.2, 6.3).
    /// </summary>
    public sealed class StageFlowController
    {
        private readonly GameCatalogAsset catalog;
        private readonly CameraRig rig;
        private readonly SaveStore save;
        private readonly bool showQueue;

        private int stageIndex;
        private List<UnitDefinitionAsset> party = new List<UnitDefinitionAsset>();
        private Dictionary<CardDefinitionAsset, int> commonDeck = new Dictionary<CardDefinitionAsset, int>();
        private List<GridCoord> placements = new List<GridCoord>();
        private ulong seed;
        private GameObject current;

        public FlowPhase Phase { get; private set; }

        public StageFlowController(GameCatalogAsset catalog, CameraRig rig, SaveStore save, bool showQueue, ulong seed)
        {
            this.catalog = catalog;
            this.rig = rig;
            this.save = save;
            this.showQueue = showQueue;
            this.seed = seed;
        }

        private StageDefinitionAsset Stage => catalog.Stages[stageIndex];

        // ---------------- 단계 ----------------

        public void ShowStageSelect()
        {
            var screen = StageSelectScreen.Create(catalog, save);
            screen.StageChosen += index =>
            {
                stageIndex = index;
                ShowParty();
            };
            screen.ResetRequested += () =>
            {
                save.Reset();
                ShowStageSelect();
            };
            Switch(FlowPhase.StageSelect, screen.gameObject);
        }

        private void ShowParty()
        {
            var initial = party.Count > 0 ? party : DefaultParty();
            var screen = PartyScreen.Create(catalog, stageIndex, initial);
            screen.Back += ShowStageSelect;
            screen.Confirmed += picked =>
            {
                party = picked;
                placements = AutoPlacements(Stage, party.Count).ToList();
                ShowDeck();
            };
            Switch(FlowPhase.Party, screen.gameObject);
        }

        private void ShowDeck()
        {
            var screen = DeckScreen.Create(catalog, party, card =>
                commonDeck.TryGetValue(card, out int n) ? n : save.LastCommonCount(card.DefinitionId) ?? card.CopiesInDeck);
            screen.Back += ShowParty;
            screen.Confirmed += counts =>
            {
                commonDeck = counts;
                save.RememberSelection(party.Select(p => p.DefinitionId), counts.Select(p => new KeyValuePair<string, int>(p.Key.DefinitionId, p.Value)));
                ShowPlacement();
            };
            Switch(FlowPhase.Deck, screen.gameObject);
        }

        private void ShowPlacement()
        {
            if (placements.Count != party.Count) placements = AutoPlacements(Stage, party.Count).ToList();
            var screen = PlacementScreen.Create(Stage, party, placements, rig, catalog.UiSkin);
            screen.Back += ShowDeck;
            screen.Confirmed += chosen =>
            {
                placements = chosen;
                StartBattle();
            };
            Switch(FlowPhase.Placement, screen.gameObject);
        }

        private void StartBattle()
        {
            var battle = BattleScreen.Create(MakeLaunch(), rig, showQueue, catalog.UiSkin);
            battle.Finished += (screen, report) =>
            {
                var manager = screen.Session.Manager;
                save.AddDiscoveries(Stage.StageId, manager.DiscoveredMapObjects, manager.DiscoveredPassives);
                if (report.Victory) save.MarkCleared(Stage.StageId);
                ShowSettlement(report);
            };
            Switch(FlowPhase.Battle, battle.gameObject);
        }

        private void ShowSettlement(BattleReport report)
        {
            var screen = SettlementScreen.Create(Stage.DisplayName, report, catalog.UiSkin);
            screen.Retry += () =>
            {
                seed++;
                StartBattle();
            };
            screen.NextBattle += () =>
            {
                // 다음 스테이지가 있으면 그 스테이지의 편성으로, 없으면 스테이지 선택으로
                if (stageIndex + 1 >= catalog.Stages.Count || catalog.Stages[stageIndex + 1] == null)
                {
                    ShowStageSelect();
                    return;
                }

                stageIndex++;
                placements.Clear();
                ShowParty();
            };
            screen.ToStageSelect += ShowStageSelect;
            Switch(FlowPhase.Settlement, screen.gameObject);
        }

        /// <summary>개발용 바로 시작: 기본 편성·자동 배치로 곧장 전투.</summary>
        public void QuickStart(int stage)
        {
            stageIndex = Mathf.Clamp(stage, 0, catalog.Stages.Count - 1);
            party = DefaultParty().ToList();
            commonDeck = catalog.CommonCards.Where(c => c != null).ToDictionary(c => c, c => c.CopiesInDeck);
            placements = AutoPlacements(Stage, party.Count).ToList();
            StartBattle();
        }

        private void Switch(FlowPhase phase, GameObject next)
        {
            if (current != null) Object.Destroy(current);
            current = next;
            Phase = phase;
        }

        // ---------------- 출전 정보 ----------------

        private BattleLaunch MakeLaunch()
        {
            var launch = new BattleLaunch { Stage = Stage, Seed = seed };
            launch.Party.AddRange(party);
            launch.Placements.AddRange(placements);
            foreach (var pair in commonDeck)
                for (int i = 0; i < pair.Value; i++) launch.CommonDeck.Add(pair.Key);
            launch.DiscoveredMapObjects.AddRange(save.DiscoveredMapObjects(Stage.StageId));
            launch.DiscoveredPassives.AddRange(save.DiscoveredPassives());
            return launch;
        }

        /// <summary>마지막 편성(저장)에서 해금된 캐릭터, 모자라면 목록 순서로 채운다.</summary>
        private IEnumerable<UnitDefinitionAsset> DefaultParty()
        {
            var unlocked = Enumerable.Range(0, catalog.Characters.Count)
                .Where(i => catalog.Characters[i] != null && catalog.IsUnlocked(i, stageIndex))
                .Select(i => catalog.Characters[i]).ToList();
            var result = save.LastParty.Select(id => unlocked.FirstOrDefault(u => u.DefinitionId == id)).Where(u => u != null).ToList();
            foreach (var unit in unlocked)
                if (!result.Contains(unit)) result.Add(unit);
            return result.Take(Stage.PartySize);
        }

        /// <summary>배치 구역 가운데 줄부터 한 칸씩 띄워 놓는다 (적이 있는 칸 제외).</summary>
        public static IEnumerable<GridCoord> AutoPlacements(StageDefinitionAsset stage, int count)
        {
            var blocked = new HashSet<GridCoord>(stage.Enemies.Select(e => e.Coord));
            var tiles = stage.DeployTiles().Where(t => !blocked.Contains(t)).ToList();
            if (tiles.Count == 0) yield break;
            float cx = (float)tiles.Average(t => t.X);
            float cy = (float)tiles.Average(t => t.Y);
            var ordered = tiles.OrderBy(t => Mathf.Abs(t.Y - cy)).ThenBy(t => Mathf.Abs(t.X - cx)).ThenBy(t => t.X).ToList();

            var picked = new List<GridCoord>();
            foreach (var t in ordered)
            {
                if (picked.Count >= count) break;
                if (picked.Any(p => p.ManhattanDistance(t) < 2)) continue;
                picked.Add(t);
            }

            foreach (var t in ordered)
            {
                if (picked.Count >= count) break;
                if (!picked.Contains(t)) picked.Add(t);
            }

            foreach (var t in picked.OrderBy(t => t.X)) yield return t;
        }
    }
}
