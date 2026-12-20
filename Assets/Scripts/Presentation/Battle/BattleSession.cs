using System.Collections.Generic;
using System.Linq;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Display;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Core.Visibility;

namespace ProjectS.Presentation.Battle
{
    /// <summary>
    /// 전투 하나의 코어 쪽 조립: ActionManager, 표시 창구, 카드 행동, 적 AI. 화면 오브젝트를 모른다.
    /// 매 프레임 Tick 을 부르면 파이프라인이 진행되고, 적 턴이 되면 적 AI 가 같은 파이프라인으로 요청한다 (7.1).
    /// </summary>
    public sealed class BattleSession
    {
        private readonly Dictionary<string, CardActionDefinition> cardActions = new Dictionary<string, CardActionDefinition>();
        private readonly SimpleEnemyAI ai;
        private readonly Dictionary<UnitId, List<SkillActionDefinition>> enemySkills = new Dictionary<UnitId, List<SkillActionDefinition>>();
        private int aiPlannedTurn = -1;

        public BuiltBattle Built { get; }
        public ActionManager Manager { get; }
        public BattleDisplay Display { get; }
        public MoveActionDefinition Move { get; }

        /// <summary>긴급 탈출 장치로 회수한 아군을 배치 칸에 다시 놓는 행동.</summary>
        public RedeployActionDefinition Redeploy { get; }
        public BattleRules Rules => Built.Rules;

        public BattleSession(BuiltBattle built, IActionPresenter presenter, IBattleLog log)
        {
            Built = built;
            Manager = new ActionManager(built.State, built.Random, built.Passives, presenter, log, built.Rules, built.StageRules);
            Display = new BattleDisplay(Manager);
            Move = new MoveActionDefinition(built.Rules);
            Redeploy = new RedeployActionDefinition(built.Stage.DeployTiles(), built.Rules, Manager.Passives);
            foreach (var pair in built.Cards)
                cardActions[pair.Key] = new CardActionDefinition(pair.Value, built.Rules, Manager.Passives);

            // 적 기술: 적 정의의 카드 목록을 우선순위대로. 기술이 없는 적은 기본 공격(공격력 ×1)을 쓴다.
            var fallback = new SkillActionDefinition("공격", SkillDefinition.BasicAttack(Fixed.FromPercent(100)), built.Rules, Manager.Passives);
            foreach (var pair in built.EnemySkills)
                enemySkills[pair.Key] = pair.Value.Count == 0
                    ? new List<SkillActionDefinition> { fallback }
                    : pair.Value.Select(c => new SkillActionDefinition(c.Name, c.Skill, built.Rules, Manager.Passives)).ToList();
            // 대상: 범위 안 무작위 [임시 — 게임디자인 결정에 따라 바뀔 수 있음]
            ai = new SimpleEnemyAI(unit => enemySkills.TryGetValue(unit, out var list) ? list : new List<SkillActionDefinition> { fallback },
                built.Rules, built.AiRandom);
        }

        /// <summary>첫 플레이어 턴 시작: SP 채움·드로우·턴 시작 반응을 평소의 턴 시작 행동으로 처리한다 (7.2).</summary>
        public void Begin() => Manager.Submit(TurnActions.StartRequest(Team.Player, Built.Rules));

        public bool IsOver => Manager.Outcome.IsDecided;

        public void Tick()
        {
            Manager.Update();
            if (Manager.IsShutdown) return;

            // 적 턴: 앞선 처리가 모두 끝나 적 턴 시작이 반영되면 한 번 계획해 제출한다.
            var turn = Manager.Observe(Team.Player).State.Turn;
            if (turn.ActiveTeam == Team.Enemy && Manager.Scheduler.IsIdle && aiPlannedTurn != turn.TurnNumber)
            {
                aiPlannedTurn = turn.TurnNumber;
                ai.TakeTurn(Manager);
            }
        }

        public CardActionDefinition CardAction(string definitionId) =>
            cardActions.TryGetValue(definitionId, out var action) ? action : null;

        /// <summary>카드 한 장의 행동 정의와 시전자 (주인 있는 카드는 주인, 공용 카드는 없음).</summary>
        public bool TryGetCard(BattleState state, CardId card, out CardActionDefinition action, out UnitId caster)
        {
            action = null;
            caster = UnitId.None;
            if (!state.Cards.TryGet(card, out var record)) return false;
            action = CardAction(record.DefinitionId);
            caster = record.Owner;
            return action != null;
        }

        /// <summary>
        /// 플레이어가 조작할 수 있는 턴: 원본(화면에 반영된 턴)과 예상 장부가 모두 플레이어 턴.
        /// 적 AI 는 턴 종료·플레이어 턴 시작까지 한꺼번에 예약하므로, 적 턴 연출 중에는 예상만 플레이어 턴이다 → false (2026-12-19 피드백).
        /// 턴 종료를 요청한 뒤에는 예상이 적 턴이라 false (턴 잠금).
        /// </summary>
        public bool IsPlayerTurn(ProjectedState projected) =>
            projected.State.Turn.ActiveTeam == Team.Player && Manager.Observe(Team.Player).State.Turn.ActiveTeam == Team.Player;

        /// <summary>패에 있는 카드 (예약된 카드는 이미 패를 떠났다, 9.1).</summary>
        public IReadOnlyList<CardId> Hand() => Manager.Observe(Team.Player).State.Cards.Zone(CardZone.Hand).ToList();
    }
}
