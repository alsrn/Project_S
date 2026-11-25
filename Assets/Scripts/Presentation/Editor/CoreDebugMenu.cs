using ProjectS.Presentation.Debugging;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>열려 있는 씬에 디버그 패널 오브젝트를 만든다. 씬 저장은 사용자가 한다.</summary>
    internal static class CoreDebugMenu
    {
        [MenuItem("Project S/Core/디버그 패널을 현재 씬에 추가")]
        private static void AddDebugPanel()
        {
            var go = new GameObject("CoreDebugPanel");
            go.AddComponent<CoreDebugPanel>();
            Undo.RegisterCreatedObjectUndo(go, "Add Core Debug Panel");
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);
        }
    }
}
