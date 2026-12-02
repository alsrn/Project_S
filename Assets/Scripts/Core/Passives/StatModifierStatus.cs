using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Passives
{
    /// <summary>수정값이 어느 계산에 붙는지.</summary>
    public enum StatRole
    {
        /// <summary>가진 유닛 자신의 수치 (공격력·방어력·사거리·이동 예산·카드 비용·회복량)</summary>
        Own,
        /// <summary>가진 유닛이 주는 피해 (피해 계산의 공격자일 때)</summary>
        DamageDealt,
        /// <summary>가진 유닛이 받는 피해 (피해 계산의 대상일 때)</summary>
        DamageTaken,
    }

    /// <summary>
    /// 카드·적 기술이 거는 기간 있는 능력치 증감 (공격력 +70, 방어력 ×½, 받는 피해 ×2 …). 수정값이 없으면 재사용 대기 표식으로 쓴다.
    /// 카드 데이터에서 만들고, 전투 초기화 때 패시브 카탈로그에 함께 등록한다 (상태이상 ID 는 카드마다 다르다).
    /// 지속 턴 [잠정]: 건 쪽(출처 유닛) 진영의 턴이 시작될 때마다 1 줄고 0 이면 사라진다. 출처가 없으면(공용 카드) 플레이어 턴 시작 기준.
    /// 그래서 '1턴'짜리는 건 턴과 상대 턴 동안 유지되고, 건 쪽의 다음 턴이 시작될 때 사라진다 (CLAUDE.md 「v3 반영 전 변경」).
    /// </summary>
    public sealed class StatModifierStatus : StatusBehavior
    {
        private readonly bool hasModifier;

        public override string Id { get; }
        public StatKind Stat { get; }
        public StatRole Role { get; }

        /// <summary>곱하기 수정 (1 이면 없음).</summary>
        public Fixed Multiply { get; }

        /// <summary>더하기 수정 (0 이면 없음).</summary>
        public Fixed Add { get; }

        /// <summary>수정값 없는 표식(재사용 대기 등)인지.</summary>
        public bool IsMarker => !hasModifier;

        /// <summary>해로운 효과인지 — 디버프 해제가 지운다.</summary>
        public override bool IsDebuff { get; }

        /// <summary>수정값 없는 표식 (재사용 대기 등). 해로운 효과가 아니다.</summary>
        public static StatModifierStatus Marker(string id) => new StatModifierStatus(id);

        private StatModifierStatus(string id)
        {
            Id = id;
            Multiply = Fixed.One;
            Add = Fixed.Zero;
        }

        /// <summary>화면에 보일 효과 이름 (카드 데이터, 예: '약점 노출'). 비면 효과 내용만 보인다.</summary>
        public string Label { get; }

        public StatModifierStatus(string id, StatKind stat, StatRole role, Fixed multiply, Fixed add, string label = null)
        {
            Id = id;
            Label = label;
            // 주는 피해는 방어 전(Damage), 받는 피해는 방어 후(DamageTaken) 단계에 붙는다 (DamageFormula.Card)
            Stat = role == StatRole.Own ? stat : role == StatRole.DamageDealt ? StatKind.Damage : StatKind.DamageTaken;
            Role = role;
            Multiply = multiply;
            Add = add;
            hasModifier = multiply != Fixed.One || add != Fixed.Zero;
            // 받는 피해는 늘수록, 나머지는 줄수록 해롭다
            bool worse = role == StatRole.DamageTaken
                ? multiply > Fixed.One || add > Fixed.Zero
                : multiply < Fixed.One || add < Fixed.Zero;
            IsDebuff = hasModifier && worse;
        }

        public override void ModifyStat(BattleState state, UnitId holder, StatusRecord status, StatQuery query, StatModifiers mods)
        {
            if (!hasModifier || query.Kind != Stat) return;
            bool applies = Role switch
            {
                StatRole.DamageDealt => query.Subject == holder,
                StatRole.DamageTaken => query.Other == holder,
                _ => query.Subject == holder,
            };
            if (!applies) return;
            if (Multiply != Fixed.One) mods.Multiply(Multiply);
            if (Add != Fixed.Zero) mods.Add(Add);
        }

        public override void OnTurnStart(RuleContext ctx, UnitId holder, StatusRecord status, Team team, int turnNumber)
        {
            var countingTeam = ctx.State.Units.TryGet(status.Source, out var source) ? source.Team : Team.Player;
            if (team == countingTeam) TickDown(ctx, holder, status);
        }

        public override string ToString()
        {
            if (!hasModifier) return Id;
            string what = Role switch
            {
                StatRole.DamageDealt => "주는 피해",
                StatRole.DamageTaken => "받는 피해",
                _ => Stat switch
                {
                    StatKind.Attack => "공격력",
                    StatKind.Defense => "방어력",
                    StatKind.Range => "사거리",
                    StatKind.MoveBudget => "이동",
                    StatKind.CardCost => "카드 비용",
                    StatKind.Heal => "회복량",
                    _ => Stat.ToString(),
                },
            };
            string text = what;
            if (Multiply != Fixed.One) text += $" ×{Multiply}";
            if (Add != Fixed.Zero) text += Add > Fixed.Zero ? $" +{Add}" : $" {Add}";
            return string.IsNullOrEmpty(Label) ? text : $"{Label}: {text}";
        }
    }
}
