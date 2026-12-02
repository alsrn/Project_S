using System;
using System.Collections.Generic;
using System.Linq;
using ProjectS.Core.Actions;
using ProjectS.Core.Passives;
using ProjectS.Core.Rules;
using ProjectS.Core.State;

namespace ProjectS.Core.Display
{
    /// <summary>화면에 보여줄 유닛 값. 현재 값과, 예약된 행동이 모두 실행됐다고 가정한 예상 값을 나란히 담는다.</summary>
    public readonly struct UnitDisplay
    {
        public readonly UnitId Id;
        public readonly string Name;
        public readonly Team Team;
        public readonly long MaxHp;
        public readonly long Hp;
        public readonly long ProjectedHp;
        public readonly bool IsDefeated;
        public readonly bool ProjectedDefeated;
        public readonly GridCoord? Position;
        public readonly GridCoord? ProjectedPosition;

        /// <summary>보호막 남은 양의 합 (현재 값).</summary>
        public readonly long Shield;

        internal UnitDisplay(UnitId id, string name, Team team, long maxHp, long hp, long projectedHp, bool isDefeated,
            bool projectedDefeated, GridCoord? position, GridCoord? projectedPosition, long shield = 0)
        {
            Shield = shield;
            Id = id;
            Name = name;
            Team = team;
            MaxHp = maxHp;
            Hp = hp;
            ProjectedHp = projectedHp;
            IsDefeated = isDefeated;
            ProjectedDefeated = projectedDefeated;
            Position = position;
            ProjectedPosition = projectedPosition;
        }

        /// <summary>예상 값이 현재 값과 다른지 (UI 가 '예상' 표시를 붙일지 정할 때).</summary>
        public bool HasPendingChange =>
            Hp != ProjectedHp || IsDefeated != ProjectedDefeated || !Nullable.Equals(Position, ProjectedPosition);
    }

    /// <summary>화면에 보여줄 맵 오브젝트(벽) 값. 그 진영이 모르는 숨김 요소는 처음부터 들어 있지 않다 (6.2).</summary>
    public readonly struct MapObjectDisplay
    {
        public readonly MapObjectId Id;
        public readonly string Kind;
        public readonly long MaxHp;
        public readonly long Hp;
        public readonly long ProjectedHp;
        public readonly bool IsDestroyed;
        public readonly bool ProjectedDestroyed;
        public readonly GridCoord? Position;

        /// <summary>덫인지 (발견된 덫만 들어온다).</summary>
        public readonly bool IsTrap;
        public readonly bool IsTriggered;

        internal MapObjectDisplay(MapObjectId id, string kind, long maxHp, long hp, long projectedHp, bool isDestroyed,
            bool projectedDestroyed, GridCoord? position, bool isTrap, bool isTriggered)
        {
            IsTrap = isTrap;
            IsTriggered = isTriggered;
            Id = id;
            Kind = kind;
            MaxHp = maxHp;
            Hp = hp;
            ProjectedHp = projectedHp;
            IsDestroyed = isDestroyed;
            ProjectedDestroyed = projectedDestroyed;
            Position = position;
        }

        public bool HasPendingChange => Hp != ProjectedHp || IsDestroyed != ProjectedDestroyed;
    }

    /// <summary>화면에 보여줄 자원 값. 예약분은 Commit 때 이미 원본에 잡혀 있으므로 Available 이 '예약 결과를 가정한' 값이다.</summary>
    public readonly struct ResourceDisplay
    {
        public readonly ResourceKey Key;
        public readonly int Current;
        public readonly int Reserved;

        internal ResourceDisplay(ResourceKey key, int current, int reserved)
        {
            Key = key;
            Current = current;
            Reserved = reserved;
        }

        public int Available => Current - Reserved;
    }

    /// <summary>유닛 정보 창에 띄울 값. 최종 수치는 StatCalculator 를 거친 값이다 (현재 값 기준, 표기 규칙 적용).</summary>
    public sealed class UnitDetail
    {
        public UnitId Id { get; internal set; }
        public long Attack { get; internal set; }
        public long Defense { get; internal set; }
        public int AttackAreaSize { get; internal set; }

        /// <summary>이번 턴에 남은 이동 칸 수와 이동 횟수 (예약을 뺀 값).</summary>
        public int MoveLeft { get; internal set; }
        public int MoveCountLeft { get; internal set; }

        /// <summary>그 진영이 아는 패시브만 (발견하지 않은 적 패시브는 없다, 6.3).</summary>
        public IReadOnlyList<string> PassiveIds { get; internal set; }
        public IReadOnlyList<StatusRecord> Statuses { get; internal set; }

