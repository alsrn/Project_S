using System.Collections.Generic;
using ProjectS.Core;
using ProjectS.Core.State;
using UnityEngine;

namespace ProjectS.Presentation.Definitions
{
    /// <summary>
    /// 캐릭터 정의 에셋. 인스펙터에서 정수로 값을 넣고, 전투 초기화 때 Core 의 UnitStats 로 바꿔 넘긴다.
    /// 값은 모두 임시값이다 (CLAUDE.md 「v3 반영 전 변경」). 전투 수치에 float 을 쓰지 않으므로 모두 정수다.
    /// 만들기: Project 창 우클릭 > Create > Project S > 캐릭터 정의.
    /// </summary>
    [CreateAssetMenu(menuName = "Project S/캐릭터 정의", fileName = "UnitDefinition")]
    public sealed class UnitDefinitionAsset : ScriptableObject
    {
        [Tooltip("장부와 로그에 쓰는 ID")]
        [SerializeField] private string definitionId = "unit";

        [SerializeField, Min(1)] private int maxHp = 10;
        [SerializeField, Min(0)] private int attack = 3;
        [SerializeField, Min(0)] private int defense = 0;

        [Tooltip("턴당 이동 칸 수. 닿을 수 있는 칸은 이 값으로 역산한다 (상하좌우 경로 길이)")]
        [SerializeField, Min(0)] private int moveTiles = DefaultMoveTiles;

        [Tooltip("공격 범위 N: 자기 칸을 가운데에 둔 N×N. 짝수면 오른쪽 아래가 한 칸 넓다")]
        [SerializeField, Min(1)] private int attackAreaSize = DefaultAttackAreaSize;

        [Tooltip("적 등급 (일반·정예·보스). 아군은 일반")]
        [SerializeField] private UnitGrade grade = UnitGrade.Normal;

        [Tooltip("역할군 (딜러·탱커·서포터). 적 AI 가 탱커를 더 자주 노린다")]
        [SerializeField] private UnitRole role = UnitRole.Dealer;

        [Tooltip("패시브 ID. 지금 있는 것: frenzy(광분), indomitable(불굴), acute-poison(급성 중독)")]
        [SerializeField] private List<string> passiveIds = new List<string>();

        [Header("표시")]
        [Tooltip("화면에 보이는 이름. 비우면 ID")]
        [SerializeField] private string displayName = "";

        [Tooltip("아트가 없을 때 말 색")]
        [SerializeField] private Color color = Color.white;

        [Tooltip("직업 이름 (편성 화면에 이름 아래 작게). 비우면 표시 안 함")]
        [SerializeField] private string roleName = "";

        [Tooltip("스탠딩 일러스트 (편성 화면·정보 창). 없어도 된다")]
        [SerializeField] private Sprite portrait;

        [Tooltip("스탠딩 일러스트에서 얼굴 가운데 (0~1, 왼쪽 아래 기준). 편성 화면의 얼굴·상반신 자르기에 쓴다")]
        [SerializeField] private Vector2 portraitFace = DefaultPortraitFace;

        [Tooltip("얼굴 높이 / 그림 높이 (0~1). 자르기 배율을 정한다")]
        [SerializeField, Range(0.02f, 0.5f)] private float portraitFaceSize = DefaultPortraitFaceSize;

        [Tooltip("전장 말 그림 (앞모습). 없으면 색 원으로 그린다. 칸 크기에 맞춰 줄여 그린다")]
        [SerializeField] private Sprite boardSprite;

        [Tooltip("방향별 그림 (있으면 움직이는 방향에 맞춰 바꾼다). 비우면 앞모습을 쓴다")]
        [SerializeField] private Sprite boardBack;
        [SerializeField] private Sprite boardLeft;
        [SerializeField] private Sprite boardRight;

        [Tooltip("도트 애니메이션 (평타·피격·이동). 비어 있는 동작은 말 그림 그대로")]
        [SerializeField] private UnitAnimations animations = new UnitAnimations();

        [Header("카드")]
        [Tooltip("이 캐릭터의 카드 (평타·스킬·궁극기). 덱에 넣는 장 수는 카드마다 정한다")]
        [SerializeField] private List<CardDefinitionAsset> cards = new List<CardDefinitionAsset>();

        public const int DefaultMoveTiles = 4;
        public static readonly Vector2 DefaultPortraitFace = new Vector2(0.5f, 0.85f);
        public const float DefaultPortraitFaceSize = 0.1f;
        public const int DefaultAttackAreaSize = 3;

        public string DefinitionId => string.IsNullOrEmpty(definitionId) ? name : definitionId;
        public string DisplayName => string.IsNullOrEmpty(displayName) ? DefinitionId : displayName;
        public Color Color => color;
        public Sprite Portrait => portrait;
        public string RoleName => roleName;
        public Vector2 PortraitFace => portraitFace;
        public float PortraitFaceSize => portraitFaceSize;
        public Sprite BoardSprite => boardSprite;
        public UnitAnimations Animations => animations;

        /// <summary>방향별 말 그림. 화면 기준 (아래 = 앞모습). 없으면 앞모습.</summary>
        public Sprite BoardFacing(Vector2Int screenDirection)
        {
            Sprite pick = screenDirection.y > 0 ? boardBack
                : screenDirection.x < 0 ? boardLeft
                : screenDirection.x > 0 ? boardRight
                : boardSprite;
            return pick != null ? pick : boardSprite;
        }
        public IReadOnlyList<CardDefinitionAsset> Cards => cards;
        public int MaxHp => maxHp;
        public int Attack => attack;
        public int Defense => defense;
        public int MoveTiles => moveTiles;
        public int AttackAreaSize => attackAreaSize;

        public IReadOnlyList<string> PassiveIds => passiveIds;

        public UnitGrade Grade => grade;
        public UnitRole Role => role;

        public UnitStats ToStats() =>
            new UnitStats(Fixed.FromInt(maxHp), Fixed.FromInt(attack), Fixed.FromInt(defense), attackAreaSize, moveTiles, grade, role);

        /// <summary>에셋이 없을 때 쓰는 임시값.</summary>
        public static UnitStats DefaultStats(int maxHp, int attack, int defense) =>
            ToStats(maxHp, attack, defense, DefaultMoveTiles, DefaultAttackAreaSize);

        private static UnitStats ToStats(int maxHp, int attack, int defense, int moveTiles, int attackAreaSize) =>
            new UnitStats(Fixed.FromInt(maxHp), Fixed.FromInt(attack), Fixed.FromInt(defense), attackAreaSize, moveTiles);
    }
}
