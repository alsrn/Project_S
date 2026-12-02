using ProjectS.Presentation.Battle;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Flow;
using ProjectS.Presentation.Ui;
using UnityEngine;

namespace ProjectS.Presentation
{
    /// <summary>
    /// 게임의 조립 지점 (CLAUDE.md 절대 규칙 12: 의존성은 여기서 만들어 넘긴다. 전역 탐색·싱글턴 없음).
    /// 씬에 하나 둔다 — 메뉴 Project S > 게임 씬 만들기 가 만들어 준다.
    /// 진행 단계는 StageFlowController 가 소유한다 (1.2): 타이틀 → 스테이지 선택 → 출격 대기 → 배치 → 전투 → 결산.
    /// </summary>
    public sealed class GameRoot : MonoBehaviour
    {
        [SerializeField] private GameCatalogAsset catalog;
        [SerializeField] private Camera worldCamera;

        [Tooltip("카메라 조작기 (Cinemachine 구성). 비우면 카메라를 직접 움직이는 방식으로 붙인다")]
        [SerializeField] private CameraRig cameraRig;

        [Tooltip("개발용: 메뉴를 건너뛰고 이 스테이지를 기본 편성·자동 배치로 바로 시작한다")]
        [SerializeField] private bool quickStart;

        [Tooltip("바로 시작할 스테이지 (0부터)")]
        [SerializeField, Min(0)] private int stageIndex;

        [Tooltip("전투 무작위 시드. 다시 시도할 때마다 1씩 는다")]
        [SerializeField] private int seed = 1;

        [Tooltip("디버그 패널(Queue 목록)을 처음부터 보이기 — 에디터·개발 빌드에서만. 어디서든 F2 로 켜고 끈다 (Queue 는 기저에서 돈다)")]
        [SerializeField] private bool showQueue = true;

        /// <summary>개발용 설정(바로 시작, 디버그 패널 처음부터 보이기)은 에디터와 개발 빌드에서만 듣는다. 릴리즈 빌드는 씬 값과 상관없이 끈다.</summary>
        private static bool DevSettingsAllowed => Application.isEditor || Debug.isDebugBuild;

        private StageFlowController flow;

        private void Start()
        {
            if (catalog != null && catalog.UiSkin != null) UiKit.UseFont(catalog.UiSkin.font);
            ErrorOverlay.Create();
            if (catalog == null || catalog.Stages.Count == 0)
            {
                Debug.LogError("[GameRoot] 게임 데이터 목록(GameCatalog)이 없습니다. 메뉴 Project S > 데이터 > 1스테이지 데이터 만들기 를 먼저 실행하세요.", this);
                return;
            }

            if (worldCamera == null)
            {
                Debug.LogError("[GameRoot] 카메라가 연결되지 않았습니다.", this);
                return;
            }

            var rig = cameraRig != null ? cameraRig : CameraRig.Direct(worldCamera);
            flow = new StageFlowController(catalog, rig, SaveStore.Default(), showQueue && DevSettingsAllowed, (ulong)Mathf.Max(1, seed));
            if (quickStart && DevSettingsAllowed) flow.QuickStart(stageIndex);
            else flow.ShowTitle();
        }
    }
}
