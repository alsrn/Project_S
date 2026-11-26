using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 맵 오브젝트 기록의 소유 로직 (설계서 11.1). 패턴은 UnitState 와 같다.
    /// 문 1 (규칙 경유): ApplyDamage → HP 0 이면 Destroy → 점유 해제 (GridSystem). 원인 행동은 파급 효과를 직접 알 필요가 없다.
    /// 문 2 (결과 반영): Write* — 변화를 적기만 한다.
    /// 임시값 (CLAUDE.md 「v3 반영 전 변경」): 벽 방어력은 0, 피해 계산식은 카드 피해와 같다. 벽은 모든 유닛의 이동을 막고,
    /// 파괴되면 칸이 비어 지나가고 멈출 수 있다.
    /// TODO(설계서 12.3): 오브젝트 피해·파괴의 반응 지점은 반응 지점 목록이 정해지면 넣는다.
    /// </summary>
    public static class MapObjectState
    {
        /// <summary>이 HP 가 파괴인지. 파괴 판정 규칙은 이 함수 하나에만 있다 (D5).</summary>
        public static bool IsBroken(Fixed hp) => hp <= Fixed.Zero;

        /// <summary>공격 대상으로 고를 수 있는 오브젝트인지: 숨겨지지 않았고(6.2), 파괴되지 않았고, HP 가 있는 것.</summary>
        public static bool IsAttackable(MapObjectRecord mapObject) =>
            !mapObject.IsHidden && !mapObject.IsDestroyed && mapObject.MaxHp > Fixed.Zero;

        // ---------------- 문 1 ----------------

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
