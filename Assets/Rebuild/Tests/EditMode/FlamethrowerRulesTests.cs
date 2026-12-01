using System.Linq;
using NUnit.Framework;
using Team5.Rebuild.Simulation;
using UnityEngine;

namespace Team5.Rebuild.Tests
{
    public sealed class FlamethrowerRulesTests
    {
        [Test]
        public void FlameConversionKeepsGeometryAndPreservesLaser()
        {
            var laser = new TowerDefinition(1, Vector3.zero, 6, 6, 3, TargetRule.Nearest, area: AttackArea.NegativeX, attackWidth: .5f);
            Assert.That(FlamethrowerRules.FromAuthoredCone(laser), Is.SameAs(laser));
            Assert.That(FlamethrowerRules.IsFlame(laser), Is.False);
            var cone = new TowerDefinition(2, Vector3.zero, 5, 2.3f, 2.35f, TargetRule.Nearest, maxHp: 14, area: AttackArea.ConeNegativeZ);
            var flame = FlamethrowerRules.FromAuthoredCone(cone);
            Assert.That(FlamethrowerRules.IsFlame(flame), Is.True);
            Assert.That(flame.Area, Is.EqualTo(cone.Area));
            Assert.That(flame.Range, Is.EqualTo(cone.Range));
            Assert.That(flame.MaxHp, Is.EqualTo(cone.MaxHp));
            Assert.That(flame.Damage/flame.AttackInterval, Is.EqualTo(cone.Damage/cone.AttackInterval*FlamethrowerRules.DamagePerSecondMultiplier).Within(.0001f));
            Assert.That(FlamethrowerRules.FromAuthoredCone(flame), Is.SameAs(flame));
        }

        [Test]
        public void FlameHitsEveryUnitInConeImmediatelyAndNotOutside()
        {
            var tower = new TowerDefinition(1, new Vector3(0,0,3), 3.5f, .5f, .35f, TargetRule.Nearest,
                area: AttackArea.ConeNegativeZ, isAoe: true);
            var tank = new UnitDefinition(10, .1f, UnitRole.Tank);
            var slots = new[]{3,4,5,1};
            var battle = new BattleDefinition(new[]{Vector3.zero, Vector3.right*20}, new[]{tower},
                slots.Select((slot,i)=>new MemberSpawnDefinition(i+1,slot,tank)).ToArray());
            var sim = new BattleSimulation(battle);
            sim.Step(.01f);
            foreach (var unit in sim.Units)
                Assert.That(unit.Hp, Is.EqualTo(unit.SlotId == 1 ? 10f : 9.5f).Within(.001f));
            Assert.That(sim.Projectiles.Count, Is.EqualTo(0));
            sim.Step(.10f);
            Assert.That(sim.GetMemberAtSlot(4).Hp, Is.EqualTo(9.5f).Within(.001f));
            sim.Step(.26f);
            Assert.That(sim.GetMemberAtSlot(4).Hp, Is.EqualTo(9f).Within(.001f));
        }
        [Test]
        public void LaserHitAndAttackEventOccurInSameStep()
        {
            var tower = new TowerDefinition(1, new Vector3(0,0,3), 5, 1, 1, TargetRule.Nearest,
                area: AttackArea.NegativeZ, attackWidth: .6f);
            var tank = new UnitDefinition(10,.1f,UnitRole.Tank);
            var battle = new BattleDefinition(new[]{Vector3.zero,Vector3.right*20}, new[]{tower},
                new[]{new MemberSpawnDefinition(1,4,tank), new MemberSpawnDefinition(2,3,tank)});
            var sim = new BattleSimulation(battle);
            var fired = 0; var hit = 0; var sameStep = false; double fireTime = -1;
            sim.TowerAttacked += shot => { fired++; fireTime = sim.ElapsedTime; };
            sim.UnitDamaged += damage => { hit++; sameStep = fired == 1 && sim.ElapsedTime == fireTime; };
            sim.Step(.01f);
            Assert.That(fired, Is.EqualTo(1));
            Assert.That(hit, Is.EqualTo(1));
            Assert.That(sameStep, Is.True);
            Assert.That(sim.GetMemberAtSlot(4).Hp, Is.EqualTo(9f).Within(.001f));
            Assert.That(sim.GetMemberAtSlot(3).Hp, Is.EqualTo(10f).Within(.001f));
            Assert.That(sim.Projectiles, Is.Empty);
            sim.Step(.5f);
            Assert.That(hit, Is.EqualTo(1), "No delayed duplicate damage or early cooldown shot.");
        }
        [Test]
        public void NormalTowerStillUsesTravelingProjectile()
        {
            var tower = new TowerDefinition(1, new Vector3(0,0,3), 5, 1, 1, TargetRule.Nearest,
                area: AttackArea.Circle);
            var battle = new BattleDefinition(new[]{Vector3.zero,Vector3.right*20}, new[]{tower},
                new[]{new MemberSpawnDefinition(1,4,new UnitDefinition(10,.1f,UnitRole.Tank))});
            var sim = new BattleSimulation(battle);
            sim.Step(.01f);
            Assert.That(sim.Projectiles.Count, Is.EqualTo(1));
            Assert.That(sim.GetMemberAtSlot(4).Hp, Is.EqualTo(10f));
        }
    }
}
