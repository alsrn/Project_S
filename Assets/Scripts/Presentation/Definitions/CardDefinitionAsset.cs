using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using UnityEngine;

namespace ProjectS.Presentation.Definitions
{
    /// <summary>
    /// 카드 정의 에셋. 전투 초기화 때 Core 의 CardDefinition(순수 데이터)으로 바꿔 넘긴다. 값은 모두 임시값이다.
    /// 대상 단계 목록과 효과 목록을 비워 두면 '공격 범위 안의 적 또는 벽 하나에게 계수 피해'인 기본 공격 카드가 된다.
    /// 만들기: Project 창 우클릭 > Create > Project S > 카드 정의.
    /// </summary>
    [CreateAssetMenu(menuName = "Project S/카드 정의", fileName = "CardDefinition")]
    public sealed class CardDefinitionAsset : ScriptableObject
    {
        public enum EffectKind
        {
            [InspectorName("계수 피해 (수치 = 계수 %)")] CoefficientDamage,
            [InspectorName("고정 피해 (수치 = 피해량)")] FixedDamage,
            [InspectorName("카드 뽑기 (수치 = 장수)")] DrawCards,
            [InspectorName("경로 이동 (대상 단계 = 유닛, 두 번째 단계 = 경로)")] MoveAlongPath,
            [InspectorName("순간 이동 (대상 단계 = 유닛, 두 번째 단계 = 타일)")] Teleport,
            [InspectorName("회복 (수치 = 양 또는 %, 회복 기준)")] Heal,
            [InspectorName("능력치 증감 (능력치·대상·곱하기 %·수치 = 더하기, 지속 턴)")] StatModifier,
            [InspectorName("디버프 해제")] Cleanse,
            [InspectorName("SP 회복 (수치)")] RestoreSp,
            [InspectorName("이번 턴 이동 추가 (수치 = 칸)")] GrantMove,
            [InspectorName("범위 고정 피해 (대상 단계 = 타일, 범위 크기, 진영, 수치 = 피해량)")] AreaFixedDamage,
            [InspectorName("범위 능력치 증감 (대상 단계 = 타일, 범위 크기, 진영, 능력치·곱하기 %·수치, 지속 턴)")] AreaStatModifier,
            [InspectorName("재사용 대기 (지속 턴)")] Cooldown,
            [InspectorName("보호막 (대상, 수치 = 흡수량, 지속 턴)")] Shield,
            [InspectorName("기절 (대상, 지속 턴)")] Stun,
            [InspectorName("반격 (대상, 지속 턴)")] Counter,
            [InspectorName("회수 — 긴급 탈출 (대상 = 아군)")] Recall,
            [InspectorName("재충전 (마지막 사용 카드 → 패)")] Recharge,
            [InspectorName("복제 (대상 단계 = 패의 카드)")] CopyCard,
            [InspectorName("고른 패의 카드 버리기")] DiscardChosen,
            [InspectorName("패에서 무작위로 버리기 (수치 = 장수)")] DiscardRandom,
            [InspectorName("줄 고정 피해 (대상 단계 = 기준 타일, 두 번째 단계 = 방향 타일, 진영, 수치 = 피해량)")] LineFixedDamage,
        }

        [Serializable]
        public sealed class TargetStepEntry
        {
            [Tooltip("고르는 것. 경로는 항상 마지막 단계")]
            public TargetChoice choice = TargetChoice.UnitOrMapObject;

            [Tooltip("유닛을 고를 때의 진영 조건 (사용하는 쪽 기준)")]
            public TeamRelation relation = TeamRelation.Enemy;

            [Tooltip("거리 조건. 공용 카드(주인 없음)는 '시전자 공격 범위'를 쓸 수 없다")]
            public RangeBasis range = RangeBasis.CasterAttackArea;

            [Tooltip("'앞 단계 유닛에서' 거리(상하좌우 칸 수), 경로 단계면 최대 길이")]
            [Min(0)] public int distance;

            [Tooltip("거리 기준 / 경로를 걸을 유닛이 있는 앞 단계 번호 (0부터)")]
            public int fromStep = -1;

