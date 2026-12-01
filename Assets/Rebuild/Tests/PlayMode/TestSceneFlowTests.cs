using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Team5.Rebuild.Presentation;
using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using Team5.Rebuild.World;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Team5.Rebuild.Tests
{
    public sealed class TestSceneFlowTests
    {
        private static IEnumerator WaitForScene(string path)
        {
            for (var frame = 0; frame < 600 && SceneManager.GetActiveScene().path != path; frame++) yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(path));
            yield return null;
        }

        private static IEnumerator OpenTestPreparation()
        {
            yield return SceneManager.LoadSceneAsync(BattleSceneFlow.TestStartScene);
            yield return null;
            Object.FindFirstObjectByType<Button>().onClick.Invoke();
            yield return WaitForScene(BattleSceneFlow.TestUpdateScene);
        }

        [UnityTearDown]
        public IEnumerator Close()
        {
            foreach (var flow in Object.FindObjectsByType<BattleSceneFlow>(FindObjectsSortMode.None)) Object.Destroy(flow.gameObject);
            yield return null;
            yield return SceneManager.LoadSceneAsync(BattleSceneFlow.StartScene);
            yield return null;
        }

        [UnityTest]
        public IEnumerator CaptainBackupViewsExpireAndDoNotAppearInNextWaveOrRestart()
        {
            BattleSceneFlow.BeginRun();
            yield return WaitForScene(BattleSceneFlow.BattleScene);
            var session = Object.FindFirstObjectByType<BattleSession>();
            session.enabled = false;
            var sim = session.Simulation;
            sim.SetPaused(false);
            if (sim.SpawnedCount == 0) sim.Step(.02f);
            var captain = sim.Units.Single(u => u.Role == UnitRole.Captain);
            Assert.That(sim.TryUseLegendarySkill(captain.Id, captain.Position), Is.True);
            var backup = sim.Units.Single(u => u.IsCaptainReinforcement);
            var presentation = Object.FindFirstObjectByType<BattlePresentation>();
            Assert.That(presentation.TryGetView(backup.Id, out var oldView), Is.True);
            // Exercise real end callbacks, without relying on the tutorial's combat balance.
            typeof(BattleSimulation).GetMethod("End", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(sim, new object[] { BattleOutcome.Victory });
            Assert.That(backup.IsRetired, Is.True);
            Assert.That(sim.Units.Any(u => u.IsCaptainReinforcement), Is.False);
            Assert.That(presentation.TryGetView(backup.Id, out _), Is.False);
            Assert.That(oldView.gameObject.activeSelf, Is.False);
            yield return WaitForScene(BattleSceneFlow.SettlementScene);
            BattleSceneFlow.ContinueToUpgrade();
            yield return WaitForScene(BattleSceneFlow.UpgradeScene);
            var prep = Object.FindFirstObjectByType<LegacyUpgradeScene>().Preparation;
            Assert.That(prep.Members.Any(m => m.MemberId == backup.Id), Is.False);
            var ownedCaptain = prep.Members.Single(m => m.Unit.Role == UnitRole.Captain);
            Assert.That(prep.TryAssign(ownedCaptain.MemberId, 4), Is.True);
            BattleSceneFlow.StartPreparedBattle(prep);
            yield return WaitForScene(BattleSceneFlow.LevelTwoScene);
            session = Object.FindFirstObjectByType<BattleSession>();
            session.enabled = false;
            sim = session.Simulation;
            sim.SetPaused(false);
            if (sim.SpawnedCount == 0) sim.Step(.02f);
            Assert.That(sim.PlannedMembers.Count, Is.EqualTo(1));
            Assert.That(sim.Units.Any(u => u.IsCaptainReinforcement), Is.False);
            Assert.That(oldView == null, Is.True);
            captain = sim.Units.Single(u => u.Role == UnitRole.Captain);
            Assert.That(sim.TryUseLegendarySkill(captain.Id, captain.Position), Is.True);
            backup = sim.Units.Single(u => u.IsCaptainReinforcement);
            presentation = Object.FindFirstObjectByType<BattlePresentation>();
            Assert.That(presentation.TryGetView(backup.Id, out var retryView), Is.True);
            session.StartBattle();
            Assert.That(sim.IsClosed, Is.True);
            Assert.That(backup.IsRetired, Is.True);
            Assert.That(sim.Units.Any(u => u.IsCaptainReinforcement), Is.False);
            Assert.That(retryView.gameObject.activeSelf, Is.False);
            session.Simulation.Step(.02f);
            Assert.That(session.Simulation.Units.Any(u => u.IsCaptainReinforcement), Is.False);
            Assert.That(presentation.ViewCount, Is.EqualTo(1));
            yield return null;
            Assert.That(retryView == null, Is.True);
            Assert.That(presentation.GetComponentsInChildren<UnitView>(true).Length, Is.EqualTo(1));

            // Reproduce four deployed cards entering the real third campaign wave.
            typeof(BattleSimulation).GetMethod("End", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(session.Simulation, new object[] { BattleOutcome.Victory });
            yield return WaitForScene(BattleSceneFlow.SettlementScene);
            BattleSceneFlow.ContinueToUpgrade();
            yield return WaitForScene(BattleSceneFlow.UpgradeScene);
            prep = Object.FindFirstObjectByType<LegacyUpgradeScene>().Preparation;
            foreach (var role in new[] { UnitRole.Attack, UnitRole.Tank, UnitRole.Heal })
                Assert.That(prep.TryAddRewardMember(role), Is.True);
            Assert.That(prep.TryAssign(prep.Members.Last(m => m.Unit.Role == UnitRole.Attack).MemberId, 3), Is.True);
            Assert.That(prep.TryAssign(prep.Members.Last(m => m.Unit.Role == UnitRole.Tank).MemberId, 5), Is.True);
            Assert.That(prep.TryAssign(prep.Members.Last(m => m.Unit.Role == UnitRole.Heal).MemberId, 7), Is.True);
            var expectedIds = prep.CaptureDeployment().Select(m => m.MemberId).ToArray();
            Assert.That(expectedIds.Length, Is.EqualTo(4));
            BattleSceneFlow.StartPreparedBattle(prep);
            yield return WaitForScene(BattleSceneFlow.LevelThreeScene);
            session = Object.FindFirstObjectByType<BattleSession>();
            session.enabled = false;
            sim = session.Simulation;
            sim.SetPaused(false);
            if (sim.SpawnedCount == 0) sim.Step(.02f);
            presentation = Object.FindFirstObjectByType<BattlePresentation>();
            Assert.That(sim.Units.Select(u => u.Id), Is.EquivalentTo(expectedIds));
            Assert.That(sim.SpawnedCount, Is.EqualTo(4));
            Assert.That(sim.Units.Count(u => u.Role == UnitRole.Attack), Is.EqualTo(1));
            Assert.That(sim.Units.Any(u => u.IsBattleOnly), Is.False);
            Assert.That(presentation.ViewCount, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator FirstUpgradeGuidesSummonBeforeDeploymentAndWaitsForIntroduction()
        {
            BattleSceneFlow.BeginRun();
            yield return WaitForScene(BattleSceneFlow.BattleScene);
            Object.FindFirstObjectByType<BattleSession>().enabled = false;
            typeof(BattleSceneFlow).GetMethod("Settle", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(Object.FindFirstObjectByType<BattleSceneFlow>(), new object[] { BattleOutcome.Victory });
            yield return WaitForScene(BattleSceneFlow.SettlementScene);
            BattleSceneFlow.ContinueToUpgrade();
            yield return WaitForScene(BattleSceneFlow.UpgradeScene);
            var upgrade = Object.FindFirstObjectByType<LegacyUpgradeScene>();
            Assert.That(GameObject.Find("First Summon Guide"), Is.Not.Null);
            Assert.That(upgrade.IsOverlayOpen, Is.True);
            Assert.That(upgrade.ClaimCardButton.interactable, Is.True);
            Assert.That(upgrade.CanStartWave, Is.False);
            Assert.That(upgrade.TryPlaceMember(upgrade.Preparation.Members[0].MemberId, null), Is.False);
            upgrade.OpenNextLevelPreview();
            Assert.That(Object.FindFirstObjectByType<LegacyNextLevelPreview>(), Is.Null);
            Assert.That(Object.FindFirstObjectByType<CaptainGuide>(), Is.Null);
            Assert.That(Object.FindFirstObjectByType<StartWaveNotice>(), Is.Null);

            upgrade.ClaimCardButton.onClick.Invoke();
            yield return null;
            Assert.That(GameObject.Find("First Summon Guide"), Is.Null);
            Assert.That(upgrade.Preparation.FirstSummonPromptCompleted, Is.True);
            var cancelOffer = Object.FindFirstObjectByType<LegacyClaimCardOverlay>();
            var goldBeforeCancel = BattleSceneFlow.GoldBalance;
            var membersBeforeCancel = upgrade.Preparation.Members.Count;
            cancelOffer.transform.Find("Cancel").GetComponent<Button>().onClick.Invoke();
            yield return null;
            Assert.That(Object.FindFirstObjectByType<CaptainGuide>(), Is.Not.Null, "Cancel also starts deployment guidance.");
            Assert.That(Object.FindFirstObjectByType<StartWaveNotice>(), Is.Not.Null);
            Assert.That(BattleSceneFlow.GoldBalance, Is.EqualTo(goldBeforeCancel));
            Assert.That(upgrade.Preparation.Members.Count, Is.EqualTo(membersBeforeCancel));

            upgrade.ClaimCardButton.onClick.Invoke();
            yield return null;
            var offer = Object.FindFirstObjectByType<LegacyClaimCardOverlay>();
            System.Array.Find(offer.GetComponentsInChildren<Button>(), b => b.name == "Summon Option 0").onClick.Invoke();
            yield return null;
            var introduction = GameObject.Find("New Unit Introduction");
            Assert.That(introduction, Is.Not.Null);
            Assert.That(upgrade.IsOverlayOpen, Is.True);
            Assert.That(upgrade.CanStartWave, Is.False);
            introduction.transform.Find("Panel/Got It").GetComponent<Button>().onClick.Invoke();
            yield return null;
            Assert.That(upgrade.IsOverlayOpen, Is.False);
            Assert.That(Object.FindFirstObjectByType<CaptainGuide>(), Is.Not.Null);
            Assert.That(Object.FindFirstObjectByType<StartWaveNotice>(), Is.Not.Null);
            Assert.That(Object.FindObjectsByType<CaptainGuide>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
            Assert.That(Object.FindObjectsByType<StartWaveNotice>(FindObjectsSortMode.None).Length, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator TestTitlePreparationAndEmptyLevelStaySeparateFromCampaign()
        {
            yield return OpenTestPreparation();
            Assert.That(BattleSceneFlow.IsTestRun, Is.True);
            Assert.That(BattleSceneFlow.HasUnlimitedGold, Is.True);
            Assert.That(BattleSceneFlow.NextBattleScenePath, Is.EqualTo(BattleSceneFlow.TestLevelScene));
            var preparation = Object.FindFirstObjectByType<LegacyUpgradeScene>();
            Assert.That(preparation.GoldLabel.text, Does.Contain("UNLIMITED"));
            var gold = BattleSceneFlow.GoldBalance;
            Assert.That(BattleSceneFlow.TrySpendGold(int.MaxValue), Is.True);
            Assert.That(BattleSceneFlow.TrySpendGold(int.MaxValue), Is.True);
            Assert.That(BattleSceneFlow.GoldBalance, Is.EqualTo(gold));
            var member = preparation.Preparation.Members[0];
            Assert.That(preparation.Preparation.TryAssign(member.MemberId, 4), Is.True);
            preparation.StartWave();
            yield return WaitForScene(BattleSceneFlow.TestLevelScene);
            var session = Object.FindFirstObjectByType<BattleSession>();
            var tools = session.GetComponent<TestLevelControls>();
            Assert.That(session.Grid.SceneCells, Is.Empty);
            Assert.That(session.Route.Cells, Is.Empty);
            Assert.That(session.Towers, Is.Empty);
            Assert.That(session.Simulation, Is.Null);
            Assert.That(tools.ConfigurationMessage, Does.Contain("Map not configured"));
            Assert.That(BattleSceneFlow.CompletedLevelNumber, Is.Zero);
            BattleSceneFlow.ContinueToUpgrade();
            yield return WaitForScene(BattleSceneFlow.TestUpdateScene);
            Assert.That(Object.FindFirstObjectByType<LegacyUpgradeScene>().Preparation.MemberAtSlot(4), Is.EqualTo(member.MemberId));
            Assert.That(BattleSceneFlow.SceneForLevel(4), Is.EqualTo(BattleSceneFlow.LevelFourScene));
        }

        [UnityTest]
        public IEnumerator TestPreparationUsesNewSummonOverlayAndUnlimitedWallet()
        {
            yield return OpenTestPreparation();
            var preparation = Object.FindFirstObjectByType<LegacyUpgradeScene>();
            var count = preparation.Preparation.Members.Count;
            var price = BattleSceneFlow.CardShop.NextPrice;
            preparation.OpenClaimCards();
            yield return null;
            var overlay = Object.FindFirstObjectByType<LegacyClaimCardOverlay>();
            Assert.That(overlay, Is.Not.Null);
            var choices = overlay.GetComponentsInChildren<Button>();
            Assert.That(System.Array.FindAll(choices, button => button.name.StartsWith("Summon Option ")).Length, Is.EqualTo(3));
            Assert.That(System.Array.Exists(overlay.GetComponentsInChildren<TMPro.TMP_Text>(), label => label.text.Contains("UNLIMITED")), Is.True);
            var selected = BattleSceneFlow.CardShop.BeginOffer()[0];
            System.Array.Find(choices, button => button.name == "Summon Option 0").onClick.Invoke();
            yield return null;
            Assert.That(preparation.Preparation.Members.Count, Is.EqualTo(count + 1));
            Assert.That(preparation.Preparation.Members[count].Unit, Is.SameAs(selected));
            Assert.That(BattleSceneFlow.GoldBalance, Is.EqualTo(int.MaxValue));
            Assert.That(BattleSceneFlow.CardShop.NextPrice, Is.EqualTo(price + Resources.Load<GameEconomySettings>("RebuildEconomy").SummonCostIncreasePerPull));
            Assert.That(BattleSceneFlow.HighestClearedLevel, Is.Zero);
        }

        [UnityTest]
        public IEnumerator CampaignVictoriesKeepNewRewardsAndAdvanceSummonPool()
        {
            BattleSceneFlow.BeginRun();
            yield return WaitForScene(BattleSceneFlow.BattleScene);
            var settings = Resources.Load<GameEconomySettings>("RebuildEconomy");
            var expectedGold = settings.StartingGold;
            for (var level = 1; level <= 2; level++)
            {
                var session = Object.FindFirstObjectByType<BattleSession>();
                session.enabled = false;
                // Exercise the scene-flow victory handler without changing the combat system.
                typeof(BattleSceneFlow).GetMethod("Settle", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(Object.FindFirstObjectByType<BattleSceneFlow>(), new object[] { BattleOutcome.Victory });
                yield return WaitForScene(BattleSceneFlow.SettlementScene);
                expectedGold += settings.GetStageClearGold(level);
                Assert.That(BattleSceneFlow.IsTestRun, Is.False);
                Assert.That(BattleSceneFlow.HasUnlimitedGold, Is.False);
                Assert.That(BattleSceneFlow.GoldBalance, Is.EqualTo(expectedGold));
                Assert.That(BattleSceneFlow.LastRewardGold, Is.EqualTo(settings.GetStageClearGold(level)));
                Assert.That(BattleSceneFlow.HighestClearedLevel, Is.EqualTo(level));
                Assert.That(BattleSceneFlow.NextBattleLevelNumber, Is.EqualTo(level + 1));
                BattleSceneFlow.ContinueToUpgrade();
                yield return WaitForScene(BattleSceneFlow.UpgradeScene);
                Assert.That(BattleSceneFlow.CardShop.HighestStageCleared, Is.EqualTo(level));
                if (level == 2)
                {
                    Assert.That(BattleSceneFlow.CardShop.GetRarityWeights(), Is.EqualTo((50, 35, 15, 0)));
                    break;
                }
                var preparation = Object.FindFirstObjectByType<LegacyUpgradeScene>();
                var member = preparation.Preparation.Members[0];
                Assert.That(preparation.Preparation.TryAssign(member.MemberId, 4), Is.True);
                preparation.StartWave();
                yield return WaitForScene(BattleSceneFlow.LevelTwoScene);
            }
        }

        [UnityTest]
        public IEnumerator CampaignLivesResetOnlyOnLevelAdvanceAndRecoveryHasNoRewind()
        {
            BattleSceneFlow.BeginRun();
            yield return WaitForScene(BattleSceneFlow.BattleScene);
            var session = Object.FindFirstObjectByType<BattleSession>();
            var flow = Object.FindFirstObjectByType<BattleSceneFlow>();
            var settle = typeof(BattleSceneFlow).GetMethod("Settle", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(session.AttemptsRemaining, Is.EqualTo(3));
            session.Simulation.ForceTimeLimitDefeat();
            yield return null;
            Assert.That(session.AttemptsRemaining, Is.EqualTo(2));
            Assert.That(BattleSceneFlow.CurrentLevelLivesRemaining, Is.EqualTo(2));
            var recovery = Object.FindFirstObjectByType<LegacyLevelOneRecovery>();
            Assert.That(recovery, Is.Not.Null);
            var buttons = recovery.GetComponentsInChildren<Button>(true);
            Assert.That(System.Array.Exists(buttons, b => b.name == "Rewind"), Is.False);
            var restart = System.Array.Find(buttons, b => b.name == "Restart");
            Assert.That(restart, Is.Not.Null);
            var previousHandle = SceneManager.GetActiveScene().handle;
            restart.onClick.Invoke();
            for (var frame = 0; frame < 600 && SceneManager.GetActiveScene().handle == previousHandle; frame++) yield return null;
            Assert.That(SceneManager.GetActiveScene().handle, Is.Not.EqualTo(previousHandle));
            yield return WaitForScene(BattleSceneFlow.BattleScene);
            session = Object.FindFirstObjectByType<BattleSession>();
            Assert.That(session.AttemptsRemaining, Is.EqualTo(2));
            session.enabled = false;
            // The combat gate is separately tested in CaptainTrainingTests. Exercise settlement directly.
            settle.Invoke(flow, new object[] { BattleOutcome.Victory });
            yield return WaitForScene(BattleSceneFlow.SettlementScene);
            Assert.That(BattleSceneFlow.NextBattleLevelNumber, Is.EqualTo(2));
            Assert.That(BattleSceneFlow.CurrentLevelLivesRemaining, Is.EqualTo(3));
            // Load the same campaign scenes as the preparation UI, without testing summon UI here.
            yield return SceneManager.LoadSceneAsync(BattleSceneFlow.LevelTwoScene);
            yield return WaitForScene(BattleSceneFlow.LevelTwoScene);
            session = Object.FindFirstObjectByType<BattleSession>();
            Assert.That(session.AttemptsRemaining, Is.EqualTo(3));
            session.Simulation.ForceTimeLimitDefeat();
            yield return WaitForScene(BattleSceneFlow.SettlementScene);
            Assert.That(BattleSceneFlow.NextBattleLevelNumber, Is.EqualTo(2));
            Assert.That(BattleSceneFlow.CurrentLevelLivesRemaining, Is.EqualTo(2));
            yield return SceneManager.LoadSceneAsync(BattleSceneFlow.LevelTwoScene);
            yield return WaitForScene(BattleSceneFlow.LevelTwoScene);
            session = Object.FindFirstObjectByType<BattleSession>();
            Assert.That(session.AttemptsRemaining, Is.EqualTo(2));
            session.enabled = false;
            settle.Invoke(flow, new object[] { BattleOutcome.Victory });
            yield return WaitForScene(BattleSceneFlow.SettlementScene);
            Assert.That(BattleSceneFlow.CurrentLevelLivesRemaining, Is.EqualTo(3));
            yield return SceneManager.LoadSceneAsync(BattleSceneFlow.LevelThreeScene);
            yield return WaitForScene(BattleSceneFlow.LevelThreeScene);
            Assert.That(Object.FindFirstObjectByType<BattleSession>().AttemptsRemaining, Is.EqualTo(3));
        }

        [UnityTest]
        public IEnumerator StartingCampaignAfterTestRestoresConfiguredFiniteGold()
        {
            yield return OpenTestPreparation();
            Assert.That(BattleSceneFlow.HasUnlimitedGold, Is.True);
            BattleSceneFlow.BeginRun();
            yield return WaitForScene(BattleSceneFlow.BattleScene);
            Assert.That(BattleSceneFlow.IsTestRun, Is.False);
            Assert.That(BattleSceneFlow.HasUnlimitedGold, Is.False);
            Assert.That(BattleSceneFlow.GoldBalance, Is.EqualTo(Resources.Load<GameEconomySettings>("RebuildEconomy").StartingGold));
        }

        [UnityTest]
        public IEnumerator CompletedTestDoesNotAwardCampaignRewardsOrLeaveTestLevel()
        {
            yield return OpenTestPreparation();
            var preparation = Object.FindFirstObjectByType<LegacyUpgradeScene>();
            var member = preparation.Preparation.Members[0];
            preparation.Preparation.TryAssign(member.MemberId, 4);
            preparation.StartWave();
            yield return WaitForScene(BattleSceneFlow.TestLevelScene);
            var session = Object.FindFirstObjectByType<BattleSession>();
            session.enabled = false;
            var gold = BattleSceneFlow.GoldBalance;
            var cells = new BattleCell[6, 3];
            // Temporary test fixtures only; the saved TestLevel remains completely empty.
            for (var x = 0; x < 6; x++)
            for (var z = 0; z < 3; z++)
            {
                var cell = new GameObject("Test Cell").AddComponent<BattleCell>();
                cell.transform.SetParent(session.Grid.transform, false);
                // BattleCell validates world coordinates; the user's saved rig may be offset.
                cell.transform.position = new Vector3(x, 0, z);
                typeof(BattleCell).GetField("kind", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(cell, x < 3 ? CellKind.Spawn : CellKind.Goal);
                cells[x, z] = cell;
            }
            typeof(SceneRoute).GetField("cells", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(session.Route, new System.Collections.Generic.List<BattleCell> { cells[1,1], cells[2,1], cells[3,1], cells[4,1] });
            Assert.That(session.ValidateConfiguration(), Is.Empty);
            Assert.That(session.GetComponent<TestLevelControls>().RestartTest(), Is.True);
            Assert.That(session.Simulation.Units.Count, Is.Zero);
            for (var tick = 0; tick < 1000 && session.Simulation.Outcome == BattleOutcome.Running; tick++) session.Advance(.02f);
            Assert.That(session.Simulation.Outcome, Is.EqualTo(BattleOutcome.Victory));
            Assert.That(session.Simulation.Units[0].MemberId, Is.EqualTo(member.MemberId));
            yield return null;
            yield return null;
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(BattleSceneFlow.TestLevelScene));
            Assert.That(BattleSceneFlow.GoldBalance, Is.EqualTo(gold));
            Assert.That(BattleSceneFlow.LastRewardGold, Is.Zero);
            Assert.That(BattleSceneFlow.HighestClearedLevel, Is.Zero);
            Assert.That(BattleSceneFlow.CompletedLevelNumber, Is.Zero);
            Assert.That(session.AttemptsRemaining, Is.EqualTo(BattleSession.DefaultLivesPerLevel));
            Assert.That(session.GetComponent<TestLevelControls>().RestartTest(), Is.True);
            Assert.That(session.Simulation.Outcome, Is.EqualTo(BattleOutcome.Running));
        }

        [UnityTest]
        public IEnumerator AllSevenCampaignPreviewsLoadAndCloseWithoutStartingBattle()
        {
            BattleSceneFlow.BeginRun();
            yield return WaitForScene(BattleSceneFlow.BattleScene);
            Object.FindFirstObjectByType<BattleSession>().enabled=false;
            var flow=Object.FindFirstObjectByType<BattleSceneFlow>();
            typeof(BattleSceneFlow).GetMethod("Settle",BindingFlags.NonPublic|BindingFlags.Instance)
                .Invoke(flow,new object[]{BattleOutcome.Victory});
            yield return WaitForScene(BattleSceneFlow.SettlementScene);
            BattleSceneFlow.ContinueToUpgrade();
            yield return WaitForScene(BattleSceneFlow.UpgradeScene);
            var upgrade=Object.FindFirstObjectByType<LegacyUpgradeScene>();
            var next=typeof(BattleSceneFlow).GetField("nextBattleLevelNumber",BindingFlags.NonPublic|BindingFlags.Instance);
            for(var level=1;level<=7;level++)
            {
                next.SetValue(flow,level);
                var path=BattleSceneFlow.SceneForLevel(level);
                var preview=LegacyNextLevelPreview.Open(upgrade);
                Assert.That(preview,Is.Not.Null,path);
                for(var frame=0;frame<600 && !preview.IsReady;frame++)yield return null;
                Assert.That(preview.IsReady,Is.True,path);
                Assert.That(preview.LoadedScene.path,Is.EqualTo(path));
                foreach(var root in preview.LoadedScene.GetRootGameObjects())
                {
                    var session=root.GetComponentInChildren<BattleSession>(true);
                    if(session!=null)Assert.That(session.Simulation,Is.Null,path);
                }
                preview.Close();
                for(var frame=0;frame<600 && preview!=null;frame++)yield return null;
                Assert.That(preview==null,Is.True,path);
                Assert.That(SceneManager.GetSceneByPath(path).isLoaded,Is.False,path);
            }
        }

        [UnityTest]
        public IEnumerator PreviewTargetsTestMapWithoutStartingItsToolsOrSimulation()
        {
            yield return OpenTestPreparation();
            var preparation = Object.FindFirstObjectByType<LegacyUpgradeScene>();
            preparation.OpenNextLevelPreview();
            var preview = Object.FindFirstObjectByType<LegacyNextLevelPreview>();
            Assert.That(preview, Is.Not.Null);
            for (var frame = 0; frame < 600 && !preview.LoadedScene.isLoaded; frame++) yield return null;
            Assert.That(preview.LoadedScene.path, Is.EqualTo(BattleSceneFlow.TestLevelScene));
            foreach (var root in preview.LoadedScene.GetRootGameObjects())
            {
                var session = root.GetComponentInChildren<BattleSession>(true);
                if (session == null) continue;
                Assert.That(session.Simulation, Is.Null);
                Assert.That(session.GetComponent<TestLevelControls>().ConfigurationMessage, Is.Null);
            }
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(BattleSceneFlow.TestUpdateScene));
            preview.Close();
            for (var frame = 0; frame < 600 && SceneManager.GetSceneByPath(BattleSceneFlow.TestLevelScene).isLoaded; frame++) yield return null;
            Assert.That(SceneManager.GetSceneByPath(BattleSceneFlow.TestLevelScene).isLoaded, Is.False);
            Assert.That(BattleSceneFlow.NextBattleScenePath, Is.EqualTo(BattleSceneFlow.TestLevelScene));
        }
    }
}
