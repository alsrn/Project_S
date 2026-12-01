using System.Linq;
using ProjectS.Presentation.Definitions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// 게임 씬(Assets/Scenes/Game.unity)을 코드로 만든다: 카메라, 전역 2D 조명, GameRoot(데이터 목록·카메라 연결).
    /// 만든 씬을 빌드 목록 맨 앞에 넣는다 — 빌드하면 이 씬부터 시작한다.
    /// </summary>
    internal static class GameSceneMenu
    {
        private const string ScenePath = "Assets/Scenes/Game.unity";
        private const string CatalogPath = "Assets/Data/GameCatalog.asset";

        [MenuItem("Project S/게임 씬 만들기")]
        private static void CreateGameScene()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<GameCatalogAsset>(CatalogPath);
            if (catalog == null)
            {
                EditorUtility.DisplayDialog("게임 씬 만들기", "데이터 목록이 없습니다. 먼저 Project S > 데이터 > 1스테이지 데이터 만들기 를 실행하세요.", "확인");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("게임 씬 만들기", $"{ScenePath} 가 이미 있습니다. 새로 만들어 덮어쓸까요?", "덮어쓰기", "취소"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var cameraGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraGo.AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 8f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.07f, 0.08f, 0.1f);
            cameraGo.transform.position = new Vector3(0, 0, -10);

            var lightGo = new GameObject("Global Light 2D");
            var light = lightGo.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;

            var rootGo = new GameObject("GameRoot");
            var root = rootGo.AddComponent<GameRoot>();
            var so = new SerializedObject(root);
            so.FindProperty("catalog").objectReferenceValue = catalog;
            so.FindProperty("worldCamera").objectReferenceValue = camera;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"[게임 씬] {ScenePath} 를 만들고 빌드 목록 맨 앞에 넣었습니다.");
        }
    }
}
