using System;
using System.Collections.Generic;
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
        [Header("글꼴")]
        [Tooltip("게임 글꼴 (Assets/Art/UI/Fonts/SUIT-Bold.otf). 비우면 OS 글꼴")] public Font font;

        [Header("전투")]
        [Tooltip("왼쪽 위 스테이지·임무 패널 (left_up)")] public Sprite battleStagePanel;
        [Tooltip("위쪽 가운데 턴 표시 패널 (turn)")] public Sprite battleTurnPanel;
        [Tooltip("유닛 정보 패널 — 왼쪽 밝은 칸에 초상화 (chr_info)")] public Sprite battleUnitPanel;
        [Tooltip("글자 있는 버튼: 턴 종료 (turn_end)")] public Sprite battleEndTurnButton;
        [Tooltip("메뉴 버튼 (menu)")] public Sprite battleMenuButton;
        [Tooltip("SP 한 칸 — 찬 것 (cost)")] public Sprite spFull;
        [Tooltip("SP 한 칸 — 빈 것 (cost_empty)")] public Sprite spEmpty;
        [Tooltip("이동 확정 안내 (enter_keyboard)")] public Sprite enterKey;
        [Tooltip("SP 막대 판 (costs)")] public Sprite spPanel;
        [Tooltip("패 카드 위 숫자 키 칸 (keyboard_number)")] public Sprite keyNumber;
        [Tooltip("유닛 정보: 공격 아이콘 (attack_64)")] public Sprite statAttack;
        [Tooltip("유닛 정보: 방어 아이콘 (defense_64)")] public Sprite statDefense;
        [Tooltip("유닛 정보: 이동 아이콘 (move_64)")] public Sprite statMove;
        [Tooltip("상태: 공격 증가 (attack_badge_64)")] public Sprite buffAttack;
        [Tooltip("상태: 방어 증가 (defense_badge_64)")] public Sprite buffDefense;
        [Tooltip("상태: 이동 증가 (move_badge_64)")] public Sprite buffMove;
        [Tooltip("상태: 그 밖의 것 (burr_debuff)")] public Sprite debuffFrame;
        [Tooltip("패시브·상태 설명 창 (passive_popup)")] public Sprite passivePopup;

        [Header("타이틀")]
        [Tooltip("배경 (background)")] public Sprite titleBackground;
        [Tooltip("배경 위 그림 (spaceship)")] public Sprite titleShip;
        [Tooltip("제목 글자 (title_text)")] public Sprite titleLogo;
        [Tooltip("글자 그림: 시작 (start)")] public Sprite titleStart;
        [Tooltip("글자 그림: 불러오기 (load)")] public Sprite titleLoad;
        [Tooltip("글자 그림: 옵션 (option)")] public Sprite titleOption;
        [Tooltip("글자 그림: 끝내기 (exit)")] public Sprite titleExit;
        [Tooltip("메뉴 고른 표시 (select)")] public Sprite titleSelect;

        [Header("스테이지 선택·편성·배치")]
        [Tooltip("제목 그림 (STAGE SELECT)")] public Sprite stageSelectTitle;
        [Tooltip("스테이지 버튼 배경")] public Sprite stageButton;
        [Tooltip("스테이지 버튼 배경 — 고른 것 (stage_select)")] public Sprite stageButtonSelected;
        [Tooltip("글자 있는 버튼: 전투 시작 (battle_start)")] public Sprite battleStartButton;
        [Tooltip("글자 있는 버튼: 확인 (confirm)")] public Sprite confirmButton;
        [Tooltip("글자 있는 버튼: 덱 변경 (deck_change)")] public Sprite deckChangeButton;
        [Tooltip("뒤로 화살표 (back)")] public Sprite backButton;
        [Tooltip("출격 대기: 스테이지 목표 패널 (stage_target)")] public Sprite briefingTargetPanel;
        [Tooltip("출격 대기: 몹 정보 패널 (mob_info)")] public Sprite briefingMobPanel;
        [Tooltip("출격 대기: 맵 정보 패널 (map_info)")] public Sprite briefingMapPanel;
        [Tooltip("스테이지 선택 배경 (비우면 어두운 색)")] public Sprite stageSelectBackground;
        [Tooltip("스테이지 선택 왼쪽 안개 (white)")] public Sprite stageSelectFog;

        [Header("캐릭터 편성·덱 변경 창")]
        [Tooltip("창 배경 (CardPreset/background_sqare)")] public Sprite popupBackground;
        [Tooltip("덱 슬롯 버튼 (CardPreset/batch)")] public Sprite deckSlot;
        [Tooltip("덱 슬롯 버튼 — 고른 것 (CardPreset/batch_hover)")] public Sprite deckSlotSelected;

        [Header("결산")]
        [Tooltip("승리 제목 그림 (victory)")] public Sprite victoryTitle;
        [Tooltip("글자 있는 버튼: 홈으로 (go_home)")] public Sprite homeButton;
        [Tooltip("글자 있는 버튼: 다음 전투 (next_battle)")] public Sprite nextBattleButton;
        [Tooltip("패배 제목 그림 (defeat)")] public Sprite defeatTitle;
        [Tooltip("패배 장식 (defeat_kazari)")] public Sprite defeatDecor;
        [Tooltip("글자 있는 버튼: 다시 도전 (retry)")] public Sprite retryButton;
        [Tooltip("결산: 캐릭터 뒤 빛 (kajari_characterback)")] public Sprite resultCharacterBack;
        [Tooltip("결산: '달성 목표' 글자 (complete_target)")] public Sprite resultObjectiveTitle;
        [Tooltip("결산: 달성한 목표 표시 (complete)")] public Sprite resultObjectiveDone;

        [Header("패시브 아이콘")]
        [Tooltip("패시브 ID → 아이콘 (흰 그림, 투명 배경). 원본 ArtSources/Passive/{캐릭터}.png → Assets/Art/UI/Passives. 비우면 이름 글자")]
        public List<PassiveIcon> passiveIcons = new List<PassiveIcon>();

        /// <summary>패시브 아이콘. 없으면 null.</summary>
        public Sprite PassiveIconOf(string passiveId)
        {
            foreach (var entry in passiveIcons)
                if (entry != null && entry.passiveId == passiveId)
                    return entry.icon;
            return null;
        }

        [Serializable]
        public sealed class PassiveIcon
        {
            [Tooltip("패시브 ID (frenzy, indomitable, acute-poison …)")] public string passiveId;
            public Sprite icon;
        }
    }
}
