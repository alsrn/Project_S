using System;
using System.Collections.Generic;
using System.Linq;

namespace ProjectS.Core.State
{
    /// <summary>
    /// 전투 시작 시 초기화 (설계서 2.3 의 원본 변경 경로 1). 장부를 처음 채우는 유일한 공개 수단이다.
    /// Build() 한 뒤에는 더 쓸 수 없다 — 이후 원본은 결과 반영과 예약 절차로만 바뀐다.
    /// 좌표는 내부 좌표(0부터)로 받는다. 기획 표기 변환은 GridCoord.FromDesign 에서 한다.
    /// </summary>
    public sealed class BattleSetup
    {
        private BattleState state;

        public BattleSetup(int width, int height)
        {
            state = new BattleState(width, height);
        }

        /// <summary>유닛을 추가한다. 배치 순서는 진영별로 추가한 순서다 (아군은 파티 슬롯 순서로 추가할 것, 설계서 12.5).</summary>
        public UnitId AddUnit(string definitionId, Team team, UnitStats stats, GridCoord? position = null,
            IEnumerable<string> passiveIds = null)
        {
            var s = Current;
            var id = s.Units.IssueId();
            s.Units.Add(new UnitRecord(id, definitionId, team, s.Units.NextDeployOrder(team), stats, passiveIds));
            if (position.HasValue)
            {
                RequireFree(s, position.Value);
                s.Grid.PlaceUnit(id, position.Value);
            }

            return id;
        }

        /// <summary>맵 오브젝트를 놓는다. 숨김 요소(덫)는 칸을 점유하지 않고 깔린다 (6.2).</summary>
        public MapObjectId AddMapObject(string kind, Fixed maxHp, GridCoord position, bool isHidden = false)
        {
            var s = Current;
            var id = s.MapObjects.IssueId();
            s.MapObjects.Add(new MapObjectRecord(id, kind, maxHp, isHidden));
            RequireFree(s, position);
            if (isHidden) s.Grid.PlaceFloorObject(id, position);
            else s.Grid.PlaceMapObject(id, position);
            return id;
        }

        /// <summary>숨겨진 덫 (6.2). 플레이어 유닛이 들어서면 발동한다.</summary>
        public MapObjectId AddTrap(GridCoord position) => AddMapObject("trap", Fixed.Zero, position, isHidden: true);

        public void SetTile(GridCoord position, TileRecord tile) => Current.Grid.SetTile(position, tile);

        public void SetResource(ResourceKey key, int current)
        {
            if (current < 0) throw new ArgumentOutOfRangeException(nameof(current));
            Current.Resources.Set(key, new ResourceAmount(current, 0));
        }

        public CardId AddCard(string definitionId, UnitId owner, CardZone zone = CardZone.Deck)
        {
            var s = Current;
            var id = s.Cards.IssueId();
            s.Cards.Add(new CardRecord(id, definitionId, owner), zone);
            return id;
        }

        public void SetTurn(Team activeTeam, int turnNumber)
        {
            Current.Turn.ActiveTeam = activeTeam;
            Current.Turn.TurnNumber = turnNumber;
        }

        /// <summary>이전 시도에서 발견한 숨김 요소 (저장 데이터에서 전달, 설계서 6.2).</summary>
        public void MarkDiscovered(MapObjectId id) => Current.Discovery.Add(id);

        /// <summary>이전 시도에서 발견한 적 패시브 (저장 데이터에서 전달, 설계서 6.3).</summary>
        public void MarkDiscovered(PassiveDiscoveryKey key) => Current.Discovery.Add(key);

        /// <summary>
        /// 초기화를 끝낸다. 전장에 있는 유닛마다 이동 횟수와 이동 예산을 채운다 (SetResource 로 직접 정한 칸은 그대로 둔다).
        /// 매 턴 다시 채우는 일은 턴 시작 처리(7.2, 부록 A-9)가 같은 계산 함수로 한다.
        /// </summary>
        public BattleState Build(Passives.PassiveCatalog passives = null, NumberRules numbers = null)
        {
            var built = Current;
            numbers ??= NumberRules.Default;
            foreach (var unit in built.Units.All)
            {
                if (!built.Grid.IsOnGrid(unit.Id)) continue;
                var countKey = ResourceKey.ForUnit(ResourceKind.MoveCount, unit.Id);
                var budgetKey = ResourceKey.ForUnit(ResourceKind.MoveBudget, unit.Id);
                if (!built.Resources.Has(countKey))
                    built.Resources.Set(countKey, new ResourceAmount(Rules.ResourceSystem.TurnMoveCount, 0));
                if (!built.Resources.Has(budgetKey))
                    built.Resources.Set(budgetKey, new ResourceAmount(
                        Rules.ResourceSystem.TurnMoveBudget(built, passives, numbers, built.Turn.ActiveTeam, unit.Id), 0));
            }

            state = null;
            return built;
        }

        private BattleState Current => state ?? throw new InvalidOperationException("이미 Build() 한 BattleSetup 입니다");

        private static void RequireFree(BattleState s, GridCoord c)
        {
            if (!s.Grid.IsInside(c)) throw new ArgumentOutOfRangeException(nameof(c), $"맵 밖의 좌표 {c}");
            if (!s.Grid.GetOccupant(c).IsEmpty) throw new InvalidOperationException($"이미 점유된 타일 {c}");
            if (s.Grid.MapObjectsAt(c).Any()) throw new InvalidOperationException($"이미 오브젝트가 있는 타일 {c}");
        }
    }
}
