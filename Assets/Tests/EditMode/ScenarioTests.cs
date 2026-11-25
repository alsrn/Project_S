using NUnit.Framework;

namespace ProjectS.Core.Tests
{
    /// <summary>
    /// 설계서 13장 핵심 동작 시나리오 A~G. 기능이 붙는 대로 Ignore 를 풀고 채운다.
    /// 각 사례는 디버그 패널(CoreDebugPanel)에도 버튼으로 추가한다.
    /// </summary>
    public sealed class ScenarioTests
    {
        [Test, Ignore("벽 오브젝트 피해·파괴(MapObjectState)와 이동 행동이 필요 — 이동 반경 조건 미정")]
        public void A_AttackWall_ThenMoveBeyond() { }

        [Test, Ignore("이동 행동, 덫, 관측 장부의 숨김 요소 제거, 발견 기록이 필요")]
        public void B_TrapTriggersDuringMove() { }

        [Test, Ignore("치명타(확률 추가 피해) 효과가 필요")]
        public void C_UnexpectedCritical() { }

        [Test, Ignore("이동 행동이 필요")]
        public void D_CardAfterProjectedMove() { }

        [Test, Ignore("이동 행동과 덫이 필요 (입력 승인 정책·예약 유지는 PipelineTests 에서 부분 확인)")]
        public void E_InputDuringPlayback() { }

        [Test, Ignore("적 이동 재생 묶음(7.3)이 필요")]
        public void F_EnemyMoveBatch() { }

        [Test, Ignore("관측 장부의 미발견 패시브 제거가 필요 (반응 연쇄 미리보기는 ReactionAndStatTests 에서 부분 확인)")]
        public void G_PassiveChainAndPreview() { }
    }
}
