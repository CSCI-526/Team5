using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using Team5.Rebuild.World;
using UnityEngine;

namespace Team5.Rebuild.Presentation
{
    // Recording scenes only. No campaign or global initialization changes.
    [DisallowMultipleComponent]
    public sealed class RecordingFeedbackShowcase : MonoBehaviour
    {
        [SerializeField] private bool healing;
        [SerializeField] private BattleTower enemy;
        [SerializeField] private bool iceLobber;
        private BattleSession session;
        private MinionMaterials materials;
        private MinionPost post;
        private MinionLobber lobber;
        private double lastTime = -1;

        public void Configure(bool healingDemo, BattleTower lobberTower)
        { Configure(healingDemo, lobberTower, false); }

        public void Configure(bool healingDemo, BattleTower lobberTower, bool iceDemo)
        { healing = healingDemo; enemy = lobberTower; iceLobber = iceDemo; }

        private void Awake()
        {
            session = GetComponent<BattleSession>();
            if (session == null) return;
            if (healing)
            {
                // Prepared members use the same production rarity and level stats as the shop.
                session.SetPreparedMembers(new[] {
                    new MemberSpawnDefinition(1, 7, SquadCombatRules.Create(UnitRole.Tank), 0),
                    new MemberSpawnDefinition(2, 1, SquadCombatRules.Create(UnitRole.Heal, UnitRarity.Epic, 9), 0)
                });
                return;
            }
            if (enemy == null) return;
            materials = new MinionMaterials();
            var facing = new Vector3(2, enemy.transform.position.y, 6) - enemy.transform.position;
            var element = iceLobber ? MinionElement.Ice : MinionElement.Fire;
            var rig = MinionLook.Build(enemy.transform, MinionKind.Lobber, facing, materials, element);
            post = new MinionPost(enemy, MinionKind.Lobber, 0, rig, element);
            // Real elemental bomb behavior; level 4 introduces Ice in the campaign.
            lobber = new MinionLobber(transform, post, MinionRules.BombDamage(iceLobber ? 4 : 6), materials, element);
            session.SimulationCreated += ResetBattle;
        }

        private void ResetBattle(BattleSimulation next)
        {
            lastTime = -1;
            post?.Restore();
            lobber?.Reset();
        }

        private void Update()
        {
            if (session == null || session.Simulation == null || lobber == null) return;
            var sim = session.Simulation;
            var now = sim.ElapsedTime;
            var delta = lastTime < 0 ? 0 : Mathf.Max(0, (float)(now - lastTime));
            lastTime = now;
            post.Animate(Time.time, Time.deltaTime, delta, 0);
            lobber.Tick(sim, Time.time, Time.deltaTime);
        }

        private void OnDestroy()
        {
            if (session != null) session.SimulationCreated -= ResetBattle;
            materials?.Dispose();
        }
    }
}
