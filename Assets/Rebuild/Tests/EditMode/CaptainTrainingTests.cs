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
        private static BattleSimulation Make(float damage=5f, bool training=true)
        {
            var cells=new List<Vector3Int>();
            for(int x=3;x<=24;x++)for(int z=3;z<=7;z++)cells.Add(new Vector3Int(x,0,z));
            var sim=new BattleSimulation(new BattleDefinition(new[]{At(5),At(22)},
                new[]{new TowerDefinition(1,At(13,2),8f,damage,1.1f,TargetRule.Nearest,maxHp:9f,area:AttackArea.Circle)},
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
        public void IgnoringTrainingTowerKillsCaptain()
        {
            var sim=Make();March(sim,At(22));
            Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Defeat));
            Assert.That(sim.Units.Single(u=>u.Role==UnitRole.Captain).IsAlive,Is.False);
        }
        [Test]
        public void CaptainSkillRemovesTrainingTowerRegardlessOfReinforcementRoll()
        {
            var sim=Make();Assert.That(sim.CaptainTrainingRequired,Is.True);
            Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
            Assert.That(sim.CaptainTrainingRequired,Is.False);
            Assert.That(sim.Towers[0].IsAlive,Is.False);
            sim=sim.CaptureCheckpoint().Restore();
            Assert.That(sim.CaptainTrainingRequired,Is.False);
            March(sim,At(22));Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Victory));
        }
        [Test]
        public void ReachingExitCannotBypassRequiredSkill()
        {
            var sim=Make(.001f);March(sim,At(22));
            Assert.That(sim.Outcome,Is.EqualTo(BattleOutcome.Running));
            Assert.That(sim.GoalHoldProgress,Is.Zero);
            Assert.That(sim.CaptainTrainingRequired,Is.True);
            Assert.That(sim.CaptureCheckpoint().Restore().CaptainTrainingRequired,Is.True);
        }
        [Test]
        public void TrainingStrikeDoesNotApplyToNormalCampaign()
        {
            var sim=Make(training:false);
            Assert.That(sim.TryUseLegendarySkill(110,At(5)),Is.True);
            Assert.That(sim.Towers[0].IsAlive,Is.True);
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
