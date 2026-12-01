using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Presentation.Battle;
using ProjectS.Presentation.Definitions;
using UnityEngine;

namespace ProjectS.Presentation
{
    /// <summary>
    /// 게임의 조립 지점 (CLAUDE.md 절대 규칙 12: 의존성은 여기서 만들어 넘긴다. 전역 탐색·싱글턴 없음).
    /// 씬에 하나 둔다 — 메뉴 Project S > 게임 씬 만들기 가 만들어 준다.
    ///
    /// 지금(B-1)은 스테이지 1 을 기본 파티·자동 배치로 바로 시작한다.
    /// TODO(B-3): StageFlowController — 스테이지 선택 → 캐릭터 편성 → 공용 덱 편성 → 배치 → 전투 → 결산 (1.2), 발견 기록 저장 (6.2).
    /// </summary>
    public sealed class GameRoot : MonoBehaviour
    {
        [SerializeField] private GameCatalogAsset catalog;
        [SerializeField] private Camera worldCamera;

        [Tooltip("바로 시작할 스테이지 (0부터)")]
        [SerializeField, Min(0)] private int stageIndex;

        [Tooltip("전투 무작위 시드. 다시 시도할 때마다 1씩 는다")]
        [SerializeField] private int seed = 1;

        [Tooltip("디버그용 Queue 목록 표시. 완성본에서는 끈다 (Queue 는 화면에 보이지 않고 기저에서 돈다)")]
        [SerializeField] private bool showQueue = true;

        private BattleLaunch launch;
        private BattleScreen battle;

        private void Start()
        {
            if (catalog == null || catalog.Stages.Count == 0)
            {
                Debug.LogError("[GameRoot] 게임 데이터 목록(GameCatalog)이 없습니다. 메뉴 Project S > 데이터 > 1스테이지 데이터 만들기 를 먼저 실행하세요.", this);
                return;
            }

            if (worldCamera == null)
            {
                Debug.LogError("[GameRoot] 카메라가 연결되지 않았습니다.", this);
                return;
            }

            launch = DefaultLaunch(Mathf.Clamp(stageIndex, 0, catalog.Stages.Count - 1));
            StartBattle();
        }

        private void StartBattle()
        {
            battle = BattleScreen.Create(launch, worldCamera, showQueue);
            battle.RetryRequested += Retry;
        }

        /// <summary>다시 시도 = 다음 시도: 발견 기록을 이어받는다 (6.2, 6.3).</summary>
        private void Retry(BattleScreen finished)
        {
            var next = Clone(launch);
            finished.CopyDiscoveries(next);
            next.Seed = launch.Seed + 1;
            launch = next;
            Destroy(finished.gameObject);
            StartBattle();
        }

        /// <summary>임시 출전: 해금된 캐릭터를 목록 순서로 출전 인원만큼, 배치 구역 가운데부터 자동 배치, 공용 카드 전부.</summary>
        private BattleLaunch DefaultLaunch(int index)
        {
            var stage = catalog.Stages[index];
            var result = new BattleLaunch { Stage = stage, Seed = (ulong)Mathf.Max(1, seed) };

            for (int i = 0; i < catalog.Characters.Count && result.Party.Count < stage.PartySize; i++)
                if (catalog.Characters[i] != null && catalog.IsUnlocked(i, index))
                    result.Party.Add(catalog.Characters[i]);

            result.Placements.AddRange(AutoPlacements(stage, result.Party.Count));
            foreach (var card in catalog.CommonCards)
                if (card != null)
                    for (int c = 0; c < card.CopiesInDeck; c++) result.CommonDeck.Add(card);
            return result;
        }

        private static IEnumerable<GridCoord> AutoPlacements(StageDefinitionAsset stage, int count)
        {
            var tiles = stage.DeployTiles().ToList();
            var blocked = new HashSet<GridCoord>(stage.Enemies.Select(e => e.Coord));
            if (tiles.Count == 0) yield break;
            float cx = (float)tiles.Average(t => t.X);
            float cy = (float)tiles.Average(t => t.Y);
            var ordered = tiles.Where(t => !blocked.Contains(t))
                .OrderBy(t => Mathf.Abs(t.Y - cy)).ThenBy(t => Mathf.Abs(t.X - cx)).ThenBy(t => t.X).ToList();

            // 가운데 줄에서 한 칸씩 띄워 놓는다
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

        private static BattleLaunch Clone(BattleLaunch source)
        {
            var copy = new BattleLaunch { Stage = source.Stage, Seed = source.Seed };
            copy.Party.AddRange(source.Party);
            copy.Placements.AddRange(source.Placements);
            copy.CommonDeck.AddRange(source.CommonDeck);
            copy.DiscoveredMapObjects.AddRange(source.DiscoveredMapObjects);
            copy.DiscoveredPassives.AddRange(source.DiscoveredPassives);
            return copy;
        }
    }
}
