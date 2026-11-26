using System;
using System.Collections.Generic;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Visibility
{
    /// <summary>
    /// 예상 장부 생성 (설계서 5.3). 관측 장부 + 아직 반영되지 않은 행동(재생 중인 행동 포함)을 Queue 순서대로 예상 적용한다.
    ///
    /// - 실제 사본 계산과 같은 코드(ActionExecution, 문 1)를 쓴다. 다른 것은 맥락뿐이다 (5.4):
    ///   무작위는 '예상대로'로 고정, 결과 묶음은 버림, 연출·알림 없음.
    /// - 재생 중인 행동의 실제 계산 결과는 쓰지 않는다. 숨겨진 덫 같은 비공개 결과가 들어 있을 수 있어서
    ///   공개 정보 기준으로 처음부터 다시 예상한다 (5.1).
    /// - [잠정] 캐싱하지 않고 매번 처음부터 계산한다 (5.3).
    /// - 예상 계산의 실패는 원본의 실패가 아니다. 예상에서 판정을 통과하지 못한 행동은 건너뛴다.
    /// - 이동 실패의 같은 Actor 취소 (10.2): 예상에서 이동이 판정을 통과하지 못하거나 중단되면(목적지 미도달),
    ///   실제로도 그 Actor 의 남은 행동은 취소될 것이므로 예상에서도 뺀다. 다른 Actor 의 행동은 그대로 예상한다.
    /// </summary>
    internal static class QueueProjection
    {
        public static ProjectedState Build(ObservedState observed, IEnumerable<ActionInstance> unapplied,
            PassiveCatalog passives, IBattleLog log)
        {
            var current = observed.State;
            var random = new ProjectionRandom();
            var expectedDefeats = new Dictionary<UnitId, GridCoord>();
            var failedMovers = new HashSet<UnitId>();

            foreach (var action in unapplied)
            {
                bool isMove = action.Definition.Category == ActionCategory.Move && action.Args.Actor.IsValid;
                if (action.Args.Actor.IsValid && failedMovers.Contains(action.Args.Actor)) continue;

                // 예상 적용 여부는 원본과 같은 엄격한 판단으로 본다 — 예상에서 이미 쓰러진 대상을 노리는 행동은
                // 실제로도 Revalidate 에서 실패할 것이므로 그 효과와 비용 소모를 예상하지 않는다.
                if (!ActionValidator.Judge(JudgeContext.ForLedger(current), action.Definition, action.Args).IsOk)
                {
                    if (isMove) failedMovers.Add(action.Args.Actor);
                    continue;
                }

                var ctx = new RuleContext(current, RuleMode.Projection, random, passives, log);
                try
                {
                    ActionExecution.Run(ctx, action.Definition, action.Args, action.ReservedCosts);
                }
                catch (Exception e)
                {
                    log.Error($"[예상 계산 예외] {action}: {e}");
                    if (isMove) failedMovers.Add(action.Args.Actor);
                    continue;
                }

                if (isMove && ctx.Bundle.Outcome == ActionOutcome.Interrupted) failedMovers.Add(action.Args.Actor);

                foreach (var unit in ctx.State.Units.All)
                    if (unit.IsDefeated && current.Units.TryGet(unit.Id, out var before) && !before.IsDefeated &&
                        current.Grid.TryGetPosition(unit.Id, out var lastPosition))
                        expectedDefeats[unit.Id] = lastPosition;

                current = ctx.State;
            }

            return new ProjectedState(observed.Viewer, current, expectedDefeats);
        }
    }
}
