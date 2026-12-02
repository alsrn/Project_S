using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Presentation.Definitions;
using UnityEngine;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 전투 하나를 시작하는 데 필요한 선택 전부 (1.2 편성·덱 구성·배치의 결과). 진행 단계(StageFlow)가 채워서 넘긴다.
    /// </summary>
    public sealed class BattleLaunch
    {
        public StageDefinitionAsset Stage;

        /// <summary>파티 슬롯 순서 = 아군 배치 순서 (12.5).</summary>
        public readonly List<UnitDefinitionAsset> Party = new List<UnitDefinitionAsset>();

        /// <summary>Party 와 같은 순서의 배치 칸 (내부 좌표).</summary>
        public readonly List<GridCoord> Placements = new List<GridCoord>();

        /// <summary>공용 덱. 같은 카드를 여러 장 넣으려면 여러 번 넣는다.</summary>
        public readonly List<CardDefinitionAsset> CommonDeck = new List<CardDefinitionAsset>();

        /// <summary>이전 시도까지의 발견 기록 (6.2, 6.3). 저장 계층에서 받는다.</summary>
        public readonly List<MapObjectId> DiscoveredMapObjects = new List<MapObjectId>();
        public readonly List<PassiveDiscoveryKey> DiscoveredPassives = new List<PassiveDiscoveryKey>();

        public ulong Seed = 1;
    }

    /// <summary>초기화가 끝난 전투: 장부와, 장부의 ID 를 화면 데이터(에셋)로 잇는 표.</summary>
    public sealed class BuiltBattle
    {
        public BattleState State;
        public BattleRules Rules;
        public StageRules StageRules;
        public PassiveCatalog Passives;
        public IRandomSource Random;

        /// <summary>적 AI 의 대상 고르기용 무작위 (전투 시드에서 따로 뽑는다 — 규칙 계산의 수열과 섞이지 않게).</summary>
        public IRandomSource AiRandom;
        public StageDefinitionAsset Stage;

        public readonly Dictionary<string, CardDefinition> Cards = new Dictionary<string, CardDefinition>();
        public readonly Dictionary<string, CardDefinitionAsset> CardAssets = new Dictionary<string, CardDefinitionAsset>();
        public readonly Dictionary<UnitId, UnitDefinitionAsset> UnitAssets = new Dictionary<UnitId, UnitDefinitionAsset>();
        public readonly Dictionary<UnitId, string> Labels = new Dictionary<UnitId, string>();
        public readonly List<UnitId> Party = new List<UnitId>();
        public readonly List<UnitId> Enemies = new List<UnitId>();

        /// <summary>적 유닛의 기술 (적 정의의 카드 목록 = 기술, 목록 순서 = 우선순위).</summary>
        public readonly Dictionary<UnitId, List<CardDefinition>> EnemySkills = new Dictionary<UnitId, List<CardDefinition>>();

        public string Label(UnitId id) => Labels.TryGetValue(id, out var label) ? label : id.ToString();
    }

    /// <summary>
    /// BattleLaunch → 장부 (전투 초기화, 설계서 2.3 의 원본 변경 경로 1). 장부를 채우는 일은 BattleSetup 만 한다.
    /// 덱은 초기화 때 한 번 섞는다 (전투의 시드에서 나온 무작위). 첫 플레이어 턴 시작(SP 채움·드로우)은 BattleSession 이
    /// 턴 시작 시스템 행동으로 제출한다 — 평소의 턴 시작과 같은 경로다 (7.2).
    /// </summary>
    public static class BattleBuilder
    {
        public static BuiltBattle Build(BattleLaunch launch)
        {
            if (launch?.Stage == null) throw new ArgumentException("스테이지가 없습니다");
            if (launch.Party.Count == 0) throw new ArgumentException("파티가 비었습니다");
            if (launch.Party.Count != launch.Placements.Count) throw new ArgumentException("파티와 배치 칸 수가 다릅니다");

            var stage = launch.Stage;
            var built = new BuiltBattle
            {
                Stage = stage,
                Random = new SeededRandom(launch.Seed),
                AiRandom = new SeededRandom(launch.Seed ^ 0xA1A1_5EED_0000_0001UL),
                Rules = new BattleRules(NumberRules.Default, MovementRules.Default, CardCancelDestination.Hand,
                    new TurnRules(stage.SpMax, stage.InitialHand, stage.DrawPerTurn, stage.HandLimit)),
                StageRules = new StageRules(stage.TurnLimit),
            };

            var setup = new BattleSetup(stage.Width, stage.Height);

            for (int i = 0; i < launch.Party.Count; i++)
            {
                var asset = launch.Party[i];
                var id = setup.AddUnit(asset.DefinitionId, Team.Player, asset.ToStats(), launch.Placements[i], asset.PassiveIds);
                built.Party.Add(id);
                built.UnitAssets[id] = asset;
                built.Labels[id] = asset.DisplayName;
            }

            var enemyCount = stage.Enemies.Where(e => e.unit != null).GroupBy(e => e.unit).ToDictionary(g => g.Key, g => g.Count());
            var enemyIndex = new Dictionary<UnitDefinitionAsset, int>();
            foreach (var placement in stage.Enemies)
            {
                if (placement.unit == null) continue;
                var asset = placement.unit;
                var id = setup.AddUnit(asset.DefinitionId, Team.Enemy, asset.ToStats(), placement.Coord, asset.PassiveIds);
                built.Enemies.Add(id);
                built.UnitAssets[id] = asset;
                enemyIndex[asset] = enemyIndex.TryGetValue(asset, out int n) ? n + 1 : 1;
                built.Labels[id] = enemyCount[asset] > 1 ? $"{asset.DisplayName} {enemyIndex[asset]}" : asset.DisplayName;
                built.EnemySkills[id] = asset.Cards.Where(c => Register(built, c)).Select(c => built.Cards[c.DefinitionId]).ToList();
            }

            foreach (var key in launch.DiscoveredPassives) setup.MarkDiscovered(key);
            foreach (var id in launch.DiscoveredMapObjects) setup.MarkDiscovered(id);

            // 덱: 캐릭터 카드(주인 = 그 캐릭터) + 공용 카드(주인 없음). 장 수는 카드 정의의 '덱에 넣는 장 수'.
            var deck = new List<(string cardId, UnitId owner)>();
            for (int i = 0; i < launch.Party.Count; i++)
                foreach (var card in launch.Party[i].Cards)
                    if (Register(built, card))
                        for (int c = 0; c < card.CopiesInDeck; c++) deck.Add((card.DefinitionId, built.Party[i]));
            foreach (var card in launch.CommonDeck)
                if (Register(built, card)) deck.Add((card.DefinitionId, UnitId.None));

            var shuffle = new SeededRandom(launch.Seed ^ 0x5DEECE66DUL);
            for (int i = deck.Count - 1; i > 0; i--)
            {
                int j = shuffle.Range(i + 1);
                (deck[i], deck[j]) = (deck[j], deck[i]);
            }

            foreach (var (cardId, owner) in deck) setup.AddCard(cardId, owner, CardZone.Deck);

            // 카드 태그 모음 (복제·재충전이 '안 되는 카드'를 알아본다)을 규칙 설정값에 싣는다
            built.Rules = new BattleRules(built.Rules.Numbers, built.Rules.Movement, built.Rules.CardCancel, built.Rules.Turn,
                new CardBook(built.Cards.Values.Select(c => (c.Id, (IEnumerable<string>)c.Tags))));

            // 패시브 카탈로그: 캐릭터 패시브 + 카드·적 기술이 거는 상태이상 (12.1)
            built.Passives = new PassiveCatalog(SamplePassives.All(), built.Cards.Values.SelectMany(c => c.Skill.Statuses));

            setup.SetResource(ResourceKey.ForTeam(ResourceKind.Sp, Team.Player), 0);
            setup.SetTurn(Team.Player, 1);
            built.State = setup.Build(built.Passives, built.Rules.Numbers);
            return built;
        }

        private static bool Register(BuiltBattle built, CardDefinitionAsset asset)
        {
            if (asset == null) return false;
            if (built.Cards.ContainsKey(asset.DefinitionId)) return true;
            try
            {
                built.Cards[asset.DefinitionId] = asset.ToDefinition();
                built.CardAssets[asset.DefinitionId] = asset;
                return true;
            }
            catch (ArgumentException e)
            {
                Debug.LogError($"[카드 정의 오류] {asset.name}: {e.Message}", asset);
                return false;
            }
        }
    }
}