            internal TargetStep ToStep() => new TargetStep(choice, relation, range, distance, fromStep);
        }

        [Serializable]
        public sealed class EffectEntry
        {
            public EffectKind kind = EffectKind.CoefficientDamage;

            [Tooltip("계수 피해: 계수 %, 고정 피해: 피해량, 카드 뽑기: 장수, 회복: 양 또는 %, 능력치 증감: 더하는 값 (음수 가능)")]
            public int amount = DefaultCoefficientPercent;

            [Tooltip("대상 단계 번호 (0부터). −1 = 시전자 자신 (회복·능력치 증감·디버프 해제·이동 추가)")]
            [Min(-1)] public int targetStep;

            [Tooltip("경로 이동·순간 이동: 경로 / 도착 칸의 단계 번호")]
            [Min(0)] public int secondStep = 1;

            [Tooltip("계수 피해: 방어력을 빼지 않는다")]
            public bool ignoreDefense;

            [Tooltip("회복 기준")]
            public HealBasis healBasis = HealBasis.Fixed;

            [Tooltip("능력치 증감: 어느 수치인지")]
            public StatKind stat = StatKind.Attack;

            [Tooltip("능력치 증감: 자기 수치 / 주는 피해 / 받는 피해")]
            public StatRole role = StatRole.Own;

            [Tooltip("능력치 증감: 곱하기 % (100 = 없음, 50 = ½, 200 = ×2)")]
            [Min(0)] public int multiplyPercent = 100;

            [Tooltip("능력치 증감·재사용 대기·보호막: 지속 턴 (건 쪽 진영의 턴이 시작될 때마다 1 줄어든다)")]
            [Min(1)] public int turns = 1;

            [Tooltip("범위 효과: N×N 의 N")]
            [Min(1)] public int areaSize = 3;

            [Tooltip("범위 효과: 맞는 진영 (사용하는 쪽 기준)")]
            public TeamRelation relation = TeamRelation.Enemy;

            [Tooltip("능력치 증감·보호막: 화면에 보일 효과 이름 (예: 약점 노출). 비우면 효과 내용만")]
            public string label = "";

            /// <summary>상태이상 ID 는 카드 ID 와 효과 순서로 만든다 — 카드마다 다르다.</summary>
            internal SkillEffect ToEffect(string cardId, int index)
            {
                string statusId = $"{cardId}#{index}";
                StatModifierStatus Status() =>
                    new StatModifierStatus(statusId, stat, role, Fixed.FromPercent(multiplyPercent), Fixed.FromInt(amount), label);
                return kind switch
                {
                    EffectKind.CoefficientDamage => new CoefficientDamageEffect(targetStep, Fixed.FromPercent(amount), ignoreDefense),
                    EffectKind.FixedDamage => new FixedDamageEffect(targetStep, Fixed.FromInt(amount)),
                    EffectKind.DrawCards => new DrawCardsEffect(amount),
                    EffectKind.MoveAlongPath => new MoveAlongPathEffect(targetStep, secondStep),
                    EffectKind.Teleport => new TeleportEffect(targetStep, secondStep),
                    EffectKind.Heal => new HealEffect(targetStep, healBasis,
                        healBasis == HealBasis.Fixed ? Fixed.FromInt(amount) : Fixed.FromPercent(amount)),
                    EffectKind.StatModifier => new ApplyStatusEffect(targetStep, Status(), turns),
                    EffectKind.Cleanse => new CleanseEffect(targetStep),
                    EffectKind.RestoreSp => new RestoreSpEffect(amount),
                    EffectKind.GrantMove => new GrantMoveEffect(targetStep, amount),
                    EffectKind.AreaFixedDamage => new AreaFixedDamageEffect(targetStep, areaSize, relation, Fixed.FromInt(amount)),
                    EffectKind.AreaStatModifier => new AreaStatusEffect(targetStep, areaSize, relation, Status(), turns),
                    EffectKind.Shield => new GrantShieldEffect(targetStep, new ShieldStatus(statusId, label), Fixed.FromInt(amount), turns),
                    EffectKind.Stun => new ApplyStatusEffect(targetStep, new StunStatus(statusId), turns),
                    EffectKind.Counter => new ApplyStatusEffect(targetStep, new CounterStatus(statusId), turns),
                    EffectKind.Recall => new RecallEffect(targetStep),
                    EffectKind.Recharge => new RechargeEffect(),
                    EffectKind.CopyCard => new CopyCardEffect(targetStep),
                    EffectKind.DiscardChosen => new DiscardChosenEffect(),
                    EffectKind.DiscardRandom => new DiscardRandomEffect(amount),
                    EffectKind.LineFixedDamage => new LineFixedDamageEffect(targetStep, secondStep, relation, Fixed.FromInt(amount)),
                    _ => new CooldownEffect(statusId, turns),
                };
            }
        }

