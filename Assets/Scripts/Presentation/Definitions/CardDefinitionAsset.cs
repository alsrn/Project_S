using ProjectS.Core;
using ProjectS.Core.Actions;
using UnityEngine;

namespace ProjectS.Presentation.Definitions
{
    /// <summary>
    /// 카드 정의 에셋. 전투 초기화 때 Core 의 CardDefinition(순수 데이터)으로 바꿔 넘긴다.
    /// 지금은 '적 유닛 또는 벽 하나에게 피해' 카드만 만들 수 있다. 값은 모두 임시값이다.
    /// 만들기: Project 창 우클릭 > Create > Project S > 카드 정의.
    /// </summary>
    [CreateAssetMenu(menuName = "Project S/카드 정의", fileName = "CardDefinition")]
    public sealed class CardDefinitionAsset : ScriptableObject
    {
        [SerializeField] private string definitionId = "card";
        [SerializeField] private string displayName = "기본 공격";

        [Tooltip("기본 SP 비용. 음수는 쓰지 않는다")]
        [SerializeField, Min(0)] private int spCost = DefaultSpCost;

        [Tooltip("피해 계수(%). 피해 = 공격력 × 계수 − 대상 방어력. 150 = ×1.5")]
        [SerializeField, Min(0)] private int damageCoefficientPercent = DefaultCoefficientPercent;

        public const int DefaultSpCost = 1;
        public const int DefaultCoefficientPercent = 100;

        public CardDefinition ToDefinition() => new CardDefinition(
            string.IsNullOrEmpty(definitionId) ? name : definitionId, displayName, spCost,
            Fixed.FromPercent(damageCoefficientPercent));

        /// <summary>에셋이 없을 때 쓰는 임시 카드.</summary>
        public static CardDefinition DefaultDefinition() =>
            new CardDefinition("basic-attack", "기본 공격", DefaultSpCost, Fixed.FromPercent(DefaultCoefficientPercent));
    }
}
