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

        [Tooltip("공격 범위 N: 자기 칸을 가운데에 둔 N×N. 홀수를 권장한다 (짝수 처리 방식은 디자인 확인 중)")]
        [SerializeField, Min(1)] private int attackAreaSize = DefaultAttackAreaSize;

        [Tooltip("패시브 ID. 지금 있는 것: frenzy(광분), indomitable(불굴), acute-poison(급성 중독)")]
        [SerializeField] private List<string> passiveIds = new List<string>();

        public const int DefaultMoveTiles = 4;
        public const int DefaultAttackAreaSize = 3;

        public string DefinitionId => string.IsNullOrEmpty(definitionId) ? name : definitionId;

        public IReadOnlyList<string> PassiveIds => passiveIds;

        public UnitStats ToStats() => ToStats(maxHp, attack, defense, moveTiles, attackAreaSize);

        /// <summary>에셋이 없을 때 쓰는 임시값.</summary>
        public static UnitStats DefaultStats(int maxHp, int attack, int defense) =>
            ToStats(maxHp, attack, defense, DefaultMoveTiles, DefaultAttackAreaSize);

        private static UnitStats ToStats(int maxHp, int attack, int defense, int moveTiles, int attackAreaSize) =>
            new UnitStats(Fixed.FromInt(maxHp), Fixed.FromInt(attack), Fixed.FromInt(defense), attackAreaSize, moveTiles);

        private void OnValidate()
        {
            if (attackAreaSize % 2 == 0)
                Debug.LogWarning($"[{name}] 공격 범위 {attackAreaSize} 는 짝수입니다. 지금은 {attackAreaSize - 1}×{attackAreaSize - 1} 과 같게 처리됩니다.", this);
        }
    }
}
