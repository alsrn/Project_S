using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core;
using ProjectS.Core.Actions;
using ProjectS.Core.Rules;
using ProjectS.Core.State;
using ProjectS.Presentation.Battle;
using ProjectS.Presentation.Definitions;
using UnityEditor;

namespace ProjectS.Presentation.Tests
{
    /// <summary>
    /// 1스테이지 실제 데이터(Assets/Data)로 전투를 연출 없이 끝까지 돌려 본다 (14.4 '연출 계층 없이도 전투가 끝까지 진행된다').
    /// 플레이어 대역: 매 턴 패의 카드를 앞에서부터, 고를 수 있는 첫 대상에 쓴 뒤 턴을 넘긴다. 에러 로그가 하나도 없어야 한다.
    /// </summary>
    public sealed class StageOneSmokeTests
    {
        private sealed class Log : IBattleLog
        {
            public readonly List<string> Errors = new List<string>();
            public void Info(string message) { }
            public void Warning(string message) { }
            public void Error(string message) => Errors.Add(message);
        }

        private static BattleLaunch Launch(ulong seed)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<GameCatalogAsset>("Assets/Data/GameCatalog.asset");
            Assert.IsNotNull(catalog, "Assets/Data/GameCatalog.asset 이 없습니다");
            var stage = catalog.Stages[0];
            var launch = new BattleLaunch { Stage = stage, Seed = seed };
            var tiles = stage.DeployTiles().ToList();
            for (int i = 0; i < stage.PartySize && i < catalog.Characters.Count; i++)
            {
                launch.Party.Add(catalog.Characters[i]);
                launch.Placements.Add(tiles[tiles.Count / 2 + i * 2]);
            }

            foreach (var card in catalog.CommonCards)
                for (int c = 0; c < card.CopiesInDeck; c++) launch.CommonDeck.Add(card);
            return launch;
        }

        [Test]
        public void StageOne_PlaysToTheEnd_WithoutErrors()
        {
            foreach (ulong seed in new ulong[] { 1, 2, 3 })
            {
                var log = new Log();
                var session = new BattleSession(BattleBuilder.Build(Launch(seed)), new ImmediatePresenter(), log);
                session.Begin();
                int cardsUsed = 0;

                for (int step = 0; step < 400 && !session.IsOver; step++)
                {
                    session.Tick();
                    var manager = session.Manager;
                    if (!manager.Scheduler.IsIdle) continue;
                    var projected = manager.Project(Team.Player);
                    if (projected.State.Turn.ActiveTeam != Team.Player) continue;

                    cardsUsed += PlayHand(session);
                    MoveTowardEnemies(session);
                    manager.EndTurn(Team.Player);
                }

                CollectionAssert.IsEmpty(log.Errors, $"시드 {seed}: 에러 로그");
                Assert.Greater(cardsUsed, 0, $"시드 {seed}: 카드를 한 장도 쓰지 못했다");
                Assert.IsTrue(session.IsOver, $"시드 {seed}: 턴 제한 안에 승패가 나야 한다 (지금 {session.Manager.Outcome})");
            }
        }

        private static int PlayHand(BattleSession session)
        {
            int used = 0;
            var manager = session.Manager;
            foreach (var card in session.Hand())
            {
                var projected = manager.Project(Team.Player);
                if (!session.TryGetCard(projected.State, card, out var action, out var caster)) continue;
                foreach (var targets in Candidates(projected.State, action.Card.Skill, caster))
                {
                    if (!action.CheckPartial(projected, card, caster, Team.Player, targets).IsOk) continue;
                    if (manager.Submit(CardActionDefinition.Request(action, card, caster, Team.Player, targets)).Accepted) used++;
                    break;
                }
            }

            return used;
        }

        /// <summary>한 단계짜리 카드의 대상 후보 (유닛 전부, 타일은 유닛이 있는 칸). 단계가 없으면 빈 목록 하나.</summary>
        private static IEnumerable<List<TargetRef>> Candidates(BattleState state, SkillDefinition skill, UnitId caster)
        {
            if (skill.Steps.Count == 0)
            {
                yield return new List<TargetRef>();
                yield break;
            }

            var step = skill.Steps[0];
            foreach (var unit in state.Units.All.Where(u => !u.IsDefeated))
            {
                if (step.PicksUnit) yield return new List<TargetRef> { TargetRef.ForUnit(unit.Id) };
                if (step.Choice == TargetChoice.Tile && state.Grid.TryGetPosition(unit.Id, out var c))
                    yield return new List<TargetRef> { TargetRef.ForTile(c) };
            }
        }

        private static void MoveTowardEnemies(BattleSession session)
        {
            foreach (var ally in session.Built.Party)
            {
                var projected = session.Manager.Project(Team.Player);
                var state = projected.State;
                if (!state.Units.TryGet(ally, out var u) || u.IsDefeated) continue;
                var enemies = state.Units.All.Where(e => e.Team == Team.Enemy && !e.IsDefeated && state.Grid.IsOnGrid(e.Id))
                    .Select(e => state.Grid.TryGetPosition(e.Id, out var c) ? c : default).ToList();
                if (enemies.Count == 0) return;
                var best = session.Move.Reachable(projected, ally)
                    .OrderBy(p => enemies.Min(e => e.ManhattanDistance(p.Key))).ThenBy(p => p.Value).FirstOrDefault();
                if (best.Value == 0) continue;
                var path = session.Move.SuggestPath(projected, ally, best.Key);
                if (path != null) session.Manager.Submit(MoveActionDefinition.Request(ally, Team.Player, path, session.Rules));
            }
        }
    }
}