        [SerializeField] private string definitionId = "card";
        [SerializeField] private string displayName = "기본 공격";

        [Tooltip("기본 SP 비용. 음수는 쓰지 않는다")]
        [SerializeField, Min(0)] private int spCost = DefaultSpCost;

        [Tooltip("대상 단계와 효과 목록이 비었을 때 쓰는 기본 공격의 피해 계수(%). 150 = ×1.5")]
        [SerializeField, Min(0)] private int damageCoefficientPercent = DefaultCoefficientPercent;

        [Tooltip("대상을 고르는 순서. 비우면 '공격 범위 안의 적 또는 벽 하나'")]
        [SerializeField] private List<TargetStepEntry> targetSteps = new List<TargetStepEntry>();

        [Tooltip("위에서부터 차례로 실행한다. 비우면 기본 공격(계수 피해)")]
        [SerializeField] private List<EffectEntry> effects = new List<EffectEntry>();

        [Tooltip("카드 태그. 패시브가 특정 카드를 알아보는 데 쓴다 (frenzy = 광분 중첩 카드)")]
        [SerializeField] private List<string> tags = new List<string>();

        [Header("덱·표시")]
        [Tooltip("덱에 넣는 장 수. 0 이면 덱에서 뺀다")]
        [SerializeField, Min(0)] private int copiesInDeck = 1;

        [Tooltip("카드에 적는 설명")]
        [SerializeField, TextArea(2, 4)] private string description = "";

        [Tooltip("궁극기 카드. 시전 때 컷씬을 띄운다 (그림이 없으면 이름만)")]
        [SerializeField] private bool ultimate;

        [Tooltip("궁극기 컷씬 (배경 투명 PNG)")]
        [SerializeField] private Sprite cutscene;

        [Tooltip("카드 그림. 없어도 된다")]
        [SerializeField] private Sprite art;

        public const int DefaultSpCost = 1;
        public const int DefaultCoefficientPercent = 100;

        public string DefinitionId => string.IsNullOrEmpty(definitionId) ? name : definitionId;
        public string DisplayName => displayName;
        public int SpCost => spCost;
        public int CopiesInDeck => copiesInDeck;
        public string Description => description;
        public bool IsUltimate => ultimate;
        public Sprite Cutscene => cutscene;
        public Sprite Art => art;

        /// <summary>정의가 맞지 않으면(단계 번호가 틀림 등) ArgumentException — 사유가 메시지에 담긴다.</summary>
        public CardDefinition ToDefinition()
        {
            string id = DefinitionId;
            if (effects.Count == 0 && targetSteps.Count == 0)
                return new CardDefinition(id, displayName, spCost, Fixed.FromPercent(damageCoefficientPercent), tags);

            var skill = new SkillDefinition(targetSteps.Select(s => s.ToStep()), effects.Select((e, i) => e.ToEffect(id, i)));
            return new CardDefinition(id, displayName, spCost, skill, tags);
        }

        /// <summary>에셋이 없을 때 쓰는 임시 카드.</summary>
        public static CardDefinition DefaultDefinition() =>
            new CardDefinition("basic-attack", "기본 공격", DefaultSpCost, Fixed.FromPercent(DefaultCoefficientPercent));
    }
}
