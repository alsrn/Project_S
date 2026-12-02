using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// 릴리즈(프리릴리즈) 빌드: Windows 64비트, 개발 빌드 아님. 빌드 목록에서 켜진 씬만 넣는다.
    /// 버전·회사 이름을 Player Settings 에 적고 Builds/ProjectS_{버전}/ 에 만든다 (Builds/ 는 .gitignore 대상).
    /// 배치 모드: Unity.exe -batchmode -quit -projectPath . -executeMethod ProjectS.Presentation.Editor.ReleaseBuild.BuildBatch
    /// </summary>
    public static class ReleaseBuild
    {
        /// <summary>수정할 때마다 마지막 자리를 1씩 올린다 (CLAUDE.md 릴리즈 빌드).</summary>
        public const string Version = "0.1.4";
        public const string Company = "7등분의 오타쿠";
        public const string Product = "Project S";

        [MenuItem("Project S/빌드/프리릴리즈 빌드 (Windows)")]
        private static void BuildMenu()
        {
            var report = Build();
            EditorUtility.DisplayDialog("프리릴리즈 빌드",
                report.summary.result == BuildResult.Succeeded
                    ? $"완료: {report.summary.outputPath}\n크기 {report.summary.totalSize / (1024 * 1024)} MB"
                    : $"실패: {report.summary.result} (콘솔을 확인하세요)", "확인");
        }

        /// <summary>배치 모드용. 실패하면 종료 코드 1.</summary>
        public static void BuildBatch()
        {
            var report = Build();
            if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        public static BuildReport Build()
        {
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.companyName = Company;
            PlayerSettings.productName = Product;

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            string dir = Path.Combine("Builds", $"ProjectS_{Version}");
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Path.Combine(dir, "ProjectS.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };

            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[빌드] {s.result} — 씬 {string.Join(", ", scenes)} → {s.outputPath}, {s.totalSize / (1024 * 1024)} MB, " +
                      $"경고 {s.totalWarnings}, 에러 {s.totalErrors}, {s.totalTime.TotalSeconds:0}초");
            return report;
        }
    }
}
