using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using ProjectS.Core;
using ProjectS.Core.State;
using ProjectS.Presentation.Definitions;
using ProjectS.Presentation.Flow;
using UnityEditor;
using UnityEngine;

namespace ProjectS.Presentation.Tests
{
    /// <summary>진행 단계 (1.2) 의 저장 데이터와 자동 배치 — B-3.</summary>
    public sealed class FlowTests
    {
        [Test]
        public void SaveStore_RoundTrip_KeepsClearsDiscoveriesAndSelection()
        {
            string path = Path.Combine(Path.GetTempPath(), $"projects-save-{System.Guid.NewGuid():N}.json");
            try
            {
                var save = new SaveStore(path);
                save.MarkCleared("stage-1");
                save.AddDiscoveries("stage-1", new[] { new MapObjectId(3) }, new[] { new PassiveDiscoveryKey("raptor", "thorns") });
                save.AddDiscoveries("stage-1", new[] { new MapObjectId(3) }, new[] { new PassiveDiscoveryKey("raptor", "thorns") });
                save.RememberSelection(new[] { "lian", "clare" }, new[] { new System.Collections.Generic.KeyValuePair<string, int>("common-barrage", 2) });

                var loaded = new SaveStore(path);
                Assert.IsTrue(loaded.IsCleared("stage-1"));
                Assert.IsFalse(loaded.IsCleared("stage-2"));
                CollectionAssert.AreEqual(new[] { new MapObjectId(3) }, loaded.DiscoveredMapObjects("stage-1").ToArray(), "중복 없이");
                CollectionAssert.IsEmpty(loaded.DiscoveredMapObjects("stage-2"), "덫 발견은 스테이지별");
                CollectionAssert.AreEqual(new[] { new PassiveDiscoveryKey("raptor", "thorns") }, loaded.DiscoveredPassives().ToArray());
                CollectionAssert.AreEqual(new[] { "lian", "clare" }, loaded.LastParty.ToArray());
                Assert.AreEqual(2, loaded.LastCommonCount("common-barrage"));
                Assert.IsNull(loaded.LastCommonCount("nothing"));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void SaveStore_DeckSlots_RoundTrip_SelectedSlotBecomesLastDeck()
        {
            string path = Path.Combine(Path.GetTempPath(), $"projects-save-{System.Guid.NewGuid():N}.json");
            try
            {
                var save = new SaveStore(path);
                Assert.AreEqual(0, save.SelectedDeck);
                Assert.IsNull(save.DeckSlotCopies(0, "common-barrage"));

                var slots = Enumerable.Range(0, SaveStore.DeckSlotCount)
                    .Select(i => (IEnumerable<KeyValuePair<string, int>>)new[] { new KeyValuePair<string, int>("common-barrage", i % 4) })
                    .ToList();
                save.SaveDeckSlots(slots, 2);

                var loaded = new SaveStore(path);
                Assert.AreEqual(2, loaded.SelectedDeck);
                Assert.AreEqual(3, loaded.DeckSlotCopies(3, "common-barrage"));
                Assert.AreEqual(2, loaded.LastCommonCount("common-barrage"), "고른 슬롯 = 마지막 공용 덱");
                Assert.IsNull(loaded.DeckSlotCopies(1, "nothing"));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        /// <summary>도트 말 그림은 발목 사이가 피벗이다 (말 위치 = 칸 가운데 = 발). Project S > 아트 > 도트 피벗 메뉴가 맞춘다.</summary>
        [TestCase("Assets/Art/Characters/Lian/Lian_Board.png")]
        [TestCase("Assets/Art/Characters/Clare/Clare_Board.png")]
        [TestCase("Assets/Art/Characters/Ader/Ader_Board.png")]
        [TestCase("Assets/Art/Characters/Lian/Anim/Attack/00.png")]
        [TestCase("Assets/Art/Enemies/Mob1/Mob1_Front.png")]
        public void DotSprites_PivotNearFeet(string path)
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            Assert.IsNotNull(sprite, path);
            var pivot = new Vector2(sprite.pivot.x / sprite.rect.width, sprite.pivot.y / sprite.rect.height);
            Assert.Less(pivot.y, 0.3f, "피벗이 그림 아래쪽(발목)에 있어야 한다");
            Assert.Greater(pivot.y, 0f);
            Assert.That(pivot.x, Is.InRange(0.2f, 0.8f));
        }

        /// <summary>출전할 수 있는 캐릭터의 패시브마다 아이콘이 연결되어 있다 (Project S > 아트 > 데이터에 아트 연결).</summary>
        [Test]
        public void CharacterPassives_HaveIcons()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<GameCatalogAsset>("Assets/Data/GameCatalog.asset");
            Assert.IsNotNull(catalog);
            Assert.IsNotNull(catalog.UiSkin);
            foreach (var unit in catalog.Characters.Where(c => c != null))
            foreach (var passive in unit.PassiveIds)
                Assert.IsNotNull(catalog.UiSkin.PassiveIconOf(passive), $"{unit.DisplayName} 의 패시브 {passive} 아이콘");
        }

        [Test]
        public void AutoPlacements_InsideDeployZone_NoEnemyTiles_Distinct()
        {
            var stage = AssetDatabase.LoadAssetAtPath<StageDefinitionAsset>("Assets/Data/Stages/Stage1.asset");
            Assert.IsNotNull(stage);
            var placed = StageFlowController.AutoPlacements(stage, 3).ToList();
            Assert.AreEqual(3, placed.Count);
            Assert.AreEqual(3, placed.Distinct().Count());
            Assert.IsTrue(placed.All(stage.IsDeployable));
            Assert.IsFalse(placed.Any(p => stage.Enemies.Any(e => e.Coord == p)));
        }
    }
}
