namespace ProjectS.Core.Rules
{
    /// <summary>
    /// 맵 오브젝트 기록의 소유 로직. 자리만 잡아 두었다.
    /// 패턴은 UnitState / GridSystem / ResourceSystem 과 같다: 문 1 함수는 RuleContext 를 받아 ctx.Emit(변화) 후
    /// 후속 규칙·반응 지점을 이어 부르고, 문 2 함수는 internal Write*(BattleState, 변화, out mismatch) 로 적기만 한다.
    /// TODO(설계서 11.1, 13.1): 벽 피해 → HP 0 → 파괴 → 점유 해제 연쇄. 사례 A 에서 필요하다.
    /// </summary>
    public static class MapObjectState
    {
    }
}
