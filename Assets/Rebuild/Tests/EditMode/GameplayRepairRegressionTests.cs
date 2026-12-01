using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Simulation;
using Team5.Rebuild.Session;
using System.Reflection;
using UnityEngine;

namespace Team5.Rebuild.Tests
{
    public sealed class GameplayRepairRegressionTests
    {
        private static Vector3 At(float x, float z = 0f) => new Vector3(x, .25f, z);
        private static MemberSpawnDefinition Captain() =>
            new MemberSpawnDefinition(1, 4, SquadCombatRules.Create(UnitRole.Captain));

        [TestCase(0)] [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)]
        [TestCase(5)] [TestCase(6)] [TestCase(7)] [TestCase(8)]
        public void HealerCoversEveryOtherSquadSlot(int healerSlot)
        {
            var members = Enumerable.Range(0, 9).Select(slot => new MemberSpawnDefinition(slot + 1, slot,
                SquadCombatRules.Create(slot == healerSlot ? UnitRole.Heal : UnitRole.Attack))).ToArray();
            var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(30) },
                Array.Empty<TowerDefinition>(), members));
            sim.EnableContinuousMovement(.96f, .2f);
            sim.Step(.02f);
            Assert.That(sim.Units.Count, Is.EqualTo(9));
            Assert.That(sim.TryApplyEnvironmentalDamage(At(0), 10f, 1f), Is.True);
            var before = sim.Units.ToDictionary(u => u.Id, u => u.Hp);
            var restored = new HashSet<int>();
            sim.UnitHealed += e => restored.Add(e.MemberId);
            for (var i = 0; i < 105; i++) sim.Step(.02f);
            Assert.That(restored.Count, Is.EqualTo(8));
            foreach (var unit in sim.Units)
            {
                Assert.That(SquadCombatRules.IsInHealingRange(healerSlot, unit.SlotId), Is.EqualTo(unit.SlotId != healerSlot));
                if (unit.SlotId == healerSlot) Assert.That(unit.Hp, Is.EqualTo(before[unit.Id]));
                else Assert.That(unit.Hp, Is.GreaterThan(before[unit.Id]));
            }
        }

        [TestCase(UnitRarity.Common, 1, .025f)]
        [TestCase(UnitRarity.Common, 7, .055f)]
        [TestCase(UnitRarity.Rare, 1, .04f)]
        [TestCase(UnitRarity.Rare, 8, .075f)]
        [TestCase(UnitRarity.Epic, 1, .06f)]
        [TestCase(UnitRarity.Epic, 9, .10f)]
        [TestCase(UnitRarity.Epic, 99, .10f)]
        public void HealingScalesWithRecipientMaxHp(UnitRarity rarity, int level, float fraction)
        {
            var healer = SquadCombatRules.Create(UnitRole.Heal, rarity, level);
            var members = new[] {
                new MemberSpawnDefinition(1, 0, healer),
                new MemberSpawnDefinition(2, 4, SquadCombatRules.Create(UnitRole.Sniper)),
                new MemberSpawnDefinition(3, 8, SquadCombatRules.Create(UnitRole.Tank, UnitRarity.Epic, 4))
            };
            var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(30) },
                Array.Empty<TowerDefinition>(), members));
            sim.EnableContinuousMovement(.96f, .2f);
            sim.Step(.02f);
            // Apply a large enough deficit to both allies, but do not kill the common sniper.
            Assert.That(sim.TryApplyEnvironmentalDamage(At(0), 10f, 2f), Is.True);
            // Give the high-HP tank a larger deficit to avoid overheal capping its expected amount.
            var tank = sim.Units.Single(u => u.Id == 3);
            Assert.That(sim.TryApplyEnvironmentalDamage(tank.Position, .25f, 15f), Is.True);
            var before = sim.Units.ToDictionary(u => u.Id, u => u.Hp);
            var events = new List<HealEvent>();
            sim.UnitHealed += e => events.Add(e);
            for (var i = 0; i < 105; i++) sim.Step(.02f);
            Assert.That(healer.HealFractionPerPulse, Is.EqualTo(fraction).Within(.00001f));
            Assert.That(events.Count, Is.EqualTo(2));
            foreach (var unit in sim.Units)
            {
                var expected = unit.Id == 1 ? 0f : Mathf.Min(unit.MaxHp - before[unit.Id], unit.MaxHp * fraction);
                Assert.That(unit.Hp - before[unit.Id], Is.EqualTo(expected).Within(.0001f));
            }
        }

        [Test]
        public void SessionDoesNotDefeatAfter120SimulationSeconds()
        {
            var host = new GameObject("Untimed stage regression");
            try
            {
                var session = host.AddComponent<BattleSession>();
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(30) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }));
                sim.EnableContinuousMovement(.96f, .2f);
                typeof(BattleSession).GetProperty(nameof(BattleSession.Simulation))
                    .GetSetMethod(true).Invoke(session, new object[] { sim });
                var lives = session.AttemptsRemaining;
                for (var i = 0; i < 1250; i++) session.Advance(.1f);
                Assert.That(sim.ElapsedTime, Is.GreaterThan(120));
                Assert.That(sim.Outcome, Is.EqualTo(BattleOutcome.Running));
                Assert.That(session.AttemptsRemaining, Is.EqualTo(lives));
                // Actual combat defeat is still possible.
                Assert.That(sim.TryApplyEnvironmentalDamage(At(0), 10f, 1000f), Is.True);
                Assert.That(sim.Outcome, Is.EqualTo(BattleOutcome.Defeat));
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void CaptainSummonDuringMovementJoinsExistingDestinationWithoutAnotherClick(bool compact)
        {
            var random = UnityEngine.Random.state;
            try
            {
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }, null, 6));
                sim.EnableContinuousMovement(.6f, .2f, compact);
                sim.Step(.02f);
                Assert.That(sim.RequestMovement(new MovementRequest(At(8))), Is.True);
                for (var i = 0; i < 100; i++) sim.Step(.02f);
                Assert.That(sim.IsSquadMoving, Is.True);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var backup = sim.Units.Single(u => u.Id != 1);
                var start = backup.Position;
                Assert.That(backup.Definition.Level, Is.EqualTo(6));
                Assert.That(sim.SquadDestination, Is.EqualTo(At(8)));
                for (var i = 0; i < 1500 && sim.IsSquadMoving; i++) sim.Step(.02f);
                Assert.That(sim.IsSquadMoving, Is.False);
                Assert.That(Vector3.Distance(backup.Position, start), Is.GreaterThan(2f));
                foreach (var unit in sim.Units)
                    Assert.That(Vector3.Distance(unit.Position, At(8) + unit.FormationOffset), Is.LessThan(.002f));
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void ReinforcementFollowsSharedPathThroughSingleCellDoor()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var cells = new List<Vector3Int>();
                for (var x = -3; x <= 12; x++) for (var z = -4; z <= 4; z++)
                    if (x != 3 || z == 0) cells.Add(new Vector3Int(x, 0, z));
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(0, -1) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }, cells));
                sim.EnableContinuousMovement(.48f, .2f, true);
                sim.Step(.02f);
                Assert.That(sim.RequestMovement(new MovementRequest(At(8))), Is.True);
                for (var i = 0; i < 50; i++) sim.Step(.02f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                for (var i = 0; i < 2500 && sim.IsSquadMoving; i++)
                {
                    sim.Step(.02f);
                    foreach (var unit in sim.Units)
                        if (Mathf.Abs(unit.Position.x - 3) < .69f)
                            Assert.That(Mathf.Abs(unit.Position.z), Is.LessThanOrEqualTo(.301f));
                }
                Assert.That(sim.IsSquadMoving, Is.False);
                foreach (var unit in sim.Units)
                    Assert.That(Vector3.Distance(unit.Position, At(8) + unit.FormationOffset), Is.LessThan(.002f));
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void CaptainSummonWhileIdleDoesNotStartAutoMarch()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }));
                sim.EnableContinuousMovement(.6f, .2f, true);
                sim.Step(.02f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var positions = sim.Units.Select(u => u.Position).ToArray();
                sim.Step(2f);
                Assert.That(sim.IsSquadMoving, Is.False);
                Assert.That(sim.Units.Select(u => u.Position).ToArray(), Is.EqualTo(positions));
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void CaptainSummonOnLegacyRouteInheritsProgressAndDoesNotWalkBackToSpawn()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(2), At(20) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }));
                sim.Step(5f);
                Assert.That(sim.Units[0].NextWaypoint, Is.EqualTo(2));
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var backup = sim.Units[1];
                Assert.That(backup.RouteProgress, Is.EqualTo(sim.Units[0].RouteProgress));
                Assert.That(backup.NextWaypoint, Is.EqualTo(2));
                var x = backup.Position.x;
                sim.Step(.2f);
                Assert.That(backup.Position.x, Is.GreaterThan(x));
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void CheckpointKeepsReinforcementPath()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }));
                sim.EnableContinuousMovement(.6f, .2f, true);
                sim.Step(.02f);
                Assert.That(sim.RequestMovement(new MovementRequest(At(6))), Is.True);
                sim.Step(1f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var restored = sim.CaptureCheckpoint().Restore();
                for (var i = 0; i < 1200 && restored.IsSquadMoving; i++) restored.Step(.02f);
                Assert.That(restored.IsSquadMoving, Is.False);
                foreach (var unit in restored.Units)
                    Assert.That(Vector3.Distance(unit.Position, At(6) + unit.FormationOffset), Is.LessThan(.002f));
            }
            finally { UnityEngine.Random.state = random; }
        }

        [TestCase(11)] [TestCase(29)] [TestCase(101)]
        public void CaptainBackupsExpireWithoutChangingOwnedCardsOrCombatTotals(int seed)
        {
            var random = UnityEngine.Random.state;
            try
            {
                UnityEngine.Random.InitState(seed);
                var preparation = new SquadPreparation(new[] { Captain() });
                Assert.That(preparation.TryAssign(1, 4), Is.True);
                var deployment = preparation.CaptureDeployment();
                var definition = new BattleDefinition(new[] { At(0), At(8) },
                    Array.Empty<TowerDefinition>(), deployment, summonTier: 3);
                var sim = new BattleSimulation(definition);
                sim.EnableContinuousMovement(.86f, .18f, false, true);
                sim.Step(.02f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                for (var i = 0; i < 200; i++) sim.Step(.1f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var backup = sim.Units.Where(u => u.IsCaptainReinforcement).ToArray();
                Assert.That(backup.Length, Is.EqualTo(2));
                Assert.That(backup.All(u => u.IsBattleOnly && u.IsPresentOnBattlefield), Is.True);
                Assert.That(preparation.Members.Count, Is.EqualTo(1));
                Assert.That(sim.PlannedMembers.Count, Is.EqualTo(1));
                Assert.That(sim.RequestMovement(new MovementRequest(At(8))), Is.True);
                for (var i = 0; i < 2000 && sim.Outcome == BattleOutcome.Running; i++) sim.Step(.02f);
                Assert.That(sim.Outcome, Is.EqualTo(BattleOutcome.Victory));
                Assert.That(backup.All(u => u.IsRetired && !u.IsAlive && !u.IsPresentOnBattlefield), Is.True);
                Assert.That(sim.Units.Any(u => u.IsCaptainReinforcement), Is.False);
                Assert.That(sim.RetiredUnits.Count, Is.EqualTo(2));
                Assert.That(sim.KilledCount, Is.Zero, "expiration is not a death");
                Assert.That(sim.SpawnedCount, Is.EqualTo(3), "preserve final analytics");
                Assert.That(sim.GetMemberAtSlot(backup[0].SlotId), Is.Null);
                var next = new BattleSimulation(new BattleDefinition(new[] { At(0), At(8) },
                    Array.Empty<TowerDefinition>(), preparation.CaptureDeployment()));
                next.EnableContinuousMovement(.86f, .18f, false, true); next.Step(.02f);
                Assert.That(next.Units.Count, Is.EqualTo(1));
                Assert.That(next.Units.Any(u => u.IsCaptainReinforcement), Is.False);
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void ReinforcementIdCannotAliasDelayedOwnedMemberAndCheckpointKeepsOrigin()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var members = new[] { Captain(), new MemberSpawnDefinition(1000001, 8,
                    SquadCombatRules.Create(UnitRole.Tank), 1f) };
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                    Array.Empty<TowerDefinition>(), members));
                sim.EnableContinuousMovement(.86f, .18f, false, true); sim.Step(.02f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var backup = sim.Units.Single(u => u.IsCaptainReinforcement);
                Assert.That(backup.Id, Is.Not.EqualTo(1000001));
                Assert.That(backup.SlotId, Is.Not.EqualTo(8));
                var restored = sim.CaptureCheckpoint().Restore();
                sim.CloseForReplacement();
                Assert.That(backup.IsRetired, Is.True);
                Assert.That(sim.Units.Any(u => u.IsCaptainReinforcement), Is.False);
                Assert.That(sim.AliveCount, Is.EqualTo(1));
                var time = sim.ElapsedTime; sim.Step(1f);
                Assert.That(sim.ElapsedTime, Is.EqualTo(time));
                Assert.That(sim.RequestMovement(new MovementRequest(At(4))), Is.False);
                Assert.That(restored.Units.Single(u => u.IsCaptainReinforcement).IsRetired, Is.False);
                for (var i = 0; i < 60; i++) restored.Step(.02f);
                Assert.That(restored.Units.Select(u => u.Id).Distinct().Count(), Is.EqualTo(3));
                Assert.That(restored.Units.Single(u => u.Id == 1000001).IsBattleOnly, Is.False);
            }
            finally { UnityEngine.Random.state = random; }
        }

        [TestCase(false)] [TestCase(true)]
        public void BackupRetirementIsPhysicalAndIdempotentOnDefeatOrReplacement(bool defeat)
        {
            var random = UnityEngine.Random.state;
            try
            {
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                    Array.Empty<TowerDefinition>(), new[] { Captain(), new MemberSpawnDefinition(2, 8,
                        SquadCombatRules.Create(UnitRole.Attack)) }));
                sim.EnableContinuousMovement(.86f, .18f, false, true); sim.Step(.02f);
                Assert.That(sim.Units.Count(u => u.IsBattleOnly), Is.Zero);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var backup = sim.Units.Single(u => u.IsCaptainReinforcement);
                var retired = new List<int>();
                sim.UnitRetired += e => { retired.Add(e.UnitId); Assert.That(sim.Units.Any(u => u.IsCaptainReinforcement), Is.False); };
                if (defeat) sim.ForceTimeLimitDefeat(); else sim.CloseForReplacement();
                sim.CloseForReplacement();
                Assert.That(retired, Is.EqualTo(new[] { backup.Id }));
                Assert.That(sim.RetiredUnits.Single(), Is.SameAs(backup));
                Assert.That(sim.Units.Count, Is.EqualTo(2), "Only the two owned soldiers remain.");
                Assert.That(sim.AliveCount, Is.EqualTo(2));
                Assert.That(sim.KilledCount, Is.Zero);
                Assert.That(sim.SpawnedCount, Is.EqualTo(3));
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.False);
            }
            finally { UnityEngine.Random.state = random; }
        }

        [TestCase(false)] [TestCase(true)]
        public void FourOwnedCardsStartAllThreeWavesWithExactlyFourSoldiers(bool continuousMovement)
        {
            var random = UnityEngine.Random.state;
            try
            {
                var owned = new[] { Captain(),
                    new MemberSpawnDefinition(2, 3, SquadCombatRules.Create(UnitRole.Attack)),
                    new MemberSpawnDefinition(3, 5, SquadCombatRules.Create(UnitRole.Tank)),
                    new MemberSpawnDefinition(4, 7, SquadCombatRules.Create(UnitRole.Heal)) };
                var prep = new SquadPreparation(owned);
                foreach (var member in owned) Assert.That(prep.TryAssign(member.MemberId, member.SlotId), Is.True);
                for (var wave = 1; wave <= 3; wave++)
                {
                    var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                        Array.Empty<TowerDefinition>(), prep.CaptureDeployment()));
                    if (continuousMovement) sim.EnableContinuousMovement(.86f, .18f, false, true);
                    sim.Step(.02f);
                    Assert.That(sim.SpawnedCount, Is.EqualTo(4), "Wave " + wave);
                    Assert.That(sim.AliveCount, Is.EqualTo(4));
                    Assert.That(sim.Units.Select(u => u.Id), Is.EquivalentTo(owned.Select(m => m.MemberId)));
                    Assert.That(sim.Units.Count(u => u.Role == UnitRole.Attack), Is.EqualTo(1));
                    Assert.That(sim.Units.Any(u => u.IsBattleOnly), Is.False);
                    if (wave < 3)
                    {
                        Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                        Assert.That(sim.AliveCount, Is.EqualTo(5));
                        Assert.That(sim.Units.Count(u => u.IsCaptainReinforcement), Is.EqualTo(1));
                        sim.CloseForReplacement();
                        Assert.That(sim.Units.Count, Is.EqualTo(4));
                        Assert.That(sim.RetiredUnits.Count, Is.EqualTo(1));
                        Assert.That(prep.CaptureDeployment().Count, Is.EqualTo(4));
                    }
                }
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void DeadBackupAndLivingBackupAreBothRemovedWithoutExtraDeathEvents()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }));
                sim.EnableContinuousMovement(.86f, .18f, false, true); sim.Step(.02f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var first = sim.Units.Single(u => u.IsCaptainReinforcement);
                var deaths = 0; sim.UnitDied += e => deaths++;
                Assert.That(sim.TryApplyEnvironmentalDamage(first.Position, .1f, 100000f), Is.True);
                Assert.That(first.LifeState, Is.EqualTo(UnitLifeState.Dead));
                for (var i = 0; i < 200; i++) sim.Step(.1f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                Assert.That(sim.Units.Count(u => u.IsCaptainReinforcement), Is.EqualTo(2));
                sim.ForceTimeLimitDefeat();
                Assert.That(sim.Units.Count, Is.EqualTo(1));
                Assert.That(sim.RetiredUnits.Count, Is.EqualTo(2));
                Assert.That(sim.RetiredUnits.Count(u => u.LifeState == UnitLifeState.Dead), Is.EqualTo(1));
                Assert.That(sim.KilledCount, Is.EqualTo(1));
                Assert.That(deaths, Is.EqualTo(1));
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void AutomaticRouteVictoryAlsoRemovesCaptainBackupsBeforeBattleEnded()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                    Array.Empty<TowerDefinition>(), new[] { Captain() }));
                sim.Step(.02f);
                Assert.That(sim.TryUseLegendarySkill(1, At(0)), Is.True);
                var backup = sim.Units.Single(u => u.IsCaptainReinforcement);
                var ended = 0;
                sim.BattleEnded += e =>
                {
                    ended++;
                    Assert.That(sim.Units.Any(u => u.IsCaptainReinforcement), Is.False);
                    Assert.That(backup.IsRetired, Is.True);
                };
                for (var i = 0; i < 3000 && sim.Outcome == BattleOutcome.Running; i++) sim.Step(.02f);
                Assert.That(sim.Outcome, Is.EqualTo(BattleOutcome.Victory));
                Assert.That(ended, Is.EqualTo(1));
                Assert.That(sim.RetiredUnits.Single(), Is.SameAs(backup));
            }
            finally { UnityEngine.Random.state = random; }
        }

        [Test]
        public void CampaignAllyClearanceRejectsOverlappingDestinationsWithoutChangingObstacleRadius()
        {
            var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                Array.Empty<TowerDefinition>(), new[] { Captain(), new MemberSpawnDefinition(2, 5,
                    SquadCombatRules.Create(UnitRole.Tank)) }));
            sim.EnableContinuousMovement(.86f, .18f, false, true); sim.Step(.02f);
            var captain = sim.Units.Single(u => u.Id == 1);
            var tank = sim.Units.Single(u => u.Id == 2);
            Assert.That(captain.CollisionRadius, Is.EqualTo(.18f));
            var toward = (captain.Position - tank.Position).normalized;
            Assert.That(sim.RequestMovement(new MovementRequest(tank.Position + toward * .45f, captain.Id)), Is.False);
            Assert.That(sim.RequestMovement(new MovementRequest(tank.Position + toward * .65f, captain.Id)), Is.True);
            for (var i = 0; i < 100; i++)
            {
                sim.Step(.02f);
                Assert.That(Vector3.Distance(captain.Position, tank.Position), Is.GreaterThanOrEqualTo(.54f));
            }
            Assert.That(sim.IsSquadMoving, Is.False);
        }

        [Test]
        public void LobberPlacementRejectsOutOfReachRearPositionAndUsesNearerSide()
        {
            var sites = new MinionSites();
            sites.AddHost(new Vector2Int(5, 7), At(5, 7));
            sites.AddHost(new Vector2Int(5, 5), At(5, 5));
            var tower = new TowerDefinition(1, At(5, 6), 8f, 1f, 1f, TargetRule.Nearest);
            var placements = MinionPlanner.Plan(new[] { At(0), At(5), At(10) }, new[] { tower }, 3, sites);
            Assert.That(placements.Count, Is.EqualTo(1));
            Assert.That(placements[0].Cells.Single(), Is.EqualTo(At(5, 5)));
        }

        [Test]
        public void InvalidEnvironmentalDamageCannotCorruptUnitHealth()
        {
            var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                Array.Empty<TowerDefinition>(), new[] { Captain() }));
            sim.EnableContinuousMovement(); sim.Step(.02f);
            var hp = sim.Units[0].Hp;
            Assert.That(sim.TryApplyEnvironmentalDamage(At(0), float.NaN, 1f), Is.False);
            Assert.That(sim.TryApplyEnvironmentalDamage(At(0), 1f, float.NaN), Is.False);
            Assert.That(sim.TryApplyEnvironmentalDamage(new Vector3(float.NaN, 0, 0), 1f, 1f), Is.False);
            Assert.That(sim.Units[0].Hp, Is.EqualTo(hp));
        }

        [Test]
        public void EnvironmentalDamageUsesCorrectBattleObjectiveWhenLastUnitDies()
        {
            var sim = new BattleSimulation(new BattleDefinition(new[] { At(0), At(20) },
                Array.Empty<TowerDefinition>(), new UnitDefinition(1f, 1f), 1, 1f, 1));
            sim.Step(.02f);
            Assert.That(sim.TryApplyEnvironmentalDamage(sim.Units[0].Position, 1f, 10f), Is.True);
            Assert.That(sim.Outcome, Is.EqualTo(BattleOutcome.Victory));
        }
    }
}
