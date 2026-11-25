using ProjectS.Core.State;

namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 문 2: 결과 반영 (설계서 2.3). 이미 계산된 결과 묶음을 원본 장부에 순서대로 적는다.
    /// 규칙을 다시 돌리지 않는다 — HP 가 0 이 되는 변화를 적어도 사망 처리는 일어나지 않는다.
    /// (사망·점유 해제는 사본 계산에서 이미 별도 변화로 기록되어 있다.)
    /// 검증은 정합성 확인뿐이다. 정상 흐름에서는 불일치가 생기지 않으므로 불일치는 버그로 로그를 남기고
    /// 그 변화만 건너뛴다 [구현 재량].
    /// </summary>
    internal static class ResultApplier
    {
        /// <returns>정합성 불일치로 건너뛴 변화 수</returns>
        public static int Apply(BattleState original, ResultBundle bundle, IBattleLog log)
        {
            int mismatches = 0;
            foreach (var change in bundle.Changes)
            {
                if (change.Write(original, out var mismatch)) continue;
                mismatches++;
                log.Error($"[문 2 정합성 불일치] {change}: {mismatch}");
            }

            return mismatches;
        }
    }
}
