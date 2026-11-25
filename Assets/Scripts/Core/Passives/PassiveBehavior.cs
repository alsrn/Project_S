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

    /// <summary>행동 실행 전·후 반응 지점이 받는 정보.</summary>
    public readonly struct ActionEvent
    {
        public readonly string ActionName;
        public readonly UnitId Actor;
        public readonly Team Team;

        public ActionEvent(string actionName, UnitId actor, Team team)
        {
            ActionName = actionName;
            Actor = actor;
            Team = team;
        }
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
    /// 반응 지점 목록은 [잠정 · 디자인 확인] (설계서 12.3) — 패시브 초안 3~5개를 받아 조정한다.
    /// TODO: 자기 패시브 상태 칸을 바꾸는 문 1 함수(PassiveSlotChanged)는 첫 실제 패시브와 함께 추가한다.
    /// </summary>
    public abstract class PassiveBehavior
    {
        /// <summary>PassiveCatalog 와 UnitRecord.PassiveIds 에서 쓰는 ID.</summary>
        public abstract string Id { get; }

        public virtual void OnTurnStart(RuleContext ctx, UnitId owner, Team team, int turnNumber) { }
        public virtual void OnTurnEnd(RuleContext ctx, UnitId owner, Team team, int turnNumber) { }
        public virtual void BeforeAction(RuleContext ctx, UnitId owner, ActionEvent action) { }
        public virtual void AfterAction(RuleContext ctx, UnitId owner, ActionEvent action) { }
        public virtual void AfterDamageDealt(RuleContext ctx, UnitId owner, DamageEvent damage) { }
        public virtual void AfterDamageTaken(RuleContext ctx, UnitId owner, DamageEvent damage) { }
        public virtual void OnTileEntered(RuleContext ctx, UnitId owner, UnitId mover, GridCoord coord) { }
        public virtual void OnDefeated(RuleContext ctx, UnitId owner, UnitId defeated, UnitId cause) { }

        /// <summary>
        /// 수치 계산 단계 (설계서 12.4). owner 가 query 의 Subject 또는 Other 일 때 호출된다.
        /// 장부를 읽기만 하고, 수정값을 mods 에 더한다.
        /// </summary>
        public virtual void ModifyStat(BattleState state, UnitId owner, StatQuery query, StatModifiers mods) { }
    }
}
