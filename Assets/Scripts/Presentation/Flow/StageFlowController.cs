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
        Party,
        Deck,
        /// <summary>스테이지 선택 위의 몹 정보 창</summary>
        MobInfo,
        Placement,
        Battle,
        Settlement,
    }

    /// <summary>
    /// 현재 진행 단계의 소유자 (설계서 1.2 StageFlowController):
    /// 타이틀 → 스테이지 선택(= 출격 대기, 위에 캐릭터 편성 ⇄ 덱 변경 창) → 배치 → 전투 → 결산.
    /// 화면은 한 번에 하나만 두고, 창(캐릭터 편성·덱 변경)은 스테이지 선택 위에 하나만 띄운다. 승패 판정은 하지 않는다 — 전투의 StageRuleEvaluator 결과를 받아 단계만 바꾼다.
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
        private GameObject popup;
        private int popupClosedFrame = -1;

        /// <summary>캐릭터 편성 창 배치: 게임 데이터 목록의 값으로 시작, 편성 창에서 F3 으로 바꿔 볼 수 있다 (저장 안 됨).</summary>
        private PartyLayout partyLayout;

        public FlowPhase Phase { get; private set; }

        public StageFlowController(GameCatalogAsset catalog, CameraRig rig, SaveStore save, bool showQueue, ulong seed)
        {
            this.catalog = catalog;
            this.rig = rig;
            this.save = save;
            this.showQueue = showQueue;
            this.seed = seed;
            partyLayout = catalog.PartyLayout;
        }

        private StageDefinitionAsset Stage => catalog.Stages[stageIndex];

        // ---------------- 단계 ----------------

        public void ShowTitle()
        {
            var screen = TitleScreen.Create(catalog.UiSkin);
            screen.Started += ShowStageSelect;
            Switch(FlowPhase.Title, screen.gameObject);
        }

        /// <summary>스테이지 선택 (= 출격 대기). 스테이지를 고르면 이 화면을 다시 그린다. 캐릭터 편성·덱 변경은 이 화면 위의 창이다.</summary>
        public void ShowStageSelect()
        {
            EnsureSelection();
            var screen = StageSelectScreen.Create(catalog, save, stageIndex);
            screen.StageSelected += index =>
            {
                if (index != stageIndex) placements.Clear();
                stageIndex = index;
                ShowStageSelect();
            };
            screen.CharacterSetup += ShowParty;
            screen.MobClicked += ShowMob;
            screen.StartBattle += ShowPlacement;
            screen.ToTitle += ShowTitle;
            screen.EscapeBlocked = () => popup != null || Time.frameCount == popupClosedFrame;
            screen.ResetRequested += () =>
            {
                save.Reset();
                party.Clear();
                commonDeck.Clear();
                ShowStageSelect();
            };
            Switch(FlowPhase.StageSelect, screen.gameObject);
        }

        /// <summary>편성이 비었거나 이 스테이지에서 못 쓰는 캐릭터가 있으면 기본 편성으로.</summary>
        private void EnsureSelection()
        {
            var unlocked = Enumerable.Range(0, catalog.Characters.Count)
                .Where(i => catalog.Characters[i] != null && catalog.IsUnlocked(i, stageIndex)).Select(i => catalog.Characters[i]).ToList();
            if (party.Count == 0 || party.Any(u => !unlocked.Contains(u)) || party.Count > Stage.PartySize) party = DefaultParty().ToList();
            if (commonDeck.Count == 0) commonDeck = DefaultCommonDeck();
        }

        private void ShowParty() => ShowParty(party);

        /// <param name="initial">창에 처음 놓을 출전 인원 (F3 으로 배치를 바꿀 때는 창에서 고르던 인원)</param>
        private void ShowParty(IEnumerable<UnitDefinitionAsset> initial)
        {
            var screen = PartyScreen.Create(catalog, stageIndex, initial, partyLayout);
            screen.LayoutToggleRequested += picked =>
            {
                partyLayout = partyLayout == PartyLayout.Mockup ? PartyLayout.Reversed : PartyLayout.Mockup;
                ShowParty(picked);
            };
            screen.Back += ClosePopup;
            screen.Confirmed += picked =>
            {
                SetParty(picked);
                ClosePopup();
            };
            screen.DeckRequested += picked =>
            {
                if (picked.Count > 0) SetParty(picked);
                ShowDeck();
            };
            OpenPopup(FlowPhase.Party, screen.gameObject);
        }

        /// <summary>몹 정보 창 (캐릭터 편성 창의 정보 칸 모양). 패시브는 발견 기록으로만 보인다 (6.3).</summary>
        private void ShowMob(UnitDefinitionAsset unit, int count)
        {
            var screen = MobInfoScreen.Create(catalog.UiSkin, unit, count, save.DiscoveredPassives());
            screen.Back += ClosePopup;
            OpenPopup(FlowPhase.MobInfo, screen.gameObject);
        }

        private void SetParty(List<UnitDefinitionAsset> picked)
        {
            if (!picked.SequenceEqual(party)) placements.Clear();
            party = picked;
            Remember();
        }

        private void ShowDeck()
        {
            var screen = DeckScreen.Create(catalog, party, SlotCopies, save.SelectedDeck);
            screen.Back += ShowParty;
            screen.Confirmed += (selected, slots) =>
            {
                commonDeck = slots[selected];
                save.SaveDeckSlots(slots.Select(d => d.Select(p => new KeyValuePair<string, int>(p.Key.DefinitionId, p.Value))).ToList(), selected);
                Remember();
                ClosePopup();
            };
            OpenPopup(FlowPhase.Deck, screen.gameObject);
        }

        /// <summary>덱 슬롯의 장 수: 저장한 값, 없으면 (고른 슬롯이면 지금 덱) 카드 정의의 장 수.</summary>
        private int SlotCopies(int slot, CardDefinitionAsset card)
        {
            int? saved = save.DeckSlotCopies(slot, card.DefinitionId);
            if (saved.HasValue) return saved.Value;
            if (slot == save.SelectedDeck && commonDeck.TryGetValue(card, out int now)) return now;
            return card.CopiesInDeck;
        }

        private void OpenPopup(FlowPhase phase, GameObject next)
        {
            if (popup != null) Object.Destroy(popup);
            popup = next;
            Phase = phase;
        }

        private void ClosePopup()
        {
            popupClosedFrame = Time.frameCount;
            if (popup != null) Object.Destroy(popup);
            popup = null;
            Phase = FlowPhase.StageSelect;
        }

        private void Remember() =>
            save.RememberSelection(party.Select(p => p.DefinitionId),
                commonDeck.Select(p => new KeyValuePair<string, int>(p.Key.DefinitionId, p.Value)));

        /// <summary>공용 덱 기본값: 고른 덱 슬롯, 없으면 마지막 편성(저장), 없으면 카드 정의의 장 수.</summary>
        private Dictionary<CardDefinitionAsset, int> DefaultCommonDeck() =>
            catalog.CommonCards.Where(c => c != null).Distinct()
                .ToDictionary(c => c, c => Mathf.Clamp(
                    save.DeckSlotCopies(save.SelectedDeck, c.DefinitionId) ?? save.LastCommonCount(c.DefinitionId) ?? c.CopiesInDeck,
                    0, DeckScreen.MaxCopies));

        private void ShowPlacement()
        {
            if (placements.Count != party.Count) placements = AutoPlacements(Stage, party.Count).ToList();
            var screen = PlacementScreen.Create(Stage, party, placements, rig, catalog.UiSkin);
            screen.Back += ShowStageSelect;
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
            battle.Exited += _ => ShowStageSelect();
            Switch(FlowPhase.Battle, battle.gameObject);
        }

        private void ShowSettlement(BattleReport report)
        {
            var screen = SettlementScreen.Create($"STAGE {stageIndex + 1} : {Stage.DisplayName}", report, Stage.TurnLimit, catalog.UiSkin);
            screen.EditCards += () =>
            {
                ShowStageSelect();
                ShowDeck();
            };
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
                ShowStageSelect();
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
            if (popup != null) Object.Destroy(popup);
            popup = null;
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
