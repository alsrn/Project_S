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
    /// 사거리가 없는 아군 대상(혈청 투여 = 공격 범위)은 [임시값]이다. 리안·에더 카드는 2026-12-03 변경안 기준.
    /// </summary>
    public static class StageOneDataMenu
    {
        private const string Root = "Assets/Data";

        private sealed class UnitRow
        {
            public string File, Id, Name, Passive;
            public int Hp, Atk, Def, Move, Range;
            /// <summary>UnitRole: Dealer 0, Tank 1, Supporter 2</summary>
            public int Role;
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
            public bool IgnoreDefense;
            public int HealBasis, Stat = 5, Role, MultiplyPercent = 100, Turns = 1, AreaSize = 3, Relation;
            public string Label = "";
        }

        private sealed class CardRow
        {
            public string File, Id, Name, Description;
            public int Cost, CoefficientPercent = 100, Copies = 1;
            public bool Ultimate;
            public string[] Tags = new string[0];
            public StepRow[] Steps = new StepRow[0];
            public EffectRow[] Effects = new EffectRow[0];
        }

        // TargetChoice: Unit 0, MapObject 1, UnitOrMapObject 2, Tile 3, Path 4, HandCard 5
        // TeamRelation: Enemy 0, Ally 1, Self 2, Any 3 / RangeBasis: None 0, CasterAttackArea 1, FromStepUnit 2, SameLineAsStep 3
        // EffectKind: CoefficientDamage 0, FixedDamage 1, DrawCards 2, MoveAlongPath 3, Teleport 4, Heal 5, StatModifier 6,
        //   Cleanse 7, RestoreSp 8, GrantMove 9, AreaFixedDamage 10, AreaStatModifier 11, Cooldown 12, Shield 13,
        //   Stun 14, Counter 15, Recall 16, Recharge 17, CopyCard 18, DiscardChosen 19, DiscardRandom 20, LineFixedDamage 21
        // StatKind: Damage 0, Heal 1, CardCost 2, Range 3, MoveBudget 4, Attack 5, Defense 6, DamageTaken 7
        // StatRole: Own 0, DamageDealt 1 (방어 전), DamageTaken 2 (방어 후)
        // HealBasis: Fixed 0, MaxHpPercent 1, CurrentHpPercent 2 / 대상 단계 −1 = 시전자 자신
        private const int Self = -1;

        private static StepRow EnemyInArea => new StepRow { Choice = 2, Relation = 0, Range = 1 };

        private static EffectRow Coefficient(int percent, bool ignoreDefense = false) =>
            new EffectRow { Kind = 0, Amount = percent, IgnoreDefense = ignoreDefense };

        private static EffectRow Stat(int target, int stat, int add, int turns, int multiply = 100, int role = 0, string label = "") =>
            new EffectRow { Kind = 6, TargetStep = target, Stat = stat, Amount = add, MultiplyPercent = multiply, Turns = turns, Role = role,
                Label = label };

        // 공용 카드는 시전자가 없어 거리 조건 없이 고른다
        private static StepRow AnyEnemy => new StepRow { Choice = 0, Relation = 0, Range = 0 };
        private static StepRow AnyAlly => new StepRow { Choice = 0, Relation = 1, Range = 0 };
        private static StepRow HandCard => new StepRow { Choice = 5, Relation = 3, Range = 0 };

        private static EffectRow FixedHit(int target, int amount) => new EffectRow { Kind = 1, TargetStep = target, Amount = amount };

        private static EffectRow Shield(int target, int amount, int turns) =>
            new EffectRow { Kind = 13, TargetStep = target, Amount = amount, Turns = turns };

        private static EffectRow Heal(int target, int basis, int amount) =>
            new EffectRow { Kind = 5, TargetStep = target, HealBasis = basis, Amount = amount };

        private static readonly CardRow[] Cards =
        {
            // 클레어
            new CardRow { File = "Clare_SpinSlash", Id = "clare-spin-slash", Name = "회전 베기", Cost = 1, CoefficientPercent = 200,
                Tags = new[] { "frenzy" }, Description = "공격력 ×2 피해" },
            new CardRow { File = "Clare_DownStrike", Id = "clare-down-strike", Name = "내려 찍기", Cost = 3, Tags = new[] { "frenzy" },
                Description = "공격력 ×3 피해, 방어 무시", Steps = new[] { EnemyInArea }, Effects = new[] { Coefficient(300, true) } },
            new CardRow { File = "Clare_Slaughter", Id = "clare-slaughter", Name = "살육", Cost = 5, Ultimate = true, Tags = new[] { "frenzy" },
                Description = "자신 공격력 +70 (2턴) 후 공격력 ×5 피해", Steps = new[] { EnemyInArea },
                Effects = new[] { Stat(Self, 5, 70, 2), Coefficient(500) } },
            // 리안
            new CardRow { File = "Lian_Swing", Id = "lian-swing", Name = "휘두르기", Cost = 1, CoefficientPercent = 100,
                Description = "공격력 ×1 피해" },
            new CardRow { File = "Lian_ShieldUp", Id = "lian-shield-up", Name = "방패 활성화", Cost = 2,
                Description = "자신 보호막 150 (2턴), 현재 HP 15% 회복",
                Effects = new[] { Shield(Self, 150, 2), Heal(Self, 2, 15) } },
            new CardRow { File = "Lian_KnightsWill", Id = "lian-knights-will", Name = "기사의 의지", Cost = 4, Ultimate = true,
                Description = "최대 HP 45% 회복, 공격력 +50·방어력 +20 (2턴), 디버프 해제, 보호막 500 (2턴), 이번 턴 이동 +3",
                Effects = new[]
                {
                    Heal(Self, 1, 45), Stat(Self, 5, 50, 2), Stat(Self, 6, 20, 2), new EffectRow { Kind = 7, TargetStep = Self },
                    Shield(Self, 500, 2), new EffectRow { Kind = 9, TargetStep = Self, Amount = 3 },
                } },
            // 에더
            new CardRow { File = "Ader_BloodShot", Id = "ader-blood-shot", Name = "혈탄 발사", Cost = 1, CoefficientPercent = 150,
                Description = "공격력 ×1.5 피해" },
            new CardRow { File = "Ader_Venom", Id = "ader-venom", Name = "맹독탄", Cost = 3,
                Description = "고정 피해 100, 약점 노출: 방어력 ×0.7 (2턴), 받는 피해 ×2 (1턴)",
                Steps = new[] { new StepRow { Choice = 0, Relation = 0, Range = 1 } },
                Effects = new[]
                {
                    new EffectRow { Kind = 1, Amount = 100, TargetStep = 0 },
                    Stat(0, 6, 0, 2, multiply: 70, label: "약점 노출"), Stat(0, 7, 0, 1, multiply: 200, role: 2, label: "약점 노출"),
                } },
            new CardRow { File = "Ader_Serum", Id = "ader-serum", Name = "혈청 투여", Cost = 4, Ultimate = true,
                Description = "아군 공격력 +30·방어력 +10, 주는 피해 ×1.5 (2턴), HP 400 회복",
                Steps = new[] { new StepRow { Choice = 0, Relation = 1, Range = 1 } },
                Effects = new[] { Stat(0, 5, 30, 2), Stat(0, 6, 10, 2), Stat(0, 0, 0, 2, multiply: 150, role: 1), Heal(0, 0, 400) } },
            // 공용
            new CardRow { File = "Common_SpRestore", Id = "common-sp-restore", Name = "SP 회복", Cost = 0,
                Description = "SP 1 회복", Effects = new[] { new EffectRow { Kind = 8, Amount = 1 } } },
            new CardRow { File = "Common_SupportFire", Id = "common-support-fire", Name = "지원 사격", Cost = 2,
                Description = "사거리 제한 없이 고정 피해 20",
                Steps = new[] { new StepRow { Choice = 0, Relation = 0, Range = 0 } },
                Effects = new[] { new EffectRow { Kind = 1, Amount = 20, TargetStep = 0 } } },
            new CardRow { File = "Common_ExtraSupport", Id = "common-extra-support", Name = "추가 지원", Cost = 2,
                Description = "카드 2장 뽑기",
                Effects = new[] { new EffectRow { Kind = 2, Amount = 2 } } },
            new CardRow { File = "Common_Barrage", Id = "common-barrage", Name = "포격", Cost = 5,
                Description = "3×3: 적 고정 100·공격력 ½, 아군 고정 50·방어력 ½ (1턴)",
                Steps = new[] { new StepRow { Choice = 3, Relation = 3, Range = 0 } },
                Effects = new[]
                {
                    new EffectRow { Kind = 10, TargetStep = 0, AreaSize = 3, Relation = 0, Amount = 100 },
                    new EffectRow { Kind = 11, TargetStep = 0, AreaSize = 3, Relation = 0, Stat = 5, MultiplyPercent = 50, Turns = 1 },
                    new EffectRow { Kind = 10, TargetStep = 0, AreaSize = 3, Relation = 1, Amount = 50 },
                    new EffectRow { Kind = 11, TargetStep = 0, AreaSize = 3, Relation = 1, Stat = 6, MultiplyPercent = 50, Turns = 1 },
                } },
            // 공용 (2026-12-03 추가). 0.1.x 동안은 카드 그림에 적힌 효과·수치를 따른다 [임시] — 0.2.x 부터 글을 직접 적는 카드로. 지속 턴은 건 쪽 턴 시작 기준 — 공용 카드는 플레이어 턴 시작에 준다
            new CardRow { File = "Common_Reinforce", Id = "common-reinforce", Name = "증원", Cost = 2,
                Description = "덱에서 무작위 카드 2장 뽑기 (0.1.5 그림 기준 임시)", Effects = new[] { new EffectRow { Kind = 2, Amount = 2 } } },
            new CardRow { File = "Common_BigOneShot", Id = "common-big-one-shot", Name = "큰 거 한 방", Cost = 4,
                Description = "패의 카드 3장을 골라 버린 뒤 적 하나에게 고정 피해 100",
                Steps = new[] { HandCard, HandCard, HandCard, AnyEnemy },
                Effects = new[] { new EffectRow { Kind = 19 }, FixedHit(3, 100) } },
            new CardRow { File = "Common_Scope", Id = "common-scope", Name = "조준경", Cost = 2,
                Description = "아군 하나 사거리 +1 (2턴)", Steps = new[] { AnyAlly }, Effects = new[] { Stat(0, 3, 1, 2) } },
            new CardRow { File = "Common_Breeze", Id = "common-breeze", Name = "산들바람", Cost = 3,
                Description = "아군 하나 이동력 +1 (이번 턴과 다음 턴)", Steps = new[] { AnyAlly },
                Effects = new[] { new EffectRow { Kind = 9, TargetStep = 0, Amount = 1 }, Stat(0, 4, 1, 1) } },
            new CardRow { File = "Common_EscapeTool", Id = "common-escape-tool", Name = "긴급 탈출 장치", Cost = 10,
                Description = "아군 하나를 회수. 다음 아군 턴부터 배치 칸에 최대 HP 의 절반으로 다시 배치",
                Steps = new[] { AnyAlly }, Effects = new[] { new EffectRow { Kind = 16, TargetStep = 0 } } },
            new CardRow { File = "Common_Recharge", Id = "common-recharge", Name = "재충전", Cost = 4,
                Description = "방금 사용한 카드를 다시 패로 (정조준 불가)", Effects = new[] { new EffectRow { Kind = 17 } } },
            new CardRow { File = "Common_StickyBomb", Id = "common-sticky-bomb", Name = "끈적이 투하", Cost = 4,
                Description = "적 하나 이동력 −15 (2턴)", Steps = new[] { AnyEnemy }, Effects = new[] { Stat(0, 4, -15, 2) } },
            new CardRow { File = "Common_Copy", Id = "common-copy", Name = "복제", Cost = 5, Tags = new[] { "no-copy" },
                Description = "패의 카드 하나를 골라 이 카드가 그 카드로 바뀐다 (정조준·복제 불가)",
                Steps = new[] { HandCard }, Effects = new[] { new EffectRow { Kind = 18, TargetStep = 0 } } },
            new CardRow { File = "Common_Stimulant", Id = "common-stimulant", Name = "각성제 투여", Cost = 3,
                Description = "아군 하나 공격력 ×1.5, 방어력 ×0.75 (1턴)", Steps = new[] { AnyAlly },
                Effects = new[] { Stat(0, 5, 0, 1, multiply: 150), Stat(0, 6, 0, 1, multiply: 75) } },
            new CardRow { File = "Common_Freeze", Id = "common-freeze", Name = "급속 빙결", Cost = 3,
                Description = "적 하나 기절 (1턴): 이동·공격 불가", Steps = new[] { AnyEnemy },
                Effects = new[] { new EffectRow { Kind = 14, TargetStep = 0, Turns = 1 } } },
            new CardRow { File = "Common_ChangeStrategy", Id = "common-change-strategy", Name = "전략 변경", Cost = 5,
                Description = "패에서 무작위 3장을 버리고 5장 뽑기",
                Effects = new[] { new EffectRow { Kind = 20, Amount = 3 }, new EffectRow { Kind = 2, Amount = 5 } } },
            new CardRow { File = "Common_Strafe", Id = "common-strafe", Name = "기총 난사", Cost = 4,
                Description = "칸 하나를 고르고 방향 칸으로 가로줄·세로줄을 정해, 그 줄의 모든 적과 벽에 고정 피해 50",
                Steps = new[] { new StepRow { Choice = 3, Relation = 3, Range = 0 }, new StepRow { Choice = 3, Relation = 3, Range = 3, FromStep = 0 } },
                Effects = new[] { new EffectRow { Kind = 21, TargetStep = 0, SecondStep = 1, Relation = 0, Amount = 50 } } },
            new CardRow { File = "Common_RapidFire", Id = "common-rapid-fire", Name = "속사", Cost = 3,
                Description = "적 하나에게 고정 피해 30 × 3번", Steps = new[] { AnyEnemy },
                Effects = new[] { FixedHit(0, 30), FixedHit(0, 30), FixedHit(0, 30) } },
            new CardRow { File = "Common_Snipe", Id = "common-snipe", Name = "저격", Cost = 4,
                Description = "적 하나에게 고정 피해 75", Steps = new[] { AnyEnemy }, Effects = new[] { FixedHit(0, 75) } },
            new CardRow { File = "Common_Counter", Id = "common-counter", Name = "반격", Cost = 5,
                Description = "아군 하나 방어력 +10, 반격 (1턴): 공격한 적에게 (적 공격력 − 적 방어력) 피해", Steps = new[] { AnyAlly },
                Effects = new[] { Stat(0, 6, 10, 1), new EffectRow { Kind = 15, TargetStep = 0, Turns = 1 } } },
            // 랩터 (적 기술 — 목록 순서가 우선순위)
            new CardRow { File = "Raptor_Charge", Id = "raptor-charge", Name = "돌진", Cost = 0,
                Description = "자신 방어력 +10 (1턴) 후 공격력 ×2 피해. 2턴에 한 번",
                Steps = new[] { new StepRow { Choice = 0, Relation = 0, Range = 1 } },
                Effects = new[] { new EffectRow { Kind = 12, Turns = 2 }, Stat(Self, 6, 10, 1), Coefficient(200) } },
            new CardRow { File = "Raptor_Strike", Id = "raptor-strike", Name = "내려 찍기", Cost = 0, CoefficientPercent = 100,
                Description = "공격력 ×1 피해" },
        };

        private static readonly UnitRow[] Units =
        {
            new UnitRow { File = "Clare", Id = "clare", Name = "클레어", Hp = 1000, Atk = 50, Def = 30, Move = 7, Range = 4, Role = 0,
                Passive = "frenzy", Color = new Color(0.95f, 0.45f, 0.4f),
                Cards = new[] { "Clare_SpinSlash", "Clare_DownStrike", "Clare_Slaughter" } },
            new UnitRow { File = "Lian", Id = "lian", Name = "리안", Hp = 1600, Atk = 30, Def = 45, Move = 4, Range = 3, Role = 1,
                Passive = "indomitable", Color = new Color(0.45f, 0.6f, 0.95f),
                Cards = new[] { "Lian_Swing", "Lian_ShieldUp", "Lian_KnightsWill" } },
            new UnitRow { File = "Ader", Id = "ader", Name = "에더", Hp = 600, Atk = 45, Def = 15, Move = 5, Range = 5, Role = 2,
                Passive = "acute-poison", Color = new Color(0.65f, 0.4f, 0.85f),
                Cards = new[] { "Ader_BloodShot", "Ader_Venom", "Ader_Serum" } },
            new UnitRow { File = "Raptor", Id = "raptor", Name = "랩터", Hp = 600, Atk = 80, Def = 30, Move = 8, Range = 5,
                Color = new Color(0.85f, 0.55f, 0.25f), Cards = new[] { "Raptor_Charge", "Raptor_Strike" } },
        };

        private static readonly string[] CommonCards =
        {
            "Common_SpRestore", "Common_SupportFire", "Common_ExtraSupport", "Common_Barrage", "Common_Reinforce", "Common_BigOneShot",
            "Common_Scope", "Common_Breeze", "Common_EscapeTool", "Common_Recharge", "Common_StickyBomb", "Common_Copy",
            "Common_Stimulant", "Common_Freeze", "Common_ChangeStrategy", "Common_Strafe", "Common_RapidFire", "Common_Snipe",
            "Common_Counter",
        };

        [MenuItem("Project S/데이터/1스테이지 데이터 만들기 (없는 것만)")]
        private static void CreateMissing() => Generate(false);

        [MenuItem("Project S/데이터/1스테이지 데이터를 기획값으로 덮어쓰기")]
        private static void Overwrite()
        {
            if (EditorUtility.DisplayDialog("1스테이지 데이터 덮어쓰기",
                    "Assets/Data 의 1스테이지 에셋 값을 기획표 값으로 다시 채웁니다. 인스펙터에서 고친 값은 사라집니다.", "덮어쓰기", "취소"))
                Generate(true);
        }

        /// <summary>배치 모드용: Unity.exe -batchmode -quit -executeMethod ProjectS.Presentation.Editor.StageOneDataMenu.OverwriteBatch</summary>
        public static void OverwriteBatch() => Generate(true);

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
            so.FindProperty("ultimate").boolValue = row.Ultimate;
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
                e.FindPropertyRelative("ignoreDefense").boolValue = row.Effects[i].IgnoreDefense;
                e.FindPropertyRelative("healBasis").intValue = row.Effects[i].HealBasis;
                e.FindPropertyRelative("stat").intValue = row.Effects[i].Stat;
                e.FindPropertyRelative("role").intValue = row.Effects[i].Role;
                e.FindPropertyRelative("multiplyPercent").intValue = row.Effects[i].MultiplyPercent;
                e.FindPropertyRelative("turns").intValue = row.Effects[i].Turns;
                e.FindPropertyRelative("areaSize").intValue = row.Effects[i].AreaSize;
                e.FindPropertyRelative("relation").intValue = row.Effects[i].Relation;
                e.FindPropertyRelative("label").stringValue = row.Effects[i].Label ?? "";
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
            so.FindProperty("role").intValue = row.Role;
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
            so.FindProperty("drawPerTurn").intValue = 2;
            so.FindProperty("handLimit").intValue = 6;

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
