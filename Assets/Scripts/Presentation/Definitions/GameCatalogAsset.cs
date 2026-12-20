using System.Collections.Generic;
using UnityEngine;

namespace ProjectS.Presentation.Definitions
{
    /// <summary>캐릭터 편성 창의 좌우 배치 (2026-12-19: 팀 결정 전까지 둘 다 둔다).</summary>
    public enum PartyLayout
    {
        /// <summary>시안 CharaterSelectExample: 왼쪽 출전 인원(카드), 오른쪽 캐릭터 목록(얼굴 띠).</summary>
        [InspectorName("시안: 왼쪽 출전 인원 · 오른쪽 캐릭터 목록")] Mockup,

        /// <summary>반대: 왼쪽 캐릭터 목록(카드)을 누르면 오른쪽 출전 인원(얼굴 띠)에 생긴다.</summary>
        [InspectorName("반대: 왼쪽 캐릭터 목록 · 오른쪽 출전 인원")] Reversed,
    }

    /// <summary>
    /// 게임 데이터 목록: 스테이지, 캐릭터, 공용 카드. 스테이지 선택·캐릭터 편성·공용 덱 편성 화면이 여기서 고른다 (1.2).
    /// 만들기: Project 창 우클릭 > Create > Project S > 게임 데이터 목록. 메뉴 Project S > 데이터 > 1스테이지 데이터 만들기 가 채워 준다.
    /// </summary>
    [CreateAssetMenu(menuName = "Project S/게임 데이터 목록", fileName = "GameCatalog")]
    public sealed class GameCatalogAsset : ScriptableObject
    {
        [Tooltip("스테이지 순서대로")]
        [SerializeField] private List<StageDefinitionAsset> stages = new List<StageDefinitionAsset>();

        [Tooltip("플레이어 캐릭터. 목록 순서가 편성 화면 순서")]
        [SerializeField] private List<UnitDefinitionAsset> characters = new List<UnitDefinitionAsset>();

        [Tooltip("캐릭터가 해금되는 스테이지 번호 (1부터, characters 와 같은 순서). 비어 있으면 모두 해금")]
        [SerializeField] private List<int> unlockStage = new List<int>();

        [Tooltip("공용 카드 (주인 없음)")]
        [SerializeField] private List<CardDefinitionAsset> commonCards = new List<CardDefinitionAsset>();

        [Tooltip("화면 그림 모음. 비우면 모든 화면이 기본 색 상자로 나온다")]
        [SerializeField] private UiSkinAsset uiSkin;

        [Tooltip("캐릭터 편성 창의 좌우 배치 [팀 결정 대기]. 실행 중 편성 창에서 F3 으로 잠시 바꿔 볼 수 있다 (저장 안 됨)")]
        [SerializeField] private PartyLayout partyLayout = PartyLayout.Mockup;

        public IReadOnlyList<StageDefinitionAsset> Stages => stages;
        public IReadOnlyList<UnitDefinitionAsset> Characters => characters;
        public IReadOnlyList<CardDefinitionAsset> CommonCards => commonCards;
        public UiSkinAsset UiSkin => uiSkin;
        public PartyLayout PartyLayout => partyLayout;

        /// <summary>이 스테이지(0부터)에서 쓸 수 있는 캐릭터인지.</summary>
        public bool IsUnlocked(int characterIndex, int stageIndex) =>
            characterIndex >= unlockStage.Count || unlockStage[characterIndex] <= stageIndex + 1;
    }
}
