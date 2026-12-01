using System.Collections.Generic;
using System.IO;
using ProjectS.Presentation.Definitions;
using UnityEditor;
using UnityEngine;

namespace ProjectS.Presentation.Editor
{
    /// <summary>
    /// 1스테이지 데이터 에셋을 기획 표 값으로 만든다 (Assets/Data). 값은 모두 [임시값] — CLAUDE.md 「v3 반영 전 변경」.
    /// '만들기'는 없는 에셋만 만들고, '덮어쓰기'는 아래 표의 값으로 다시 채운다 (인스펙터에서 고친 값이 사라진다).
    /// 지금 효과로 표현할 수 있는 카드만 넣는다. 나머지 카드는 효과가 생기는 B-2 에서 이 표에 더한다.
    /// </summary>
    internal static class StageOneDataMenu
    {
        private const string Root = "Assets/Data";

        private sealed class UnitRow
        {
            public string File, Id, Name, Passive;
            public int Hp, Atk, Def, Move, Range;
            public Color Color;
            public string[] Cards = new string[0];
        }

        private sealed class StepRow
        {
            public int Choice, Relation, Range, Distance, FromStep = -1;
        }

        private sealed class EffectRow
        {
            public int Kind, Amount, TargetStep, SecondStep = 1;
        }

        private sealed class CardRow
        {
            public string File, Id, Name, Description;
            public int Cost, CoefficientPercent = 100, Copies = 1;
            public string[] Tags = new string[0];
            public StepRow[] Steps = new StepRow[0];
            public EffectRow[] Effects = new EffectRow[0];
        }

        // TargetChoice: Unit 0, MapObject 1, UnitOrMapObject 2, Tile 3, Path 4
        // TeamRelation: Enemy 0, Ally 1, Self 2, Any 3 / RangeBasis: None 0, CasterAttackArea 1, FromStepUnit 2
        // EffectKind: CoefficientDamage 0, FixedDamage 1, DrawCards 2, MoveAlongPath 3, Teleport 4
        private static readonly CardRow[] Cards =
        {
            new CardRow { File = "Clare_SpinSlash", Id = "clare-spin-slash", Name = "회전 베기", Cost = 1, CoefficientPercent = 200,
                Tags = new[] { "frenzy" }, Description = "공격력 ×2 피해" },
            new CardRow { File = "Lian_Swing", Id = "lian-swing", Name = "휘두르기", Cost = 1, CoefficientPercent = 100,
                Description = "공격력 ×1 피해" },
            new CardRow { File = "Ader_BloodShot", Id = "ader-blood-shot", Name = "혈탄 발사", Cost = 1, CoefficientPercent = 100,
                Description = "공격력 ×1 피해" },
            new CardRow { File = "Common_SupportFire", Id = "common-support-fire", Name = "지원 사격", Cost = 2,
                Description = "사거리 제한 없이 고정 피해 20",
                Steps = new[] { new StepRow { Choice = 0, Relation = 0, Range = 0 } },
                Effects = new[] { new EffectRow { Kind = 1, Amount = 20, TargetStep = 0 } } },
            new CardRow { File = "Common_ExtraSupport", Id = "common-extra-support", Name = "추가 지원", Cost = 2,
                Description = "카드 2장 뽑기",
                Effects = new[] { new EffectRow { Kind = 2, Amount = 2 } } },
        };

        private static readonly UnitRow[] Units =
        {
            new UnitRow { File = "Clare", Id = "clare", Name = "클레어", Hp = 1500, Atk = 40, Def = 45, Move = 7, Range = 4,
                Passive = "frenzy", Color = new Color(0.95f, 0.45f, 0.4f), Cards = new[] { "Clare_SpinSlash" } },
            new UnitRow { File = "Lian", Id = "lian", Name = "리안", Hp = 2500, Atk = 25, Def = 60, Move = 4, Range = 3,
                Passive = "indomitable", Color = new Color(0.45f, 0.6f, 0.95f), Cards = new[] { "Lian_Swing" } },
            new UnitRow { File = "Ader", Id = "ader", Name = "에더", Hp = 1100, Atk = 35, Def = 30, Move = 5, Range = 5,
                Passive = "acute-poison", Color = new Color(0.65f, 0.4f, 0.85f), Cards = new[] { "Ader_BloodShot" } },
            new UnitRow { File = "Raptor", Id = "raptor", Name = "랩터", Hp = 1200, Atk = 40, Def = 30, Move = 8, Range = 5,
                Color = new Color(0.85f, 0.55f, 0.25f) },
        };

        private static readonly string[] CommonCards = { "Common_SupportFire", "Common_ExtraSupport" };

        [MenuItem("Project S/데이터/1스테이지 데이터 만들기 (없는 것만)")]
        private static void CreateMissing() => Generate(false);

        [MenuItem("Project S/데이터/1스테이지 데이터를 기획값으로 덮어쓰기")]
        private static void Overwrite()
        {
            if (EditorUtility.DisplayDialog("1스테이지 데이터 덮어쓰기",
                    "Assets/Data 의 1스테이지 에셋 값을 기획표 값으로 다시 채웁니다. 인스펙터에서 고친 값은 사라집니다.", "덮어쓰기", "취소"))
                Generate(true);
        }

