using System.Linq;
using ProjectS.Presentation.Definitions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using ProjectS.Presentation.Battle;
using Unity.Cinemachine;
using UnityEngine.Rendering.Universal;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// 게임 씬(Assets/Scenes/Game.unity)을 코드로 만든다: 카메라, 전역 2D 조명, GameRoot(데이터 목록·카메라 연결).
    /// 카메라는 Cinemachine 구성(Brain + CinemachineCamera + Impulse)을 만들어 CameraRig 로 조작한다.
    /// 만든 씬을 빌드 목록 맨 앞에 넣는다 — 빌드하면 이 씬부터 시작한다.
    /// </summary>
    internal static class GameSceneMenu
    {
        private const string ScenePath = "Assets/Scenes/Game.unity";
        private const string CatalogPath = "Assets/Data/GameCatalog.asset";

        [MenuItem("Project S/게임 씬 만들기")]
        private static void CreateGameScene()
        {
            if (AssetDatabase.LoadAssetAtPath<GameCatalogAsset>(CatalogPath) == null)
            {
                EditorUtility.DisplayDialog("게임 씬 만들기", "데이터 목록이 없습니다. 먼저 Project S > 데이터 > 1스테이지 데이터 만들기 를 실행하세요.", "확인");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("게임 씬 만들기", $"{ScenePath} 가 이미 있습니다. 새로 만들어 덮어쓸까요?", "덮어쓰기", "취소"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        /// <summary>
        /// 배치 모드용: 게임 씬에서 시험용으로 꺼낸 오브젝트(말·타일 그림)를 지운다. 사용자가 씬에 직접 만든 다른 것은 건드리지 않는다.
        /// Unity.exe -batchmode -quit -executeMethod ProjectS.Presentation.Editor.GameSceneMenu.RemoveTestObjectsBatch
        /// </summary>
        public static void RemoveTestObjectsBatch()
        {
            var names = new[] { "Lian_Board", "Clare_Board", "Ader_Board", "Tile_Dirt", "Tile_Grass", "Tile_Stone", "Tile_Steel" };
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            int removed = 0;
            foreach (var go in scene.GetRootGameObjects())
                if (names.Contains(go.name))
                {
                    Object.DestroyImmediate(go);
                    removed++;
                }

            EditorSceneManager.SaveScene(scene);
            Debug.Log($"[게임 씬] 시험용 오브젝트 {removed}개를 지웠습니다.");
        }

        /// <summary>배치 모드용: Unity.exe -batchmode -quit -executeMethod ProjectS.Presentation.Editor.GameSceneMenu.BuildBatch</summary>
        public static void BuildBatch() => Build();

        private static void Build()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<GameCatalogAsset>(CatalogPath);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 8f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.07f, 0.08f, 0.1f);
            cameraGo.transform.position = new Vector3(0, 0, -10);
            cameraGo.AddComponent<CinemachineBrain>();

            // Cinemachine 구성: CameraRig 가 Target 을 움직이고, CinemachineCamera(Position Composer)가 부드럽게 따라간다
            var rigGo = new GameObject("CameraRig");
            var rig = rigGo.AddComponent<CameraRig>();
            var impulse = rigGo.AddComponent<CinemachineImpulseSource>();
            var targetGo = new GameObject("Target");
            targetGo.transform.SetParent(rigGo.transform, false);
            var vcamGo = new GameObject("CinemachineCamera");
            vcamGo.transform.SetParent(rigGo.transform, false);
            vcamGo.transform.position = new Vector3(0, 0, -10);
            var vcam = vcamGo.AddComponent<CinemachineCamera>();
            vcam.Follow = targetGo.transform;
            var lens = vcam.Lens;
            lens.OrthographicSize = 8f;
            lens.NearClipPlane = 0.3f;
            lens.FarClipPlane = 100f;
            vcam.Lens = lens;
            var composer = vcamGo.AddComponent<CinemachinePositionComposer>();
            composer.CameraDistance = 10f;
            composer.Damping = new Vector3(0.35f, 0.35f, 0f);
            vcamGo.AddComponent<CinemachineImpulseListener>();

            var rigSo = new SerializedObject(rig);
            rigSo.FindProperty("outputCamera").objectReferenceValue = camera;
            rigSo.FindProperty("virtualCamera").objectReferenceValue = vcam;
            rigSo.FindProperty("target").objectReferenceValue = targetGo.transform;
            rigSo.FindProperty("impulse").objectReferenceValue = impulse;
            rigSo.ApplyModifiedPropertiesWithoutUndo();

            var lightGo = new GameObject("Global Light 2D");
            var light = lightGo.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;

            var rootGo = new GameObject("GameRoot");
            var root = rootGo.AddComponent<GameRoot>();
            var so = new SerializedObject(root);
            so.FindProperty("catalog").objectReferenceValue = catalog;
            so.FindProperty("worldCamera").objectReferenceValue = camera;
            so.FindProperty("cameraRig").objectReferenceValue = rig;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"[게임 씬] {ScenePath} 를 만들고 빌드 목록 맨 앞에 넣었습니다.");
        }
    }
}
