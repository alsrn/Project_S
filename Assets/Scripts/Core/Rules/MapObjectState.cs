using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 맵 오브젝트 기록의 소유 로직 (설계서 11.1). 패턴은 UnitState 와 같다.
    /// 문 1 (규칙 경유): ApplyDamage → HP 0 이면 Destroy → 점유 해제 (GridSystem). 원인 행동은 파급 효과를 직접 알 필요가 없다.
    /// 문 2 (결과 반영): Write* — 변화를 적기만 한다.
    /// 임시값 (CLAUDE.md 「v3 반영 전 변경」): 벽 방어력은 0, 피해 계산식은 카드 피해와 같다. 벽은 모든 유닛의 이동을 막고,
    /// 파괴되면 칸이 비어 지나가고 멈출 수 있다.
    /// 덫 (6.2, 8.2, 8.3, CLAUDE.md 「v3 반영 전 변경」): 숨김 요소 = 덫 [잠정]. 플레이어 유닛이 그 칸에 들어서면 발동한다.
    ///   발동: 발동 표시 → 발견 기록 → 그 유닛의 이동 예산 0 → 행동 중단. 효과(상태이상 등)는 아직 없다.
    ///   발동한 덫은 남지만 다시 작동하지 않는다. 발견된 덫 칸은 지나가고 멈출 수 있다.
    /// TODO(설계서 12.3): 오브젝트 피해·파괴의 반응 지점은 반응 지점 목록이 정해지면 넣는다.
    /// </summary>
    public static class MapObjectState
    {
        /// <summary>이 HP 가 파괴인지. 파괴 판정 규칙은 이 함수 하나에만 있다 (D5).</summary>
        public static bool IsBroken(Fixed hp) => hp <= Fixed.Zero;

        /// <summary>공격 대상으로 고를 수 있는 오브젝트인지: 숨겨지지 않았고(6.2), 파괴되지 않았고, HP 가 있는 것.</summary>
        public static bool IsAttackable(MapObjectRecord mapObject) =>
            !mapObject.IsHidden && !mapObject.IsDestroyed && mapObject.MaxHp > Fixed.Zero;

        /// <summary>덫인지. 지금은 숨김 요소가 곧 덫이다 [잠정] (6.2).</summary>
        public static bool IsTrap(MapObjectRecord mapObject) => mapObject.IsHidden;

        // ---------------- 문 1 ----------------

        /// <summary>
        /// 유닛이 칸에 들어섰을 때의 오브젝트 처리 (8.3 '책임 있는 규칙'). 칸 진입 반응 지점보다 먼저 부른다.
        /// 발동하지 않은 덫이 있고 들어선 유닛이 플레이어 유닛이면 발동한다. 발동했으면 true (행동은 중단 표시됨).
        /// 관측 장부에 없는 덫(미발견)은 예상 계산에서 발동하지 않는다 — 장부에 없으므로 (5.2).
        /// </summary>
        public static bool OnUnitEntered(RuleContext ctx, UnitId unit, GridCoord coord)
        {
            if (!ctx.State.Units.TryGet(unit, out var mover) || mover.Team != Team.Player) return false;

            foreach (var id in ctx.State.Grid.MapObjectsAt(coord))
            {
                if (!ctx.State.MapObjects.TryGet(id, out var trap) || !IsTrap(trap) || trap.IsTriggered) continue;

                ctx.Emit(new MapObjectTriggeredChanged(id, false, true));
                if (!ctx.State.Discovery.IsDiscovered(id)) ctx.Emit(new MapObjectDiscovered(id));
                ResourceSystem.ZeroMoveBudget(ctx, unit);
                ctx.Interrupt($"{mover} 가 {coord} 의 덫에 걸렸습니다");
                return true;
            }

            return false;
        }

        /// <summary>최종 피해량을 적용한다. HP 보다 큰 피해는 남은 HP 만큼만 적는다. 실제로 적용된 피해량을 돌려준다.</summary>
        public static Fixed ApplyDamage(RuleContext ctx, MapObjectId target, Fixed amount, DamageInfo info)
        {
            if (amount <= Fixed.Zero) return Fixed.Zero;
            if (!ctx.State.MapObjects.TryGet(target, out var mapObject) || mapObject.IsDestroyed) return Fixed.Zero;

            var applied = Fixed.Min(amount, mapObject.Hp);
            ctx.Emit(new MapObjectHpChanged(target, -applied));

            if (IsBroken(mapObject.Hp)) Destroy(ctx, target);
            return applied;
        }

        /// <summary>파괴 확정 → 점유 해제.</summary>
        internal static void Destroy(RuleContext ctx, MapObjectId target)
        {
            ctx.Emit(new MapObjectDestroyedChanged(target, false, true));
            GridSystem.RemoveMapObject(ctx, target);
        }

        // ---------------- 문 2 ----------------

        internal static bool WriteHp(BattleState state, MapObjectHpChanged change, out string mismatch)
        {
            if (!state.MapObjects.TryGet(change.MapObject, out var mapObject))
            {
                mismatch = "오브젝트가 장부에 없습니다";
                return false;
            }

            mapObject.Hp += change.Delta;
            mismatch = null;
            return true;
        }

        internal static bool WriteTriggered(BattleState state, MapObjectTriggeredChanged change, out string mismatch)
        {
            if (!state.MapObjects.TryGet(change.MapObject, out var mapObject))
            {
                mismatch = "오브젝트가 장부에 없습니다";
                return false;
            }

            if (mapObject.IsTriggered != change.Before)
            {
                mismatch = $"이전 값 불일치 (장부 {mapObject.IsTriggered}, 기록 {change.Before})";
                return false;
            }

            mapObject.IsTriggered = change.After;
            mismatch = null;
            return true;
        }

        /// <summary>발견 기록의 소유 로직도 여기다 (6.2 '발견을 확정한 규칙'). 이미 발견된 것이면 그대로 둔다.</summary>
        internal static bool WriteDiscovered(BattleState state, MapObjectDiscovered change, out string mismatch)
        {
            state.Discovery.Add(change.MapObject);
            mismatch = null;
            return true;
        }

        internal static bool WriteDestroyed(BattleState state, MapObjectDestroyedChanged change, out string mismatch)
        {
            if (!state.MapObjects.TryGet(change.MapObject, out var mapObject))
            {
                mismatch = "오브젝트가 장부에 없습니다";
                return false;
            }

            if (mapObject.IsDestroyed != change.Before)
            {
                mismatch = $"이전 값 불일치 (장부 {mapObject.IsDestroyed}, 기록 {change.Before})";
                return false;
            }

            mapObject.IsDestroyed = change.After;
            mismatch = null;
            return true;
        }
    }
}
