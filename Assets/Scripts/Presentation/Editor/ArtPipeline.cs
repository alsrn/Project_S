using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// 아트 원본(저장소 밖 E:\UnityProjects\ArtSources)을 프로젝트 안 Assets/Art 로 정리해 가져온다.
    ///
    /// 원본 → 프로젝트:
    ///   01_도트 스프라이트/{캐릭터 폴더}/*.png      → Art/Characters/{이름}/{이름}_Board.png (전장 말)
    ///   01_도트 스프라이트/98_mob1, 99_mob2        → Art/Enemies/Mob1|Mob2/{Mob}_Front|Back|Left|Right.png
    ///   01_스탠딩 일러스트/*_standing*.png          → Art/Characters/{이름}/{이름}_Portrait.png (보스는 Art/Enemies/{이름})
    ///   01_상세파일/{화면 폴더}/…                   → Art/UI/{Title|Story|StageSelect|Result|Battle|Common}/… (파일 이름 그대로)
    ///   ani/sp/{캐릭터}/{평타|공격, 피격, 이동/출발·지속·종료}/*.png
    ///                                             → Art/Characters/{이름}/Anim/{Attack|Hit|MoveStart|MoveLoop|MoveStop}/00.png …
    ///     (프레임 이름은 숫자 순서대로 00, 01 … 로 바꾼다. '2.5', '`10' 같은 이름도 숫자로 읽는다)
    ///   규칙에 없는 새 PNG → Art/_Unsorted/(원본 경로). 옮길 곳을 정하면 아래 표에 더한다.
    /// 가져오지 않는 것: PSD 작업 파일, mp4 미리보기, effect(아티스트 확인 중), 맵 오브젝트(참고용),
    ///   01_상세파일/6 card (카드 그림은 Assets/Art/UI/Cards 에서 직접 관리).
    ///
    /// 다시 실행하면 내용이 바뀐 파일만 덮어쓴다 — .meta(가져오기 설정)는 그대로 남는다.
    /// 맥에서 온 파일 이름(한글 자모 분리, NFD)도 NFC 로 맞춰 읽는다.
    /// </summary>
    public static class ArtPipeline
    {
        public const string ArtRoot = "Assets/Art";

        private static readonly Dictionary<string, string> DotFolders = new Dictionary<string, string>
        {
            ["01_clare"] = "Clare",
            ["02_lian"] = "Lian",
            ["03_kiristel_Ader"] = "Ader",
            ["03_Nika"] = "Nika",
            ["04_Kaiti"] = "Katie",
            ["05_kano"] = "Kano",
            ["06_melidia"] = "Melidia",
        };

        private static readonly Dictionary<string, string> MobFolders = new Dictionary<string, string>
        {
            ["98_mob1"] = "Mob1",
            ["99_mob2"] = "Mob2",
        };

        /// <summary>스탠딩 일러스트 파일 이름(소문자) → 저장 위치.</summary>
        private static readonly Dictionary<string, string> Standings = new Dictionary<string, string>
        {
            ["clare_standing.png"] = "Characters/Clare/Clare_Portrait.png",
            ["lian_standing.png"] = "Characters/Lian/Lian_Portrait.png",
            ["ader_kriste_standing.png"] = "Characters/Ader/Ader_Portrait.png",
            ["nika_standing_art.png"] = "Characters/Nika/Nika_Portrait.png",
            ["katie_standing_art.png"] = "Characters/Katie/Katie_Portrait.png",
            ["kano_standing_art.png"] = "Characters/Kano/Kano_Portrait.png",
            ["melidia_standing.png"] = "Characters/Melidia/Melidia_Portrait.png",
            ["bersia_standing.png"] = "Enemies/Bersia/Bersia_Portrait.png",
            ["아릴크투스.png"] = "Enemies/Arilcrus/Arilcrus_Portrait.png",
        };

        private static readonly Dictionary<string, string> AnimCharacters = new Dictionary<string, string>
        {
            ["클레어"] = "Clare",
            ["리안"] = "Lian",
            ["에더"] = "Ader",
            ["니카"] = "Nika",
            ["케이티"] = "Katie",
            ["카노"] = "Kano",
            ["멜리디아"] = "Melidia",
        };

        private static readonly Dictionary<string, string> AnimClips = new Dictionary<string, string>
        {
            ["평타"] = "Attack",
            ["공격"] = "Attack",
            ["피격"] = "Hit",
            ["이동/출발"] = "MoveStart",
            ["이동/지속"] = "MoveLoop",
            ["이동/종료"] = "MoveStop",
            ["이동/도착"] = "MoveStop",
        };

        private static readonly (string from, string to)[] UiFolders =
        {
            ("01_상세파일/1 title/", "UI/Title/"),
            ("01_상세파일/2 story/", "UI/Story/"),
            ("01_상세파일/3 stage select/1 card preset/", "UI/StageSelect/CardPreset/"),
            ("01_상세파일/3 stage select/", "UI/StageSelect/"),
            ("01_상세파일/4 battle victory/", "UI/Result/"),
            ("01_상세파일/7 defeat/", "UI/Result/"),
            ("01_상세파일/5 battle/", "UI/Battle/"),
            ("01_상세파일/", "UI/Common/"),
        };

        private static readonly string[] Skipped =
        {
            "01_상세파일/6 card/", "01_상세파일/맵 오브젝트/", "effect/", "ani/dot_ani_",
        };

        public static string SourceRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "ArtSources"));

        [MenuItem("Project S/아트/원본 가져오기 (ArtSources → Assets/Art)")]
        private static void ImportMenu()
        {
            var (copied, unsorted) = Import();
            ArtImportRules.Normalize(false);
            EditorUtility.DisplayDialog("아트 가져오기",
                $"새로 가져오거나 바뀐 파일 {copied}개.\n규칙에 없어 _Unsorted 로 간 파일 {unsorted}개." +
                "\n\n이어서 Project S > 아트 > 데이터에 아트 연결 을 실행하면 빈 칸에 그림이 들어갑니다.", "확인");
        }

        /// <summary>배치 모드용: Unity.exe -batchmode -quit -executeMethod ProjectS.Presentation.Editor.ArtPipeline.ImportAndLinkBatch</summary>
        public static void ImportAndLinkBatch()
        {
            Import();
            ArtImportRules.Normalize(true);
            DotPivots.Apply(false);
            ArtLinker.Link(false);
        }

        public static (int copied, int unsorted) Import()
        {
            string root = SourceRoot;
            if (!Directory.Exists(root))
            {
                Debug.LogError($"[아트] 원본 폴더가 없습니다: {root}");
                return (0, 0);
            }

            var plan = new Dictionary<string, string>();
            int unsorted = 0;
            foreach (var file in Directory.GetFiles(root, "*.png", SearchOption.AllDirectories))
            {
                string rel = file.Substring(root.Length + 1).Replace('\\', '/').Normalize(NormalizationForm.FormC);
                if (Skipped.Any(s => rel.StartsWith(s))) continue;
                if (Regex.IsMatch(Path.GetFileName(rel), "Ex?a?mple", RegexOptions.IgnoreCase)) continue; // 화면 시안(…Example.png)은 참고용
                if (rel.StartsWith("ani/sp/")) continue; // 프레임 묶음은 아래에서 폴더 단위로
                string dest = Destination(rel, out bool sorted);
                if (dest == null) continue;
                if (!sorted) unsorted++;
                plan[dest] = file;
            }

            foreach (var pair in AnimationFrames(root)) plan[pair.Key] = pair.Value;

            int copied = 0;
            string project = Path.GetDirectoryName(Application.dataPath);
            foreach (var pair in plan)
            {
                string full = Path.Combine(project, pair.Key);
                if (File.Exists(full) && SameContent(pair.Value, full)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.Copy(pair.Value, full, true);
                copied++;
            }

            AssetDatabase.Refresh();
            Debug.Log($"[아트] 가져오기 끝: 복사 {copied}, 미분류 {unsorted} ({root} → {ArtRoot})");
            return (copied, unsorted);
        }

        private static string Destination(string rel, out bool sorted)
        {
            sorted = true;
            var parts = rel.Split('/');

            if (parts[0] == "01_도트 스프라이트" && parts.Length == 3)
            {
                if (DotFolders.TryGetValue(parts[1], out var name)) return $"{ArtRoot}/Characters/{name}/{name}_Board.png";
                if (MobFolders.TryGetValue(parts[1], out var mob))
                {
                    string dir = Path.GetFileNameWithoutExtension(parts[2]).Split('_').Last();
                    return $"{ArtRoot}/Enemies/{mob}/{mob}_{CultureInfo.InvariantCulture.TextInfo.ToTitleCase(dir)}.png";
                }
            }

            if (parts[0] == "01_스탠딩 일러스트" && parts.Length == 2 && Standings.TryGetValue(parts[1].ToLowerInvariant(), out var standing))
                return $"{ArtRoot}/{standing}";

            foreach (var (from, to) in UiFolders)
                if (rel.StartsWith(from))
                    return $"{ArtRoot}/{to}{rel.Substring(from.Length)}";

            sorted = false;
            return $"{ArtRoot}/_Unsorted/{rel}";
        }

        /// <summary>ani/sp/{캐릭터}/{동작} 폴더마다 프레임을 숫자 순서로 00, 01 … 로 옮긴다.</summary>
        private static Dictionary<string, string> AnimationFrames(string root)
        {
            var result = new Dictionary<string, string>();
            string sp = Path.Combine(root, "ani", "sp");
            if (!Directory.Exists(sp)) return result;

            foreach (var characterDir in Directory.GetDirectories(sp))
            {
                string character = Path.GetFileName(characterDir).Normalize(NormalizationForm.FormC);
                if (!AnimCharacters.TryGetValue(character, out var name)) continue;
                foreach (var dir in Directory.GetDirectories(characterDir, "*", SearchOption.AllDirectories))
                {
                    string clipKey = dir.Substring(characterDir.Length + 1).Replace('\\', '/').Normalize(NormalizationForm.FormC);
                    if (!AnimClips.TryGetValue(clipKey, out var clip)) continue;
                    var frames = Directory.GetFiles(dir, "*.png").OrderBy(FrameNumber).ToList();
                    for (int i = 0; i < frames.Count; i++)
                        result[$"{ArtRoot}/Characters/{name}/Anim/{clip}/{i:00}.png"] = frames[i];
                }
            }

            return result;
        }

        private static double FrameNumber(string path)
        {
            var m = Regex.Match(Path.GetFileNameWithoutExtension(path), @"\d+(\.\d+)?");
            return m.Success && double.TryParse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : double.MaxValue;
        }

        private static bool SameContent(string a, string b)
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            return fa.Length == fb.Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }
    }

    /// <summary>
    /// Assets/Art 의 그림 가져오기 설정 (CLAUDE.md: PPU 64, 1타일 = 1유닛, 도트는 Point·압축 없음).
    /// - 도트(전장 말·애니메이션 프레임·적·타일): Sprite, PPU 64, Point, 압축 없음, 밉맵 없음.
    /// - 스탠딩 일러스트(*_Portrait): Bilinear, 고품질 압축, 최대 2048.
    /// - UI: Bilinear, 압축 없음, PPU 64.
    /// 새 파일은 처음 가져올 때 이 값으로 정한다. '가져오기 설정 일괄 정리' 메뉴는 이미 있는 파일도 이 값에 맞춘다 (UI 는 건드리지 않음).
    /// UI 9-슬라이스 테두리는 Sprite Editor 에서 정한다 — 테두리가 있으면 화면이 늘려 쓴다.
    /// </summary>
    public sealed class ArtImportRules : AssetPostprocessor
    {
        public const int PixelsPerUnit = 64;

        private enum Kind
        {
            None,
            Dot,
            Portrait,
            Ui,
        }

        private static Kind Classify(string path)
        {
            if (!path.StartsWith(ArtPipeline.ArtRoot + "/") || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return Kind.None;
            if (path.Contains("_Portrait")) return Kind.Portrait;
            if (path.Contains("/UI/")) return Kind.Ui;
            if (path.Contains("/Characters/") || path.Contains("/Enemies/") || path.Contains("/Tiles/")) return Kind.Dot;
            return Kind.None;
        }

        private void OnPreprocessTexture()
        {
            var kind = Classify(assetPath);
            var importer = (TextureImporter)assetImporter;
            if (kind == Kind.None || !importer.importSettingsMissing) return;
            Apply(importer, kind);
        }

        /// <returns>값이 바뀌었는지</returns>
        private static bool Apply(TextureImporter importer, Kind kind)
        {
            var before = EditorJsonUtility.ToJson(importer);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            switch (kind)
            {
                case Kind.Dot:
                    importer.spritePixelsPerUnit = PixelsPerUnit;
                    importer.filterMode = FilterMode.Point;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    break;
                case Kind.Portrait:
                    importer.filterMode = FilterMode.Bilinear;
                    importer.textureCompression = TextureImporterCompression.CompressedHQ;
                    importer.maxTextureSize = 2048;
                    break;
                case Kind.Ui:
                    importer.spritePixelsPerUnit = PixelsPerUnit;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.textureCompression = TextureImporterCompression.Uncompressed;
                    break;
            }

            return before != EditorJsonUtility.ToJson(importer);
        }

        [MenuItem("Project S/아트/가져오기 설정 일괄 정리 (도트·스탠딩)")]
        private static void NormalizeMenu()
        {
            int changed = Normalize(true);
            EditorUtility.DisplayDialog("가져오기 설정 정리", $"설정을 바꾼 그림 {changed}개.", "확인");
        }

        /// <param name="force">true 면 이미 있는 그림도 규칙에 맞춘다 (UI 는 제외 — 화면 그림은 손으로 고친 값을 존중).</param>
        public static int Normalize(bool force)
        {
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ArtPipeline.ArtRoot }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var kind = Classify(path);
                if (kind == Kind.None || kind == Kind.Ui || !force) continue;
                if (!(AssetImporter.GetAtPath(path) is TextureImporter importer) || !Apply(importer, kind)) continue;
                importer.SaveAndReimport();
                changed++;
            }

            Debug.Log($"[아트] 가져오기 설정 정리: {changed}개 바꿈");
            return changed;
        }
    }
}
