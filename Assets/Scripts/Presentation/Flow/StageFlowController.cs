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
        Title,
        StageSelect,
        Briefing,
        Party,
        Deck,
        Placement,
        Battle,
        Settlement,
    }

    /// <summary>
    /// 현재 진행 단계의 소유자 (설계서 1.2 StageFlowController):
    /// 타이틀 → 스테이지 선택 → 출격 대기(⇄ 캐릭터 변경, 덱 변경) → 배치 → 전투 → 결산.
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

        public void ShowTitle()
        {
            var screen = TitleScreen.Create(catalog.UiSkin);
            screen.Started += ShowStageSelect;
            Switch(FlowPhase.Title, screen.gameObject);
        }

        public void ShowStageSelect()
        {
            var screen = StageSelectScreen.Create(catalog, save);
            screen.StageChosen += index =>
            {
                if (index != stageIndex) placements.Clear();
                stageIndex = index;
                if (party.Count == 0) party = DefaultParty().ToList();
                if (commonDeck.Count == 0) commonDeck = DefaultCommonDeck();
                ShowBriefing();
            };
            screen.ToTitle += ShowTitle;
            screen.ResetRequested += () =>
            {
                save.Reset();
                ShowStageSelect();
            };
            Switch(FlowPhase.StageSelect, screen.gameObject);
        }

        /// <summary>출격 대기: 지금 편성을 보여 주고 캐릭터 변경·덱 변경 화면을 다녀온다.</summary>
        private void ShowBriefing()
        {
            int deckSize = party.Sum(u => u.Cards.Where(c => c != null).Sum(c => c.CopiesInDeck)) + commonDeck.Values.Sum();
            var screen = BriefingScreen.Create(Stage, party, deckSize, catalog.UiSkin);
            screen.Back += ShowStageSelect;
            screen.ChangeCharacters += ShowParty;
            screen.ChangeDeck += ShowDeck;
            screen.StartBattle += ShowPlacement;
            Switch(FlowPhase.Briefing, screen.gameObject);
        }

        private void ShowParty()
        {
            var screen = PartyScreen.Create(catalog, stageIndex, party);
            screen.Back += ShowBriefing;
            screen.Confirmed += picked =>
            {
                if (!picked.SequenceEqual(party)) placements.Clear();
                party = picked;
                Remember();
                ShowBriefing();
            };
            Switch(FlowPhase.Party, screen.gameObject);
        }

        private void ShowDeck()
        {
            var screen = DeckScreen.Create(catalog, party, card => commonDeck.TryGetValue(card, out int n) ? n : 0);
            screen.Back += ShowBriefing;
            screen.Confirmed += counts =>
            {
                commonDeck = counts;
                Remember();
                ShowBriefing();
            };
            Switch(FlowPhase.Deck, screen.gameObject);
        }

        private void Remember() =>
            save.RememberSelection(party.Select(p => p.DefinitionId),
                commonDeck.Select(p => new KeyValuePair<string, int>(p.Key.DefinitionId, p.Value)));

        /// <summary>공용 덱 기본값: 마지막 편성(저장), 없으면 카드 정의의 장 수.</summary>
        private Dictionary<CardDefinitionAsset, int> DefaultCommonDeck() =>
            catalog.CommonCards.Where(c => c != null).Distinct()
                .ToDictionary(c => c, c => Mathf.Clamp(save.LastCommonCount(c.DefinitionId) ?? c.CopiesInDeck, 0, DeckScreen.MaxCopies));

        private void ShowPlacement()
        {
            if (placements.Count != party.Count) placements = AutoPlacements(Stage, party.Count).ToList();
            var screen = PlacementScreen.Create(Stage, party, placements, rig, catalog.UiSkin);
            screen.Back += ShowBriefing;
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
                party = DefaultParty().ToList();
                ShowBriefing();
            };
            screen.ToStageSelect += ShowStageSelect;
            Switch(FlowPhase.Settlement, screen.gameObject);
        }

        /// <summary>개발용 바로 시작: 기본 편성·자동 배치로 곧장 전투.</summary>
        public void QuickStart(int stage)
        {
            stageIndex = Mathf.Clamp(stage, 0, catalog.Stages.Count - 1);
            party = DefaultParty().ToList();
            commonDeck = DefaultCommonDeck();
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
