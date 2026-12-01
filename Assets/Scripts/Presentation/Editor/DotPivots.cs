using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// 도트 말 그림의 피벗을 '두 발목 사이'에 맞춘다 — 말의 위치(칸 가운데)에 발이 놓여 '이 칸에 서 있다'가 보이게.
    /// 발목 자리는 그림에서 추정한다: 가장 아래 불투명 줄(발바닥)에서 그림 높이의 약 8% 위(y).
    /// x 는 그 띠에서 '절반 이상 차 있는 세로줄'(발·다리 — 비스듬한 무기 끝은 빠진다)로 잰다:
    /// 캐릭터는 그 줄들의 중앙값(두 발 사이), 적(다리를 넓게 벌린 기계)은 그 줄들의 양 끝 가운데.
    /// 배치 모드: -executeMethod ProjectS.Presentation.Editor.DotPivots.ApplyAllBatch
    /// 애니메이션 프레임은 같은 캐릭터의 말 그림(_Board)에서 잰 픽셀 피벗을 그대로 쓴다 — 프레임마다 재면 동작 중 발이 미끄러진다.
    /// 추정이 어긋난 그림은 Sprite Editor 에서 피벗을 직접 옮기면 된다. 기본 실행은 피벗이 아직 가운데(기본값)인 그림만 바꾼다.
    /// </summary>
    public static class DotPivots
    {
        private const float AnkleHeight = 0.08f;
        private const byte SolidAlpha = 32;

        [MenuItem("Project S/아트/도트 피벗을 발목에 맞추기 (기본 피벗만)")]
        private static void ApplyMenu() => Report(Apply(false));

        [MenuItem("Project S/아트/도트 피벗을 발목에 맞추기 (모두 다시)")]
        private static void ApplyAllMenu()
        {
            if (EditorUtility.DisplayDialog("도트 피벗", "Sprite Editor 에서 직접 옮긴 피벗도 다시 계산합니다.", "다시 계산", "취소"))
                Report(Apply(true));
        }

        public static void ApplyAllBatch() => Apply(true);

        private static void Report(int changed) =>
            EditorUtility.DisplayDialog("도트 피벗", $"피벗을 바꾼 그림 {changed}개.", "확인");

        /// <param name="force">true 면 이미 직접 정한(Custom) 피벗도 다시 잰다.</param>
        public static int Apply(bool force)
        {
            int changed = 0;
            string root = ArtPipeline.ArtRoot;

            foreach (string dir in Directory.GetDirectories($"{root}/Characters"))
            {
                string name = Path.GetFileName(dir);
                string board = $"{dir}/{name}_Board.png".Replace('\\', '/');
                if (!File.Exists(board) || !TryMeasure(board, false, out var size, out var pixel)) continue;
                changed += SetPivot(board, size, pixel, force);

                string anim = $"{dir}/Anim".Replace('\\', '/');
                if (!Directory.Exists(anim)) continue;
                foreach (string frame in Directory.GetFiles(anim, "*.png", SearchOption.AllDirectories))
                {
                    string path = frame.Replace('\\', '/');
                    if (!TryReadSize(path, out var frameSize)) continue;
                    // 캔버스 크기가 말 그림과 같으면 같은 픽셀 피벗, 다르면 그 프레임에서 잰다
                    if (frameSize == size) changed += SetPivot(path, frameSize, pixel, force);
                    else if (TryMeasure(path, false, out frameSize, out var own)) changed += SetPivot(path, frameSize, own, force);
                }
            }

            foreach (string file in Directory.GetFiles($"{root}/Enemies", "*.png", SearchOption.AllDirectories))
            {
                string path = file.Replace('\\', '/');
                if (path.Contains("_Portrait")) continue;
                if (TryMeasure(path, true, out var size, out var pixel)) changed += SetPivot(path, size, pixel, force);
            }

            Debug.Log($"[아트] 도트 피벗: {changed}개 바꿈");
            return changed;
        }

        /// <summary>발목 사이 자리를 픽셀 좌표(왼쪽 아래 원점)로 잰다.</summary>
        /// <param name="spread">true 면 다리 폭의 가운데(적), false 면 발 줄의 중앙값(캐릭터)</param>
        private static bool TryMeasure(string path, bool spread, out Vector2Int size, out Vector2 pixel)
        {
            size = default;
            pixel = default;
            var tex = new Texture2D(2, 2);
            try
            {
                if (!tex.LoadImage(File.ReadAllBytes(path))) return false;
                size = new Vector2Int(tex.width, tex.height);
                var px = tex.GetPixels32();
                int w = tex.width, h = tex.height;

                bool Solid(int x, int y) => px[y * w + x].a > SolidAlpha;
                int Count(int y)
                {
                    int n = 0;
                    for (int x = 0; x < w; x++)
                        if (Solid(x, y)) n++;
                    return n;
                }

                int top = -1, sole = -1;
                for (int y = h - 1; y >= 0 && top < 0; y--)
                    if (Count(y) > 0) top = y;
                for (int y = 0; y < h && sole < 0; y++)
                    if (Count(y) >= 3) sole = y; // 한두 픽셀짜리 무기 끝·그림자는 발바닥으로 보지 않는다
                if (top < 0 || sole < 0) return false;

                int band = Mathf.Max(3, Mathf.RoundToInt((top - sole + 1) * AnkleHeight));
                int last = Mathf.Min(h - 1, sole + band - 1);
                var columns = new List<int>();
                for (int x = 0; x < w; x++)
                {
                    int filled = 0;
                    for (int y = sole; y <= last; y++)
                        if (Solid(x, y)) filled++;
                    if (filled * 2 >= band) columns.Add(x);
                }

                if (columns.Count == 0)
                    for (int x = 0; x < w; x++)
                        if (Solid(x, sole)) columns.Add(x);
                float cx = spread ? (columns.First() + columns.Last() + 1) / 2f : columns[columns.Count / 2] + 0.5f;
                pixel = new Vector2(cx, sole + band);
                return true;
            }
            finally
            {
                Object.DestroyImmediate(tex);
            }
        }

        private static bool TryReadSize(string path, out Vector2Int size)
        {
            size = default;
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return false;
            importer.GetSourceTextureWidthAndHeight(out int w, out int h);
            size = new Vector2Int(w, h);
            return true;
        }

        private static int SetPivot(string path, Vector2Int size, Vector2 pixel, bool force)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return 0;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (!force && settings.spriteAlignment != (int)SpriteAlignment.Center) return 0;

            var pivot = new Vector2(pixel.x / size.x, pixel.y / size.y);
            if (settings.spriteAlignment == (int)SpriteAlignment.Custom && Vector2.Distance(settings.spritePivot, pivot) < 0.0001f) return 0;
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            importer.SetTextureSettings(settings);
            importer.SaveAndReimport();
            return 1;
        }
    }
}