        private static void Generate(bool overwrite)
        {
            var cards = new Dictionary<string, CardDefinitionAsset>();
            foreach (var row in Cards)
            {
                var (asset, created) = Load<CardDefinitionAsset>($"{Root}/Cards/{row.File}.asset");
                if (created || overwrite) Fill(asset, row);
                cards[row.File] = asset;
            }

            var units = new Dictionary<string, UnitDefinitionAsset>();
            foreach (var row in Units)
            {
                var (asset, created) = Load<UnitDefinitionAsset>($"{Root}/Units/{row.File}.asset");
                if (created || overwrite) Fill(asset, row, cards);
                units[row.File] = asset;
            }

            var (stage, stageCreated) = Load<StageDefinitionAsset>($"{Root}/Stages/Stage1.asset");
            if (stageCreated || overwrite) FillStage(stage, units["Raptor"]);

            var (catalog, catalogCreated) = Load<GameCatalogAsset>($"{Root}/GameCatalog.asset");
            if (catalogCreated || overwrite)
            {
                var so = new SerializedObject(catalog);
                SetList(so, "stages", new Object[] { stage });
                SetList(so, "characters", new Object[] { units["Clare"], units["Lian"], units["Ader"] });
                var unlock = so.FindProperty("unlockStage");
                unlock.arraySize = 3;
                for (int i = 0; i < 3; i++) unlock.GetArrayElementAtIndex(i).intValue = 1;
                var common = new List<Object>();
                foreach (var file in CommonCards) common.Add(cards[file]);
                SetList(so, "commonCards", common.ToArray());
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(catalog);
            }

            AssetDatabase.SaveAssets();
            Selection.activeObject = catalog;
            Debug.Log($"[1스테이지 데이터] {(overwrite ? "덮어쓰기" : "만들기")} 끝 — {Root}");
        }

        private static (T asset, bool created) Load<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset != null) return (asset, false);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            AssetDatabase.Refresh();
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return (asset, true);
        }

        private static void Fill(CardDefinitionAsset asset, CardRow row)
        {
            var so = new SerializedObject(asset);
            so.FindProperty("definitionId").stringValue = row.Id;
            so.FindProperty("displayName").stringValue = row.Name;
            so.FindProperty("spCost").intValue = row.Cost;
            so.FindProperty("damageCoefficientPercent").intValue = row.CoefficientPercent;
            so.FindProperty("copiesInDeck").intValue = row.Copies;
            so.FindProperty("description").stringValue = row.Description ?? "";
            SetStrings(so, "tags", row.Tags);

            var steps = so.FindProperty("targetSteps");
            steps.arraySize = row.Steps.Length;
            for (int i = 0; i < row.Steps.Length; i++)
            {
                var e = steps.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("choice").intValue = row.Steps[i].Choice;
                e.FindPropertyRelative("relation").intValue = row.Steps[i].Relation;
                e.FindPropertyRelative("range").intValue = row.Steps[i].Range;
                e.FindPropertyRelative("distance").intValue = row.Steps[i].Distance;
                e.FindPropertyRelative("fromStep").intValue = row.Steps[i].FromStep;
            }

            var effects = so.FindProperty("effects");
            effects.arraySize = row.Effects.Length;
            for (int i = 0; i < row.Effects.Length; i++)
            {
                var e = effects.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("kind").intValue = row.Effects[i].Kind;
                e.FindPropertyRelative("amount").intValue = row.Effects[i].Amount;
                e.FindPropertyRelative("targetStep").intValue = row.Effects[i].TargetStep;
                e.FindPropertyRelative("secondStep").intValue = row.Effects[i].SecondStep;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void Fill(UnitDefinitionAsset asset, UnitRow row, Dictionary<string, CardDefinitionAsset> cards)
        {
            var so = new SerializedObject(asset);
            so.FindProperty("definitionId").stringValue = row.Id;
            so.FindProperty("displayName").stringValue = row.Name;
            so.FindProperty("maxHp").intValue = row.Hp;
            so.FindProperty("attack").intValue = row.Atk;
            so.FindProperty("defense").intValue = row.Def;
            so.FindProperty("moveTiles").intValue = row.Move;
            so.FindProperty("attackAreaSize").intValue = row.Range;
            so.FindProperty("color").colorValue = row.Color;
            SetStrings(so, "passiveIds", string.IsNullOrEmpty(row.Passive) ? new string[0] : new[] { row.Passive });
            var list = new List<Object>();
            foreach (var file in row.Cards) list.Add(cards[file]);
            SetList(so, "cards", list.ToArray());
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }

        private static void FillStage(StageDefinitionAsset stage, UnitDefinitionAsset raptor)
        {
            var so = new SerializedObject(stage);
            so.FindProperty("stageId").stringValue = "stage-1";
            so.FindProperty("displayName").stringValue = "스테이지 1";
            so.FindProperty("mission").stringValue = "10턴 안에 모든 적 제거";
            so.FindProperty("width").intValue = 20;
            so.FindProperty("height").intValue = 20;
            so.FindProperty("deployMinX").intValue = 1;
            so.FindProperty("deployMaxX").intValue = 20;
            so.FindProperty("deployMinY").intValue = 18;
            so.FindProperty("deployMaxY").intValue = 20;
            so.FindProperty("partySize").intValue = 3;
            so.FindProperty("turnLimit").intValue = 10;
            so.FindProperty("spMax").intValue = 10;
            so.FindProperty("handSize").intValue = 5;

            var coords = new[] { (1, 10), (2, 5), (2, 15) };
            var enemies = so.FindProperty("enemies");
            enemies.arraySize = coords.Length;
            for (int i = 0; i < coords.Length; i++)
            {
                var e = enemies.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("unit").objectReferenceValue = raptor;
                e.FindPropertyRelative("x").intValue = coords[i].Item1;
                e.FindPropertyRelative("y").intValue = coords[i].Item2;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(stage);
        }

        private static void SetStrings(SerializedObject so, string name, string[] values)
        {
            var p = so.FindProperty(name);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).stringValue = values[i];
        }

        private static void SetList(SerializedObject so, string name, Object[] values)
        {
            var p = so.FindProperty(name);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
