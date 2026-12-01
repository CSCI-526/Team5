using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Team5.Rebuild.Simulation;
using UnityEngine;

namespace Team5.Rebuild.Tests
{
    public sealed class CaptainTrainingTests
    {
        private static Vector3 At(float x,float z=5) => new Vector3(x,.25f,z);
        private static BattleSimulation Make(float damage=1.1f, bool training=true)
        {
            var cells=new List<Vector3Int>();
            for(int x=3;x<=24;x++)for(int z=3;z<=7;z++)cells.Add(new Vector3Int(x,0,z));
            var sim=new BattleSimulation(new BattleDefinition(new[]{At(5),At(22)},
                new[]{new TowerDefinition(1,At(13,2),5f,damage,1.8f,TargetRule.Nearest,maxHp:9f,area:AttackArea.Circle)},
                new[]{new MemberSpawnDefinition(110,4,SquadCombatRules.Create(UnitRole.Captain))},cells));
            sim.EnableContinuousMovement(.86f,.18f,false,true);
            if(training)sim.EnableCaptainTraining();
            sim.Step(.02f);return sim;
        }
        private static void March(BattleSimulation sim, Vector3 target)
        {
            Assert.That(sim.RequestMovement(new MovementRequest(target)),Is.True);
            for(int i=0;i<2500 && sim.Outcome==BattleOutcome.Running;i++)sim.Step(.02f);
        }
        [Test]
        public void MovingWithoutBackupStopsBattleClockButLeavesSkillAvailable()
        {
            var sim=Make();
            March(sim,At(22));
            Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Running));
            Assert.That(sim.CaptainTrainingAwaitingSkill,Is.True);
            Assert.That(sim.IsPaused,Is.False);
            Assert.That(sim.CanUseLegendarySkill(110),Is.True);
            Assert.That(sim.GoalHoldProgress,Is.Zero);
            var captain=sim.Units.Single(); var position=captain.Position; var elapsed=sim.ElapsedTime; var hp=captain.Hp;
            sim.Step(20f);
            Assert.That(sim.ElapsedTime,Is.EqualTo(elapsed));
            Assert.That(captain.Position,Is.EqualTo(position));
            Assert.That(captain.Hp,Is.EqualTo(hp));
            Assert.That(sim.Towers[0].Hp,Is.EqualTo(9f));
            Assert.That(sim.TryApplyEnvironmentalDamage(position, 5f, 100f), Is.False);
            Assert.That(sim.TryApplyEnvironmentalDamage(position, 5f, 100f, -1, 2f, 3, 1f), Is.False);
            Assert.That(captain.Hp, Is.EqualTo(hp));
        }
        [Test]
        public void HeldCastSummonsRealAllyAndResumesWithoutHarmingTower()
        {
            var sim=Make(); March(sim,At(22));
            sim=sim.CaptureCheckpoint().Restore();
            Assert.That(sim.CaptainTrainingAwaitingSkill,Is.True);
            Assert.That(sim.TryUseLegendarySkill(110,sim.Units[0].Position),Is.True);
            Assert.That(sim.AliveCount,Is.EqualTo(2));
            var attacker=sim.Units.Single(u=>u.Role!=UnitRole.Captain);
            Assert.That(attacker.Role,Is.EqualTo(UnitRole.Attack));
            Assert.That(attacker.Definition.Rarity,Is.EqualTo(UnitRarity.Common));
            Assert.That(attacker.Definition.Damage,Is.GreaterThan(0f));
            Assert.That(sim.CaptainTrainingRequired,Is.False);
            Assert.That(sim.CaptainTrainingAwaitingSkill,Is.False);
            Assert.That(sim.Towers[0].Hp,Is.EqualTo(9f));
            Assert.That(sim.TowersDestroyedCount,Is.Zero);
            Assert.That(sim.Units[0].SkillCooldownRemaining,Is.EqualTo(LegendarySkillRules.CaptainCooldown));
            var elapsed=sim.ElapsedTime;
            sim.Step(.02f);
            Assert.That(sim.ElapsedTime,Is.GreaterThan(elapsed));
            Assert.That(sim.IsSquadMoving,Is.True);
        }
        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)] [TestCase(5)] [TestCase(6)]
        public void EarlyCastSkipsHoldAndCanFinishWithRealCombat(int seed)
        {
            var randomState=Random.state;
            try
            {
                Random.InitState(seed);
                var sim=Make();
                Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
                Assert.That(sim.AliveCount,Is.EqualTo(2));
                Assert.That(sim.Units.Single(u=>u.Role!=UnitRole.Captain).Role,Is.EqualTo(UnitRole.Attack));
                Assert.That(sim.Towers[0].Hp,Is.EqualTo(9f));
                sim=sim.CaptureCheckpoint().Restore();
                Assert.That(sim.CaptainTrainingRequired,Is.False);
                March(sim,At(22));
                Assert.That(sim.CaptainTrainingAwaitingSkill,Is.False);
                Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Victory));
            }
            finally { Random.state=randomState; }
        }
        [Test]
        public void FailedOrPausedCastDoesNotCompleteLesson()
        {
            var sim=Make(); March(sim,At(22));
            Assert.That(sim.TryUseLegendarySkill(999,At(5)),Is.False);
            sim.SetPaused(true);
            Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.False);
            Assert.That(sim.CaptainTrainingRequired,Is.True);
            sim.SetPaused(false);
            Assert.That(sim.TryUseLegendarySkill(110,sim.Units[0].Position),Is.True);
            Assert.That(sim.IsBattleClockStopped,Is.False);
        }
        [Test]
        public void TakingTheSafeSideOfTheRoadCannotBypassSummon()
        {
            // Even a harmless tower must not allow a player to finish without Call Backup.
            var sim=Make(damage:.001f);
            Assert.That(sim.RequestMovement(new MovementRequest(At(22,6))),Is.True);
            for(int i=0;i<2500 && !sim.CaptainTrainingAwaitingSkill;i++)sim.Step(.02f);
            Assert.That(sim.CaptainTrainingAwaitingSkill,Is.True);
            Assert.That(sim.RequestMovement(new MovementRequest(At(22))),Is.True);
            sim.Step(30f);
            Assert.That(sim.IsSquadReadyToCapture,Is.False);
            Assert.That(sim.GoalHoldProgress,Is.Zero);
            Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Running));
            Assert.That(sim.TryUseLegendarySkill(110,sim.Units[0].Position),Is.True);
            March(sim,At(22));
            Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Victory));
        }
        [Test]
        public void RepeatTutorialSummonsAreAttackUnitsToo()
        {
            var sim=Make();
            Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
            for(int i=0;i<Mathf.CeilToInt(LegendarySkillRules.CaptainCooldown/.02f)+2;i++)sim.Step(.02f);
            Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
            Assert.That(sim.AliveCount,Is.EqualTo(3));
            Assert.That(sim.Units.Count(u=>u.Role==UnitRole.Attack),Is.EqualTo(2));
            Assert.That(sim.Towers[0].Hp,Is.EqualTo(9f));
        }
        [Test]
        public void NormalCampaignStillRollsMultipleRolesIncludingNonAttackers()
        {
            var randomState=Random.state;
            try
            {
                var roles=new HashSet<UnitRole>();
                for(int seed=1;seed<=32;seed++)
                {
                    Random.InitState(seed);
                    var sim=Make(training:false);
                    Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
                    roles.Add(sim.Units.Single(u=>u.Role!=UnitRole.Captain).Role);
                }
                Assert.That(roles.Count,Is.GreaterThan(1));
                Assert.That(roles.Contains(UnitRole.Tank)||roles.Contains(UnitRole.Heal),Is.True);
            }
            finally { Random.state=randomState; }
        }
        [Test]
        public void NewTrainingAttemptRequiresNewCast()
        {
            var sim=Make(); Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
            var retry=Make();
            Assert.That(retry.CaptainTrainingRequired,Is.True);
            Assert.That(retry.CaptainTrainingAwaitingSkill,Is.False);
        }
        [Test]
        public void NormalCampaignDoesNotHoldOrDamageTowerOnSummon()
        {
            var sim=Make(training:false);
            Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
            Assert.That(sim.Towers[0].Hp,Is.EqualTo(9f));
            March(sim,At(22));
            Assert.That(sim.CaptainTrainingAwaitingSkill,Is.False);
            Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Victory));
        }
        [TestCase(UnitRole.Captain,.05f)] [TestCase(UnitRole.Frostweaver,.025f)]
        [TestCase(UnitRole.Warcaller,.025f)] [TestCase(UnitRole.Aegis,.08f)]
        public void LegendaryDefenseStartsLowerAndIsCapped(UnitRole role,float expected)
        {
            Assert.That(SquadCombatRules.Create(role).Defense,Is.EqualTo(expected).Within(.0001f));
            Assert.That(SquadCombatRules.Create(role,level:100).Defense,Is.LessThanOrEqualTo(.15f));
        }
    }
}
