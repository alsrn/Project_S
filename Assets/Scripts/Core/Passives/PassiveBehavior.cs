using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Passives
{
    /// <summary>피해 반응 지점이 받는 정보. Amount 는 실제로 적용된 최종 피해량이다.</summary>
    public readonly struct DamageEvent
    {
        public readonly UnitId Attacker;
        public readonly UnitId Target;
        public readonly Fixed Amount;

        public DamageEvent(UnitId attacker, UnitId target, Fixed amount)
        {
            Attacker = attacker;
            Target = target;
            Amount = amount;
        }
    }

    /// <summary>
    /// 행동 실행 전·후 반응 지점이 받는 정보 (12.3: 행동 종류, Actor, 대상).
    /// Tags 는 행동 정의의 태그 (카드 태그 등), Targets 는 요청에 담긴 대상 전부다.
    /// </summary>
    public readonly struct ActionEvent
    {
        public readonly string ActionName;
        public readonly UnitId Actor;
        public readonly Team Team;
        public readonly IReadOnlyList<string> Tags;
        public readonly IReadOnlyList<TargetRef> Targets;

        public ActionEvent(string actionName, UnitId actor, Team team, IReadOnlyList<string> tags = null,
            IReadOnlyList<TargetRef> targets = null)
        {
            ActionName = actionName;
            Actor = actor;
            Team = team;
            Tags = tags ?? Array.Empty<string>();
            Targets = targets ?? Array.Empty<TargetRef>();
        }

        public bool HasTag(string tag) => Tags.Contains(tag);

        /// <summary>대상 중에 Actor 진영이 아닌 유닛이 있는지 (이미 쓰러졌어도 기록이 남아 있으면 센다).</summary>
        public bool TargetsEnemyOf(BattleState state, Team team) =>
            Targets.Any(t => t.Kind == TargetKind.Unit && state.Units.TryGet(t.Unit, out var u) && u.Team != team);
    }

    /// <summary>
    /// 패시브 하나 = 코드 클래스 하나 (설계서 12.1). 필요한 반응 지점·수치 수정 함수만 재정의한다.
    ///
    /// 패시브는 상태를 갖지 않는다. 전투 중 바뀌는 값은 장부의 패시브 상태 칸(UnitRecord.PassiveSlots)에 둔다.
    /// 클래스 필드에 전투 상태를 두면 장부를 복사할 때 함께 복사되지 않아 미리보기와 실제가 달라진다.
    ///
    /// 할 수 있는 일: 장부 읽기, 문 1 함수로 변경 요청(UnitState.ApplyDamage 등), ctx.Random 사용.
    /// 하면 안 되는 일: 게임오브젝트·MonoBehaviour·알림 접근, 장부 직접 수정, 자체 무작위.
    /// 예상 계산에서도 같은 클래스가 그대로 실행된다.
    ///
    /// 반응 지점 목록은 [잠정 · 디자인 확인] (설계서 12.3) — 패시브 초안(광분·불굴·급성 중독)에 맞춰 조정했다.
    /// 자기 패시브 상태 칸은 UnitState.SetPassiveSlot(칸 이름은 SlotKey) 으로, 다른 유닛의 표식은 상태이상(Statuses)으로 바꾼다.
    ///
    /// 적 패시브의 발견 (6.3): 반응 지점에서 장부를 바꾸거나 수치 계산에서 수정값을 내면 '발동'으로 보고 발견 기록을 남긴다.
    /// 그래서 효과가 없을 때는 장부를 건드리지 않고(같은 값 쓰기는 적히지 않는다), 수정값도 내지 않는다.
    /// </summary>
    public abstract class PassiveBehavior
    {
        /// <summary>PassiveCatalog 와 UnitRecord.PassiveIds 에서 쓰는 ID.</summary>
        public abstract string Id { get; }

        /// <summary>
        /// 스택형 패시브면 지금 스택과 최대 스택 (화면의 스택 막대, 표시용). 기본은 스택형 아님.
        /// 관측 장부를 받는다 — 발견하지 않은 패시브는 표시 창구가 묻지 않는다.
        /// </summary>
        public virtual bool TryGetStackGauge(BattleState state, UnitId owner, out int stacks, out int max)
        {
            stacks = 0;
            max = 0;
            return false;
        }

        /// <summary>이 패시브가 다른 유닛에게 붙이는 상태이상. 카탈로그가 함께 등록한다.</summary>
        public virtual IEnumerable<StatusBehavior> Statuses => Array.Empty<StatusBehavior>();

        /// <summary>패시브 상태 칸 이름 "패시브ID.이름". 관측 장부가 발견하지 않은 패시브의 칸을 접두어로 지운다.</summary>
        public static string SlotKey(string passiveId, string name) => $"{passiveId}.{name}";

        protected string Slot(string name) => SlotKey(Id, name);

        protected static Fixed NumberSlot(BattleState state, UnitId owner, string key) =>
            state.Units.TryGet(owner, out var u) && u.PassiveSlots.TryGetValue(key, out var v) ? v.Number : Fixed.Zero;

        protected static bool FlagSlot(BattleState state, UnitId owner, string key) =>
            state.Units.TryGet(owner, out var u) && u.PassiveSlots.TryGetValue(key, out var v) && v.Flag;

        public virtual void OnTurnStart(RuleContext ctx, UnitId owner, Team team, int turnNumber) { }
        public virtual void OnTurnEnd(RuleContext ctx, UnitId owner, Team team, int turnNumber) { }
        public virtual void BeforeAction(RuleContext ctx, UnitId owner, ActionEvent action) { }
        public virtual void AfterAction(RuleContext ctx, UnitId owner, ActionEvent action) { }
        public virtual void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent damage) { }
        public virtual void AfterDamageTaken(RuleContext ctx, UnitId owner, DamageEvent damage) { }

        /// <summary>'피격 후': 공격자가 있는 공격에 맞고 살아남았다 (피해 0·보호막 흡수 포함). damage.Amount 는 보호막 전 피해량.</summary>
        public virtual void AfterHit(RuleContext ctx, UnitId owner, DamageEvent hit) { }
        public virtual void OnTileEntered(RuleContext ctx, UnitId owner, UnitId mover, GridCoord coord) { }
        public virtual void OnDefeated(RuleContext ctx, UnitId owner, UnitId defeated, UnitId cause) { }

        /// <summary>
        /// 수치 계산 단계 (설계서 12.4). owner 가 query 의 Subject 또는 Other 일 때 호출된다.
        /// 장부를 읽기만 하고, 수정값을 mods 에 더한다.
        /// </summary>
        public virtual void ModifyStat(BattleState state, UnitId owner, StatQuery query, StatModifiers mods) { }
    }
}
