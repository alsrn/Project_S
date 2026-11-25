using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 자원 기록의 소유 로직 (설계서 9장).
    /// 예약 절차: Reserve / Release — 원본에 바로 적용하는 단순 절차. 반응 지점을 호출하지 않는다.
    /// 문 1: ConsumeReserved — 실행되어 예약분 소모가 확정될 때.
    /// 문 2: WriteChange — 변화량을 더한다. 재생 중에 새 예약이 들어와도 결과가 맞는 이유다.
    /// </summary>
    public static class ResourceSystem
    {
        public static int Available(BattleState state, ResourceKey key) => state.Resources.Get(key).Available;

        // ---------------- 예약 절차 (원본) ----------------

        /// <summary>쓸 수 있는 양이 모자라면 아무것도 바꾸지 않고 false.</summary>
        internal static bool Reserve(BattleState original, ResourceKey key, int amount)
        {
            if (amount < 0) return false;
            if (amount == 0) return true;
            if (!original.Resources.Has(key)) return false;

            var current = original.Resources.Get(key);
            if (current.Available < amount) return false;

            original.Resources.Set(key, new ResourceAmount(current.Current, current.Reserved + amount));
            return true;
        }

        internal static void Release(BattleState original, ResourceKey key, int amount)
        {
            if (amount <= 0 || !original.Resources.Has(key)) return;
            var current = original.Resources.Get(key);
            int released = amount <= current.Reserved ? amount : current.Reserved;
            original.Resources.Set(key, new ResourceAmount(current.Current, current.Reserved - released));
        }

        // ---------------- 문 1 ----------------

        /// <summary>예약해 둔 비용을 소모로 확정한다: 현재 −n, 예약 −n.</summary>
        public static void ConsumeReserved(RuleContext ctx, ResourceKey key, int amount)
        {
            if (amount <= 0) return;
            ctx.Emit(new ResourceChanged(key, -amount, -amount));
        }

        // ---------------- 문 2 ----------------

        internal static bool WriteChange(BattleState state, ResourceChanged change, out string mismatch)
        {
            if (!state.Resources.Has(change.Key))
            {
                mismatch = "자원 칸이 장부에 없습니다";
                return false;
            }

            var current = state.Resources.Get(change.Key);
            var next = new ResourceAmount(current.Current + change.CurrentDelta, current.Reserved + change.ReservedDelta);
            if (next.Current < 0 || next.Reserved < 0)
            {
                mismatch = $"음수가 됩니다 ({current} → {next})";
                return false;
            }

            state.Resources.Set(change.Key, next);
            mismatch = null;
            return true;
        }
    }
}
