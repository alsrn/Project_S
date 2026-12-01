using UnityEngine;

namespace ProjectS.Presentation.Definitions
{
    /// <summary>
    /// 화면 그림 모음. 칸을 비워 두면 그 자리는 코드가 그리는 기본 색 상자로 나온다 — 그림을 하나씩 채워 가며 바꿀 수 있다.
    /// '글자 있는 버튼' 칸의 그림은 글자가 그림에 들어 있다고 보고 버튼 글자를 숨긴다.
    /// 패널 그림에 9-슬라이스 테두리(Sprite Editor)가 있으면 늘려 쓰고, 없으면 비율을 지킨다.
    /// 메뉴 Project S > 아트 > 데이터에 아트 연결 이 Assets/Art/UI 의 그림으로 빈 칸을 채운다.
    /// </summary>
    [CreateAssetMenu(menuName = "Project S/화면 그림 모음", fileName = "UiSkin")]
    public sealed class UiSkinAsset : ScriptableObject
    {
        [Header("전투")]
        [Tooltip("왼쪽 위 스테이지·임무 패널 (left_up)")] public Sprite battleStagePanel;
        [Tooltip("위쪽 가운데 턴 표시 패널 (turn)")] public Sprite battleTurnPanel;
        [Tooltip("유닛 정보 패널 — 왼쪽 밝은 칸에 초상화 (chr_info)")] public Sprite battleUnitPanel;
        [Tooltip("글자 있는 버튼: 턴 종료 (turn_end)")] public Sprite battleEndTurnButton;

        [Header("스테이지 선택·편성·배치")]
        [Tooltip("제목 그림 (STAGE SELECT)")] public Sprite stageSelectTitle;
        [Tooltip("스테이지 버튼 배경")] public Sprite stageButton;
        [Tooltip("스테이지 버튼 배경 — 고른 것 (stage_select)")] public Sprite stageButtonSelected;
        [Tooltip("글자 있는 버튼: 전투 시작 (battle_start)")] public Sprite battleStartButton;
        [Tooltip("글자 있는 버튼: 확인 (confirm)")] public Sprite confirmButton;

        [Header("결산")]
        [Tooltip("승리 제목 그림 (victory)")] public Sprite victoryTitle;
        [Tooltip("글자 있는 버튼: 홈으로 (go_home)")] public Sprite homeButton;
        [Tooltip("글자 있는 버튼: 다음 전투 (next_battle)")] public Sprite nextBattleButton;
    }
}
