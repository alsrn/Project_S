using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// 아트 원본(저장소 밖 E:\UnityProjects\ArtSources)을 프로젝트 안 Assets/Art 로 정리해 가져온다.
    ///
    /// 폴더 구조:
    ///   Art/Characters/{이름}/{이름}_Board.png (전장 말), {이름}_Portrait.png (스탠딩)
    ///   Art/Enemies/{Mob1,Mob2}/{Mob}_Front|Back|Left|Right.png
    ///   Art/Tiles/Tile_{Grass,Dirt,Stone,Steel}.png
    ///   Art/UI/{Title,Story,StageSelect,StageSelect/CardPreset,Result,Battle}/원본 파일 이름
    ///   Art/_Unsorted/… — 규칙에 없는 새 파일 (원본 경로 그대로). 옮길 곳을 정하면 아래 표에 더한다.
    /// PSD 작업 파일은 가져오지 않는다 (원본 폴더에만 둔다).
    ///
    /// 다시 실행하면 내용이 바뀐 파일만 덮어쓴다 — .meta(가져오기 설정)는 그대로 남는다.
    /// 가져오기 설정 기본값은 ArtImportRules 가 처음 한 번만 정한다. 그 뒤 인스펙터에서 바꾼 값은 유지된다.
    /// </summary>
    public static class ArtPipeline
    {
        public const string ArtRoot = "Assets/Art";

        private static readonly Dictionary<string, string> Files = new Dictionary<string, string>
        {
            ["01_clare/클레어.png"] = "Characters/Clare/Clare_Board.png",
            ["clare_standing.png"] = "Characters/Clare/Clare_Portrait.png",
            ["02_lian/리안.png"] = "Characters/Lian/Lian_Board.png",
            ["lian_standing.png"] = "Characters/Lian/Lian_Portrait.png",
            ["03_kiristel_Ader/에더.png"] = "Characters/Ader/Ader_Board.png",
            ["Ader_Kriste_standing.png"] = "Characters/Ader/Ader_Portrait.png",
            ["03_Nika/니카.png"] = "Characters/Nika/Nika_Board.png",
            ["04_Kaiti/케이티.png"] = "Characters/Katie/Katie_Board.png",
            ["Katie_standing_art.png"] = "Characters/Katie/Katie_Portrait.png",
            ["05_kano/카노.png"] = "Characters/Kano/Kano_Board.png",
            ["98_mob1/mob1_front.png"] = "Enemies/Mob1/Mob1_Front.png",
            ["98_mob1/mob1_back.png"] = "Enemies/Mob1/Mob1_Back.png",
            ["98_mob1/mob1_left.png"] = "Enemies/Mob1/Mob1_Left.png",
            ["98_mob1/mob1_right.png"] = "Enemies/Mob1/Mob1_Right.png",
            ["99_mob2/mob2_front.png"] = "Enemies/Mob2/Mob2_Front.png",
            ["99_mob2/mob2_back.png"] = "Enemies/Mob2/Mob2_Back.png",
            ["99_mob2/mob2_left.png"] = "Enemies/Mob2/Mob2_Left.png",
            ["99_mob2/mob2_right.png"] = "Enemies/Mob2/Mob2_Right.png",
            ["tile_grass.png"] = "Tiles/Tile_Grass.png",
            ["tile_dirt.png"] = "Tiles/Tile_Dirt.png",
            ["tile_stone.png"] = "Tiles/Tile_Stone.png",
            ["tile_steel.png"] = "Tiles/Tile_Steel.png",
        };

        /// <summary>폴더 단위 규칙 (앞에서부터 처음 맞는 것). 파일 이름은 원본 그대로.</summary>
        private static readonly (string from, string to)[] Folders =
        {
            ("1 title/", "UI/Title/"),
            ("2 story/", "UI/Story/"),
            ("3 stage select/1 card preset/", "UI/StageSelect/CardPreset/"),
            ("3 stage select/", "UI/StageSelect/"),
            ("4 battle victory/", "UI/Result/"),
            ("5 battle/", "UI/Battle/"),
        };

        public static string SourceRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "ArtSources"));

        [MenuItem("Project S/아트/원본 가져오기 (ArtSources → Assets/Art)")]
        private static void ImportMenu()
        {
            var (copied, unsorted) = Import();
            EditorUtility.DisplayDialog("아트 가져오기",
                $"새로 가져오거나 바뀐 파일 {copied}개.\n규칙에 없어 _Unsorted 로 간 파일 {unsorted}개." +
                "\n\n이어서 Project S > 아트 > 데이터에 아트 연결 을 실행하면 빈 칸에 그림이 들어갑니다.", "확인");
        }

        /// <summary>배치 모드용: Unity.exe -batchmode -quit -executeMethod ProjectS.Presentation.Editor.ArtPipeline.ImportAndLinkBatch</summary>
        public static void ImportAndLinkBatch()
        {
            Import();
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

            int copied = 0, unsorted = 0;
            foreach (var file in Directory.GetFiles(root, "*.png", SearchOption.AllDirectories))
            {
                string rel = file.Substring(root.Length + 1).Replace('\\', '/');
                string dest = Destination(rel, out bool sorted);
                if (!sorted) unsorted++;
                string full = Path.Combine(Path.GetDirectoryName(Application.dataPath), dest);
                if (File.Exists(full) && SameContent(file, full)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.Copy(file, full, true);
                copied++;
            }

            AssetDatabase.Refresh();
            Debug.Log($"[아트] 가져오기 끝: 복사 {copied}, 미분류 {unsorted} ({root} → {ArtRoot})");
            return (copied, unsorted);
        }

        private static string Destination(string rel, out bool sorted)
        {
            sorted = true;
            if (Files.TryGetValue(rel, out var mapped)) return $"{ArtRoot}/{mapped}";
            foreach (var (from, to) in Folders)
                if (rel.StartsWith(from))
                    return $"{ArtRoot}/{to}{rel.Substring(from.Length)}";
            sorted = false;
            return $"{ArtRoot}/_Unsorted/{rel}";
        }

        private static bool SameContent(string a, string b)
        {
            var fa = new FileInfo(a);
            var fb = new FileInfo(b);
            return fa.Length == fb.Length && File.ReadAllBytes(a).SequenceEqual(File.ReadAllBytes(b));
        }
    }

    /// <summary>
    /// Assets/Art 의 그림 가져오기 기본값. 처음 가져올 때만 정한다 (그 뒤에는 인스펙터 값이 우선).
    /// - 모두 Sprite(단일), 밉맵 없음, 알파 = 투명.
    /// - Tiles: 한 장 = 한 칸이 되도록 PPU = 그림 너비 (1타일 = 1유닛, 1.1).
    /// - Characters/*_Portrait: 큰 스탠딩 일러스트라 최대 크기 2048.
    /// - 전장 말(Board·Enemies)은 화면 쪽에서 칸에 맞춰 크기를 정하므로 PPU 는 상관없다 (PPU [미정], 14.3.2).
    /// UI 9-슬라이스 테두리는 Sprite Editor 에서 정한다 — 테두리가 있으면 화면이 늘려 쓴다.
    /// </summary>
    public sealed class ArtImportRules : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ArtPipeline.ArtRoot + "/")) return;
            var importer = (TextureImporter)assetImporter;
            if (!importer.importSettingsMissing) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.maxTextureSize = 2048;

            if (assetPath.Contains("/Tiles/"))
            {
                importer.GetSourceTextureWidthAndHeight(out int width, out _);
                importer.spritePixelsPerUnit = Mathf.Max(1, width);
                importer.wrapMode = TextureWrapMode.Clamp;
            }
            else if (assetPath.Contains("/UI/"))
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
            }
        }
    }
}
