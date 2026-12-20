using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectS.Presentation.Definitions;
using UnityEditor;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// Assets/Art 의 그림을 데이터 에셋의 그림 칸에 연결한다. 기본은 '빈 칸만' — 인스펙터에서 직접 고른 그림은 건드리지 않는다.
    /// 연결 규칙은 아래 표에 모여 있다. 새 캐릭터·적·카드·화면 그림이 생기면 여기에 줄을 더한다.
    /// 랩터 = Mob1 (확정).
    /// </summary>
    public static class ArtLinker
    {
        private const string Art = ArtPipeline.ArtRoot;
        private const string Data = "Assets/Data";

        /// <summary>데이터 에셋 이름 → 아트 폴더 이름 (Characters/{이름}).</summary>
        private static readonly (string asset, string art)[] Characters = { ("Clare", "Clare"), ("Lian", "Lian"), ("Ader", "Ader") };

        /// <summary>스탠딩 일러스트의 얼굴 자리 (가운데 x·y, 얼굴 높이 — 0~1, 왼쪽 아래 기준). 값이 기본값일 때만 채운다.</summary>
        private static readonly Dictionary<string, (float x, float y, float size)> Faces = new Dictionary<string, (float, float, float)>
        {
            ["Clare"] = (0.57f, 0.74f, 0.09f),
            ["Lian"] = (0.59f, 0.88f, 0.10f),
            ["Ader"] = (0.60f, 0.81f, 0.12f),
        };

        /// <summary>카드 에셋 파일 이름 → 카드 그림 (Assets/Art/UI/Cards 아래).</summary>
        private static readonly Dictionary<string, string> CardArt = new Dictionary<string, string>
        {
            ["Clare_SpinSlash"] = "character/Clare_Attack",
            ["Clare_DownStrike"] = "character/Clare_Skill",
            ["Clare_Slaughter"] = "character/Clare_Ult",
            ["Lian_Swing"] = "character/Lian_Attack",
            ["Lian_ShieldUp"] = "character/Lian_Skill",
            ["Lian_KnightsWill"] = "character/Lian_Ult",
            ["Ader_BloodShot"] = "character/Ader_Attack",
            ["Ader_Venom"] = "character/Ader_Skill",
            ["Ader_Serum"] = "character/Ader_Ult",
            ["Common_SpRestore"] = "common/Default_SPHeal",
            ["Common_SupportFire"] = "common/Default_SupportingFire",
            ["Common_ExtraSupport"] = "common/Default_AdditionalSupport",
            ["Common_Barrage"] = "common/Default_ArtilleryStrike",
            ["Common_Reinforce"] = "common/Default_Draw",
            ["Common_BigOneShot"] = "common/Default_BigOneShot",
            ["Common_Scope"] = "common/Default_Sight",
            ["Common_Breeze"] = "common/Default_Breeze",
            ["Common_EscapeTool"] = "common/Default_EscapeTool",
            ["Common_Recharge"] = "common/Default_Recharge",
            ["Common_StickyBomb"] = "common/Default_StickyBall",
            ["Common_Copy"] = "common/Default_Copy",
            ["Common_Stimulant"] = "common/Default_Stimpack",
            ["Common_Freeze"] = "common/Default_Freeze",
            ["Common_ChangeStrategy"] = "common/Default_ChangingStrategy",
            ["Common_Strafe"] = "common/Default_BlindlyFire",
            ["Common_RapidFire"] = "common/Default_RaapidFire",
            ["Common_Snipe"] = "common/Default_Snipe",
            ["Common_Counter"] = "common/Default_Counter",
        };

        /// <summary>패시브 ID → 아이콘 (Assets/Art/UI/Passives 아래, 그 패시브를 가진 캐릭터 이름). 패시브가 생기면 줄을 더한다.</summary>
        private static readonly (string passive, string icon)[] PassiveIcons =
        {
            ("frenzy", "Clare"), ("indomitable", "Lian"), ("acute-poison", "Ader"),
        };

        /// <summary>화면 그림 모음의 칸 → 그림 (Assets/Art/UI 아래).</summary>
        private static readonly (string field, string path)[] Skin =
        {
            ("battleStagePanel", "Battle/left_up.png"),
            ("battleTurnPanel", "Battle/turn.png"),
            ("battleUnitPanel", "Battle/chr_info.png"),
            ("battleEndTurnButton", "Battle/turn_end.png"),
            ("battleMenuButton", "Battle/menu.png"),
            ("spFull", "Battle/cost.png"),
            ("spEmpty", "Battle/cost_empty.png"),
            ("enterKey", "Battle/enter_keyboard.png"),
            ("spPanel", "Battle/costs.png"),
            ("keyNumber", "Battle/keyboard_number.png"),
            ("statAttack", "Battle/attack_64.png"),
            ("statDefense", "Battle/defense_64.png"),
            ("statMove", "Battle/move_64.png"),
            ("buffAttack", "Battle/attack_badge_64.png"),
            ("buffDefense", "Battle/defense_badge_64.png"),
            ("buffMove", "Battle/move_badge_64.png"),
            ("debuffFrame", "Battle/burr_debuff.png"),
            ("passivePopup", "Battle/passive_popup.png"),
            ("resultCharacterBack", "Result/kajari_characterback.png"),
            ("resultObjectiveTitle", "Result/complete_target.png"),
            ("resultObjectiveDone", "Result/complete.png"),
            ("titleBackground", "Title/background/background.png"),
            ("titleShip", "Title/background/spaceship.png"),
            ("titleLogo", "Title/title_text.png"),
            ("titleStart", "Title/text/start.png"),
            ("titleLoad", "Title/text/load.png"),
            ("titleOption", "Title/text/option.png"),
            ("titleExit", "Title/text/exit.png"),
            ("titleSelect", "Title/select/select.png"),
            ("stageSelectTitle", "StageSelect/STAGE SELECT.png"),
            ("stageButton", "StageSelect/stage_normal.png"),
            ("stageButtonSelected", "StageSelect/stage_select.png"),
            ("battleStartButton", "StageSelect/battle_start.png"),
            ("confirmButton", "StageSelect/CardPreset/confirm.png"),
            ("deckChangeButton", "StageSelect/deck_change.png"),
            ("backButton", "StageSelect/back.png"),
            ("briefingTargetPanel", "StageSelect/stage_target.png"),
            ("briefingMobPanel", "StageSelect/mob_info.png"),
            ("briefingMapPanel", "StageSelect/map_info.png"),
            ("stageSelectFog", "StageSelect/white.png"),
            ("popupBackground", "StageSelect/CardPreset/background_sqare.png"),
            ("deckSlot", "StageSelect/CardPreset/batch.png"),
            ("deckSlotSelected", "StageSelect/CardPreset/batch_hover.png"),
            ("victoryTitle", "Result/victory.png"),
            ("homeButton", "Result/go_home.png"),
            ("nextBattleButton", "Result/next_battle.png"),
            ("defeatTitle", "Result/defeat.png"),
            ("defeatDecor", "Result/defeat_kazari.png"),
            ("retryButton", "Result/retry.png"),
        };

        private static readonly (string field, string folder)[] Clips =
        {
            ("attack", "Attack"), ("hit", "Hit"), ("moveStart", "MoveStart"), ("moveLoop", "MoveLoop"), ("moveStop", "MoveStop"),
            ("skill", "Skill"), ("ultimate", "Ultimate"),
        };

        [MenuItem("Project S/아트/데이터에 아트 연결 (빈 칸만)")]
        private static void LinkEmpty() => Link(false);

        [MenuItem("Project S/아트/데이터에 아트 연결 (모두 다시)")]
        private static void LinkAll()
        {
            if (EditorUtility.DisplayDialog("아트 다시 연결", "데이터 에셋의 그림 칸을 기본 규칙대로 모두 다시 채웁니다. 직접 고른 그림이 바뀝니다.", "다시 연결", "취소"))
                Link(true);
        }

        /// <summary>배치 모드용 (빈 칸만): Unity.exe -batchmode -quit -executeMethod ProjectS.Presentation.Editor.ArtLinker.LinkBatch</summary>
        public static void LinkBatch() => Link(false);

        public static void Link(bool overwrite)
        {
            int changed = 0;

            foreach (var (asset, art) in Characters)
            {
                var unit = Load<UnitDefinitionAsset>($"{Data}/Units/{asset}.asset");
                if (unit == null) continue;
                changed += Set(unit, "boardSprite", $"{Art}/Characters/{art}/{art}_Board.png", overwrite);
                changed += Set(unit, "portrait", $"{Art}/Characters/{art}/{art}_Portrait.png", overwrite);
                changed += Animations(unit, $"{Art}/Characters/{art}/Anim", overwrite);
                if (Faces.TryGetValue(asset, out var face)) changed += SetFace(unit, face, overwrite);
            }

            var raptor = Load<UnitDefinitionAsset>($"{Data}/Units/Raptor.asset");
            if (raptor != null)
            {
                changed += Set(raptor, "boardSprite", $"{Art}/Enemies/Mob1/Mob1_Front.png", overwrite);
                changed += Set(raptor, "boardBack", $"{Art}/Enemies/Mob1/Mob1_Back.png", overwrite);
                changed += Set(raptor, "boardLeft", $"{Art}/Enemies/Mob1/Mob1_Left.png", overwrite);
                changed += Set(raptor, "boardRight", $"{Art}/Enemies/Mob1/Mob1_Right.png", overwrite);
            }

            foreach (var pair in CardArt)
            {
                var card = Load<CardDefinitionAsset>($"{Data}/Cards/{pair.Key}.asset");
                if (card != null) changed += Set(card, "art", $"{Art}/UI/Cards/{pair.Value}.png", overwrite);
            }

            var stage = Load<StageDefinitionAsset>($"{Data}/Stages/Stage1.asset");
            if (stage != null) changed += Set(stage, "groundTile", $"{Art}/Tiles/Tile_Grass.png", overwrite);

            var skin = Load<UiSkinAsset>($"{Data}/UiSkin.asset");
            if (skin == null)
            {
                skin = ScriptableObject.CreateInstance<UiSkinAsset>();
                AssetDatabase.CreateAsset(skin, $"{Data}/UiSkin.asset");
            }

            foreach (var (field, path) in Skin) changed += Set(skin, field, $"{Art}/UI/{path}", overwrite);
            changed += SetFont(skin, $"{Art}/UI/Fonts/SUIT-Bold.otf", overwrite);
            changed += SetPassiveIcons(skin, overwrite);

            var catalog = Load<GameCatalogAsset>($"{Data}/GameCatalog.asset");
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

        private static T Load<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

        private static int SetFace(UnitDefinitionAsset unit, (float x, float y, float size) face, bool overwrite)
        {
            var so = new SerializedObject(unit);
            var focus = so.FindProperty("portraitFace");
            var size = so.FindProperty("portraitFaceSize");
            if (!overwrite && (focus.vector2Value != UnitDefinitionAsset.DefaultPortraitFace ||
                               !Mathf.Approximately(size.floatValue, UnitDefinitionAsset.DefaultPortraitFaceSize))) return 0;
            focus.vector2Value = new Vector2(face.x, face.y);
            size.floatValue = face.size;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(unit);
            return 1;
        }

        /// <summary>Anim/{동작}/ 폴더의 프레임을 이름 순서로 동작 칸에 넣는다 (빈 동작만, overwrite 면 모두).</summary>
        /// <summary>프레임 목록이 모두 이 폴더의 그림(또는 지워져 빈 칸)인지.</summary>
        private static bool FromFolder(SerializedProperty frames, string dir)
        {
            for (int i = 0; i < frames.arraySize; i++)
            {
                var sprite = frames.GetArrayElementAtIndex(i).objectReferenceValue;
                if (sprite != null && !AssetDatabase.GetAssetPath(sprite).StartsWith(dir + "/")) return false;
            }

            return true;
        }

        private static int Animations(UnitDefinitionAsset unit, string folder, bool overwrite)
        {
            int changed = 0;
            var so = new SerializedObject(unit);
            foreach (var (field, clipFolder) in Clips)
            {
                var frames = so.FindProperty($"animations.{field}.frames");
                if (frames == null) continue;
                string dir = $"{folder}/{clipFolder}";
                if (!AssetDatabase.IsValidFolder(dir)) continue;
                var sprites = AssetDatabase.FindAssets("t:Sprite", new[] { dir })
                    .Select(AssetDatabase.GUIDToAssetPath).Distinct().OrderBy(Path.GetFileName)
                    .Select(AssetDatabase.LoadAssetAtPath<Sprite>).Where(s => s != null).ToList();
                if (sprites.Count == 0) continue;
                // 빈 칸만 채우되, 지금 프레임이 모두 이 폴더 것(자동 연결)이면 폴더 내용이 바뀐 대로 다시 채운다 (시트 교체로 프레임 수가 바뀜)
                if (!overwrite && frames.arraySize > 0 && !FromFolder(frames, dir)) continue;
                if (frames.arraySize == sprites.Count &&
                    Enumerable.Range(0, sprites.Count).All(i => frames.GetArrayElementAtIndex(i).objectReferenceValue == sprites[i])) continue;
                frames.arraySize = sprites.Count;
                for (int i = 0; i < sprites.Count; i++) frames.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
                changed++;
            }

            if (changed > 0)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(unit);
            }

            return changed;
        }

        /// <summary>그림 칸 하나를 채운다. 그림 파일이 없으면 건너뛴다. 채웠으면 1.</summary>
        /// <summary>게임 글꼴 칸 (UI 스킨의 font).</summary>
        private static int SetFont(UiSkinAsset skin, string path, bool overwrite)
        {
            var so = new SerializedObject(skin);
            var p = so.FindProperty("font");
            if (p == null || (!overwrite && p.objectReferenceValue != null)) return 0;
            var font = AssetDatabase.LoadAssetAtPath<Font>(path);
            if (font == null)
            {
                Debug.LogWarning($"[아트 연결] 글꼴이 없습니다: {path}");
                return 0;
            }

            p.objectReferenceValue = font;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(skin);
            return 1;
        }

        /// <summary>패시브 아이콘 표: 없는 패시브는 줄을 더하고, 아이콘 칸이 비었으면(overwrite 면 모두) 채운다.</summary>
        private static int SetPassiveIcons(UiSkinAsset skin, bool overwrite)
        {
            int changed = 0;
            foreach (var (passive, icon) in PassiveIcons)
            {
                string path = $"{Art}/UI/Passives/{icon}.png";
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null)
                {
                    Debug.LogWarning($"[아트 연결] 패시브 아이콘이 없습니다: {path}");
                    continue;
                }

                var entry = skin.passiveIcons.FirstOrDefault(e => e != null && e.passiveId == passive);
                if (entry == null) skin.passiveIcons.Add(entry = new UiSkinAsset.PassiveIcon { passiveId = passive });
                else if (!overwrite && entry.icon != null) continue;
                entry.icon = sprite;
                changed++;
            }

            if (changed > 0) EditorUtility.SetDirty(skin);
            return changed;
        }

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
