using NUnit.Framework;
using Team5.Rebuild.Editor;
using Team5.Rebuild.Simulation;
using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Session;
using UnityEditor;
using UnityEditor.SceneManagement;
using System.Linq;
using UnityEngine;

namespace Team5.Rebuild.Tests
{
    public sealed class StageV3LayoutTests
    {
        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)]
        [TestCase(5)] [TestCase(6)] [TestCase(7)]
        public void AuthoredLevelHasAReachableFullSquadRoute(int stage)
        {
            var problems = ClickMoveStageInstaller.ValidateCatalogGeometry(stage);
            Assert.That(problems, Is.Empty, string.Join("\n", problems));
        }

        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)]
        [TestCase(5)] [TestCase(6)] [TestCase(7)]
        public void SavedCampaignMapCanBeCapturedWithHiddenCellRenderers(int stage)
        {
            var path=BattleSceneFlow.SceneForLevel(stage);
            Assert.That(EditorBuildSettings.scenes.Any(s=>s.enabled&&s.path==path),Is.True);
            var scene=EditorSceneManager.OpenPreviewScene(path);
            try
            {
                var data=NextMapData.Capture(scene);
                Assert.That(data.HasMap,Is.True,path);
                Assert.That(data.Towers.Count,Is.GreaterThan(0));
                Assert.That(data.Cells.size.x,Is.GreaterThan(5));
                Assert.That(data.Cells.size.z,Is.GreaterThan(5));
                foreach(var threat in data.Threats) Assert.That(threat.Radius,Is.GreaterThan(0));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase(1, new float[] { 5f })]
        [TestCase(2, new float[] { 2.3f, 2.8f })]
        [TestCase(3, new float[] { 2.3f, 2.85f, 2.85f })]
        [TestCase(4, new float[] { 2.95f, 3.7f, 3.7f })]
        [TestCase(5, new float[] { 2.5f, 3.65f, 3.65f, 4.6f })]
        [TestCase(6, new float[] { 4f, 5.1f, 5.1f, 6.2f })]
        [TestCase(7, new float[] { 4.5f, 4.5f, 5.65f, 5.65f, 6.8f })]
        public void SavedCampaignTowersHaveRebalancedDamageAndThreeLives(int stage, float[] expected)
        {
            var scene = EditorSceneManager.OpenPreviewScene(BattleSceneFlow.SceneForLevel(stage));
            try
            {
                var session = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BattleSession>(true)).Single();
                var towers = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Team5.Rebuild.World.BattleTower>(true)).Where(t => !t.IsWall).ToArray();
                Assert.That(towers.Select(t => t.Damage).OrderBy(d => d).ToArray(), Is.EqualTo(expected));
                var route = session.Route.CaptureTopCenters();
                Assert.That(towers.Select((t, i) => session.CaptureTowerDefinition(t, i + 1, route).Damage).OrderBy(d => d).ToArray(), Is.EqualTo(expected));
                Assert.That(session.AttemptsPerLevel, Is.EqualTo(3));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [TestCase(1, 75, 19, 3, 3)]
        [TestCase(2, 66, 26, 4, 4)]
        [TestCase(3, 58, 30, 7, 5)]
        [TestCase(4, 44, 39, 10, 7)]
        [TestCase(5, 35, 40, 15, 10)]
        [TestCase(6, 25, 42, 21, 12)]
        [TestCase(7, 15, 42, 28, 15)]
        public void SummonTierRarityWeightsStayCentralizedInSimulation(int tier,
            int common, int rare, int epic, int legendary)
        {
            var odds = SquadCombatRules.GetRarityWeightsForTier(tier);
            Assert.That(odds, Is.EqualTo((common, rare, epic, legendary)));
            Assert.That(odds.Item1 + odds.Item2 + odds.Item3 + odds.Item4, Is.EqualTo(100));
        }

        [Test]
        public void TowerShapesContainNoLegacySquareAsDefault()
        {
            Assert.That(SquadCombatRules.IsCircle(AttackArea.Circle), Is.True);
            Assert.That(SquadCombatRules.IsCone(AttackArea.ConePositiveZ), Is.True);
            Assert.That(SquadCombatRules.IsLaser(AttackArea.NegativeX), Is.True);
            Assert.That(SquadCombatRules.IsLaser(AttackArea.ConeNegativeZ), Is.False);
            Assert.That(SquadCombatRules.Contains(new Vector3(4, 0, 1), AttackArea.ConePositiveX, 5, .6f), Is.True);
            Assert.That(SquadCombatRules.Contains(new Vector3(-4, 0, 1), AttackArea.ConePositiveX, 5, .6f), Is.False);
        }
    }
}
