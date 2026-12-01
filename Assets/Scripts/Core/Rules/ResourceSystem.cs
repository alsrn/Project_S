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

        /// <summary>
        /// 한 턴의 이동 예산 (설계서 8.2, CLAUDE.md 「v3 반영 전 변경」): 캐릭터 정의의 이동 칸 수 → 수치 계산 단계(12.4) → 정수화(하한 0).
        /// 이동 예산 계산식은 이 함수 하나에만 있다. 전투 초기화와 턴 시작 처리(7.2, 부록 A-9)가 같이 쓴다.
        /// </summary>
        public static int TurnMoveBudget(BattleState state, Passives.PassiveCatalog passives, NumberRules numbers, Team actingTeam,
            UnitId unit)
        {
            if (!state.Units.TryGet(unit, out var u)) return 0;
            var final = Passives.StatCalculator.Calculate(state, passives, actingTeam,
                new Passives.StatQuery(Passives.StatKind.MoveBudget, unit, UnitId.None), Fixed.FromInt(u.BaseStats.MoveBudget));
            return numbers.ToInteger(final);
        }

        /// <summary>턴당 이동 횟수 [확정] 1 (8.2). 패시브로 늘어나는 규칙이 생기면 여기서 계산한다.</summary>
        public const int TurnMoveCount = 1;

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

        /// <summary>
        /// 덫 발동: 그 순간 이동 예산을 0 으로 (8.2 [확정]). 사용 가능량을 0 으로 만든다 — 다른 예약분(있다면)은 그대로 둔다.
        /// 같은 Actor 의 후속 행동은 이동 중단 규칙(10.2)으로 취소되며 예약이 풀린다.
        /// </summary>
        public static void ZeroMoveBudget(RuleContext ctx, UnitId unit)
        {
            var key = ResourceKey.ForUnit(ResourceKind.MoveBudget, unit);
            if (!ctx.State.Resources.Has(key)) return;
            int available = ctx.State.Resources.Get(key).Available;
            if (available > 0) ctx.Emit(new ResourceChanged(key, -available, 0));
        }

        /// <summary>
        /// 자원 회복 (SP 회복·이동 예산 추가 등). cap 이 있으면 현재량이 cap 을 넘지 않게 한다. 실제로 늘어난 양을 돌려준다.
        /// 음수 비용 대신 쓰는 '자원 회복' 효과의 절차다 (CLAUDE.md 「v3 반영 전 변경」).
        /// </summary>
        public static int Gain(RuleContext ctx, ResourceKey key, int amount, int? cap = null)
        {
            if (amount <= 0 || !ctx.State.Resources.Has(key)) return 0;
            int current = ctx.State.Resources.Get(key).Current;
            int gained = cap.HasValue ? System.Math.Min(amount, System.Math.Max(0, cap.Value - current)) : amount;
            if (gained > 0) ctx.Emit(new ResourceChanged(key, gained, 0));
            return gained;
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
