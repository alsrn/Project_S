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