        /// <summary>스택형 효과의 스택 막대 값 (패시브 먼저, 그다음 상태이상).</summary>
        public IReadOnlyList<StackGauge> StackGauges { get; internal set; }
    }

    /// <summary>스택형 효과 하나의 지금 스택 / 최대 스택 (화면의 가로 스택 막대).</summary>
    public readonly struct StackGauge
    {
        /// <summary>패시브 ID 또는 상태이상 ID</summary>
        public readonly string Id;
        public readonly bool FromPassive;
        public readonly int Stacks;
        public readonly int Max;

        public StackGauge(string id, bool fromPassive, int stacks, int max)
        {
            Id = id;
            FromPassive = fromPassive;
            Stacks = stacks;
            Max = max;
        }

        public override string ToString() => $"{Id}:{Stacks}/{Max}";
    }

    /// <summary>한 시점에 한 진영이 볼 수 있는 표시 값 전체. 한 프레임에 한 번 받아서 여러 곳에 그린다.</summary>
    public sealed class DisplaySnapshot
    {
        private readonly Dictionary<UnitId, UnitDisplay> units;
        private readonly Dictionary<ResourceKey, ResourceDisplay> resources;

        public Team Viewer { get; }
        public IReadOnlyList<UnitDisplay> Units { get; }
        public IReadOnlyList<MapObjectDisplay> MapObjects { get; }
        public IReadOnlyList<ResourceDisplay> Resources { get; }

        internal DisplaySnapshot(Team viewer, List<UnitDisplay> units, List<MapObjectDisplay> mapObjects,
            List<ResourceDisplay> resources)
        {
            Viewer = viewer;
            Units = units.AsReadOnly();
            MapObjects = mapObjects.AsReadOnly();
            Resources = resources.AsReadOnly();
            this.units = units.ToDictionary(u => u.Id);
            this.resources = resources.ToDictionary(r => r.Key);
        }

        public bool TryGetUnit(UnitId id, out UnitDisplay unit) => units.TryGetValue(id, out unit);

        public ResourceDisplay GetResource(ResourceKey key) =>
            resources.TryGetValue(key, out var r) ? r : new ResourceDisplay(key, 0, 0);
    }

    /// <summary>
    /// UI 표시 창구 (설계서 4.4). UI 는 장부를 직접 읽지 않고 이 창구 하나로 '화면에 보여줄 값'을 받는다.
    ///
    /// - [확정] 수치 표기 규칙(소수점 처리, 12.4)은 여기 한 곳에서 한다. 방식은 NumberRules.Display.
    /// - [잠정] 현재 값은 원본 장부의 값(그 진영의 관측 장부)을 그대로 돌려준다.
    ///   그래서 UI 값은 필수 연출 경계에서 바뀐다 (4.3 표).
    /// - [재검토 조건] 다단 히트처럼 한 행동 안에서 값이 여러 번 바뀌는 연출이 생기면
    ///   CurrentSource 만 '연출이 명중 순간에 넘겨준 값'으로 바꾼다. UI 쪽 코드는 바꾸지 않는다.
    /// - 예상 값은 예상 장부(5장) 기준이다.
    /// </summary>
    public sealed class BattleDisplay
    {
        private readonly ActionManager manager;
        private readonly NumberRules numbers;

        public BattleDisplay(ActionManager manager, NumberRules numbers = null)
        {
            this.manager = manager ?? throw new ArgumentNullException(nameof(manager));
            this.numbers = numbers ?? manager.Rules.Numbers;
        }

        public DisplaySnapshot Snapshot(Team viewer)
        {
            var current = CurrentSource(viewer);
            var projected = manager.Project(viewer).State;

            var units = new List<UnitDisplay>();
            foreach (var u in current.Units.All)
            {
                var p = projected.Units.TryGet(u.Id, out var pu) ? pu : u;
                units.Add(new UnitDisplay(u.Id, u.ToString(), u.Team,
                    numbers.ToDisplay(u.BaseStats.MaxHp), numbers.ToDisplay(u.Hp), numbers.ToDisplay(p.Hp),
                    u.IsDefeated, p.IsDefeated, PositionOf(current, u.Id), PositionOf(projected, u.Id),
                    numbers.ToDisplay(UnitState.ShieldTotal(u, manager.Passives))));
            }

            var mapObjects = new List<MapObjectDisplay>();
            foreach (var o in current.MapObjects.All)
            {
                var p = projected.MapObjects.TryGet(o.Id, out var po) ? po : o;
                mapObjects.Add(new MapObjectDisplay(o.Id, o.Kind, numbers.ToDisplay(o.MaxHp), numbers.ToDisplay(o.Hp),
                    numbers.ToDisplay(p.Hp), o.IsDestroyed, p.IsDestroyed,
                    current.Grid.TryGetPosition(o.Id, out var pos) ? pos : (GridCoord?)null,
                    MapObjectState.IsTrap(o), o.IsTriggered));
            }

            var resources = current.Resources.All
                .Select(pair => new ResourceDisplay(pair.Key, pair.Value.Current, pair.Value.Reserved))
                .ToList();

            return new DisplaySnapshot(viewer, units, mapObjects, resources);
        }

