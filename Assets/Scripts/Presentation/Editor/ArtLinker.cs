using System.IO;
using ProjectS.Presentation.Definitions;
using UnityEditor;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// Assets/Art 의 그림을 데이터 에셋의 그림 칸에 연결한다. 기본은 '빈 칸만' — 인스펙터에서 직접 고른 그림은 건드리지 않는다.
    /// 연결 규칙은 아래 표 하나에 모여 있다. 새 캐릭터·적·화면 그림이 생기면 여기에 줄을 더한다.
    /// [확인 필요] 랩터 = Mob1 (검은 개체)로 연결했다. 기획과 다르면 Raptor 에셋의 그림 칸만 바꾸면 된다.
    /// </summary>
    public static class ArtLinker
    {
        private const string Art = ArtPipeline.ArtRoot;
        private const string Data = "Assets/Data";

        [MenuItem("Project S/아트/데이터에 아트 연결 (빈 칸만)")]
        private static void LinkEmpty() => Link(false);

        [MenuItem("Project S/아트/데이터에 아트 연결 (모두 다시)")]
        private static void LinkAll()
        {
            if (EditorUtility.DisplayDialog("아트 다시 연결", "데이터 에셋의 그림 칸을 기본 규칙대로 모두 다시 채웁니다. 직접 고른 그림이 바뀝니다.", "다시 연결", "취소"))
                Link(true);
        }

        public static void Link(bool overwrite)
        {
            int changed = 0;

            changed += Unit("Clare", "Characters/Clare/Clare", overwrite);
            changed += Unit("Lian", "Characters/Lian/Lian", overwrite);
            changed += Unit("Ader", "Characters/Ader/Ader", overwrite);
            changed += Enemy("Raptor", "Enemies/Mob1/Mob1", overwrite);

            var stage = AssetDatabase.LoadAssetAtPath<StageDefinitionAsset>($"{Data}/Stages/Stage1.asset");
            if (stage != null) changed += Set(stage, "groundTile", $"{Art}/Tiles/Tile_Grass.png", overwrite);

            var skin = AssetDatabase.LoadAssetAtPath<UiSkinAsset>($"{Data}/UiSkin.asset");
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<UiSkinAsset>();
                AssetDatabase.CreateAsset(skin, $"{Data}/UiSkin.asset");
            }

            changed += Set(skin, "battleStagePanel", $"{Art}/UI/Battle/left_up.png", overwrite);
            changed += Set(skin, "battleTurnPanel", $"{Art}/UI/Battle/turn.png", overwrite);
            changed += Set(skin, "battleUnitPanel", $"{Art}/UI/Battle/chr_info.png", overwrite);
            changed += Set(skin, "battleEndTurnButton", $"{Art}/UI/Battle/turn_end.png", overwrite);
            changed += Set(skin, "stageSelectTitle", $"{Art}/UI/StageSelect/STAGE SELECT.png", overwrite);
            changed += Set(skin, "stageButton", $"{Art}/UI/StageSelect/stage_normal.png", overwrite);
            changed += Set(skin, "stageButtonSelected", $"{Art}/UI/StageSelect/stage_select.png", overwrite);
            changed += Set(skin, "battleStartButton", $"{Art}/UI/StageSelect/battle_start.png", overwrite);
            changed += Set(skin, "confirmButton", $"{Art}/UI/StageSelect/CardPreset/confirm.png", overwrite);
            changed += Set(skin, "victoryTitle", $"{Art}/UI/Result/victory.png", overwrite);
            changed += Set(skin, "homeButton", $"{Art}/UI/Result/go_home.png", overwrite);
            changed += Set(skin, "nextBattleButton", $"{Art}/UI/Result/next_battle.png", overwrite);

            var catalog = AssetDatabase.LoadAssetAtPath<GameCatalogAsset>($"{Data}/GameCatalog.asset");
            if (catalog != null)
            {
                var so = new SerializedObject(catalog);
                var p = so.FindProperty("uiSkin");
                if (overwrite || p.objectReferenceValue == null)
                {
                    p.objectReferenceValue = skin;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(catalog);
                    changed++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[아트 연결] 칸 {changed}개를 채웠습니다 ({(overwrite ? "모두 다시" : "빈 칸만")}).");
        }

        private static int Unit(string asset, string prefix, bool overwrite)
        {
            var unit = AssetDatabase.LoadAssetAtPath<UnitDefinitionAsset>($"{Data}/Units/{asset}.asset");
            if (unit == null) return 0;
            return Set(unit, "boardSprite", $"{Art}/{prefix}_Board.png", overwrite) +
                   Set(unit, "portrait", $"{Art}/{prefix}_Portrait.png", overwrite);
        }

        private static int Enemy(string asset, string prefix, bool overwrite)
        {
            var unit = AssetDatabase.LoadAssetAtPath<UnitDefinitionAsset>($"{Data}/Units/{asset}.asset");
            if (unit == null) return 0;
            return Set(unit, "boardSprite", $"{Art}/{prefix}_Front.png", overwrite) +
                   Set(unit, "boardBack", $"{Art}/{prefix}_Back.png", overwrite) +
                   Set(unit, "boardLeft", $"{Art}/{prefix}_Left.png", overwrite) +
                   Set(unit, "boardRight", $"{Art}/{prefix}_Right.png", overwrite);
        }

        /// <summary>그림 칸 하나를 채운다. 그림 파일이 없으면 건너뛴다. 채웠으면 1.</summary>
        private static int Set(Object target, string field, string spritePath, bool overwrite)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null)
            {
                Debug.LogError($"[아트 연결] {target.name} 에 '{field}' 칸이 없습니다");
                return 0;
            }

            if (!overwrite && p.objectReferenceValue != null) return 0;
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            if (sprite == null)
            {
                if (!File.Exists(spritePath)) Debug.LogWarning($"[아트 연결] 그림이 없습니다: {spritePath}");
                return 0;
            }

            p.objectReferenceValue = sprite;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
            return 1;
        }
    }
}