        /// <summary>
        /// 카드에 띄울 최종 피해량 (CLAUDE.md 「v3 반영 전 변경」). 대상을 고르기 전(target = None)에는 사용자 쪽 수정값까지,
        /// 대상을 가리키면 대상의 수정값과 방어력까지 반영한다. 예상 장부 기준이고, 실제 실행과 같은 계산식을 쓴다 (5.4).
        /// 피해 효과가 여럿이면 그 단계를 가리키는 피해 효과의 합이다. 피해 효과가 없는 카드는 0.
        /// </summary>
        public long CardDamage(Team viewer, CardActionDefinition card, UnitId actor, UnitId target = default) =>
            CardDamage(viewer, card, actor, target.IsValid ? TargetRef.ForUnit(target) : (TargetRef?)null);

        public long CardDamage(Team viewer, CardActionDefinition card, UnitId actor, TargetRef? target, int step = 0)
        {
            var projected = manager.Project(viewer).State;
            return numbers.ToDisplay(card.Card.Skill.PreviewDamage(projected, manager.Passives, viewer, actor, target, step));
        }

        /// <summary>카드에 띄울 최종 SP 비용.</summary>
        public int CardSpCost(Team viewer, CardActionDefinition card, UnitId actor) =>
            card.FinalSpCost(manager.Project(viewer).State, viewer, actor);

        /// <summary>유닛 정보 창 값. 그 진영의 관측 장부 기준 — 숨은 패시브는 나오지 않는다. 장부에 없으면 null.</summary>
        public UnitDetail Detail(Team viewer, UnitId unit)
        {
            var state = CurrentSource(viewer);
            if (!state.Units.TryGet(unit, out var u)) return null;
            var passives = manager.Passives;
            var stats = u.BaseStats;
            return new UnitDetail
            {
                Id = unit,
                Attack = numbers.ToDisplay(StatCalculator.Calculate(state, passives, viewer,
                    new StatQuery(StatKind.Attack, unit, UnitId.None), stats.Attack)),
                Defense = numbers.ToDisplay(StatCalculator.Calculate(state, passives, viewer,
                    new StatQuery(StatKind.Defense, unit, UnitId.None), stats.Defense)),
                AttackAreaSize = TargetEvaluator.AttackAreaSize(state, passives, numbers, viewer, unit),
                MoveLeft = ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveBudget, unit)),
                MoveCountLeft = ResourceSystem.Available(state, ResourceKey.ForUnit(ResourceKind.MoveCount, unit)),
                PassiveIds = u.PassiveIds.ToList(),
                Statuses = u.Statuses.ToList(),
                StackGauges = StackGauges(state, passives, u),
            };
        }

        /// <summary>스택형 패시브(이 진영이 아는 것만)와 스택형 상태이상의 지금 스택 / 최대 스택. 패시브 먼저, 그다음 상태이상.</summary>
        private static List<StackGauge> StackGauges(BattleState state, PassiveCatalog passives, UnitRecord u)
        {
            var gauges = new List<StackGauge>();
            if (passives == null) return gauges;
            foreach (var id in u.PassiveIds)
                if (passives.TryGet(id, out var p) && p.TryGetStackGauge(state, u.Id, out int stacks, out int max) && max > 0)
                    gauges.Add(new StackGauge(id, true, stacks, max));
            foreach (var s in u.Statuses)
                if (passives.TryGetStatus(s.StatusId, out var b) && b.MaxStacks > 0)
                    gauges.Add(new StackGauge(s.StatusId, false, s.Stacks, b.MaxStacks));
            return gauges;
        }

        /// <summary>현재 값의 출처. 바꿀 곳은 여기 하나다 (4.4 재검토 조건).</summary>
        private BattleState CurrentSource(Team viewer) => manager.Observe(viewer).State;

        private static GridCoord? PositionOf(BattleState state, UnitId id) =>
            state.Grid.TryGetPosition(id, out var pos) ? pos : (GridCoord?)null;
    }
}
