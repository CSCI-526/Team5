using System.Collections.Generic;
using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Team5.Rebuild.Presentation
{
    // Fixed cone is the threat boundary; a narrow animated jet aims at one valid target.
    // Flame geometry uses a dedicated shader, independent of the generic white particle material.
    [DisallowMultipleComponent, DefaultExecutionOrder(350)]
    public sealed class SpecialTowerAttackEffects : MonoBehaviour
    {
        private const int ParticleCount = 84;
        private const float SpawnInterval = .011f;
        private const float ParticleSpeed = 10f;
        private sealed class Emitter
        {
            public TowerState Tower;
            public Transform Root, Muzzle;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Vector3[] Vertices;
            public Color[] Colors;
            public LineRenderer Beam, BeamCore;
            public double LastAttack, StreamStart;
        }
        private readonly Dictionary<int, Emitter> emitters = new Dictionary<int, Emitter>();
        private readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        private BattleSession session;
        private BattleSimulation sim;
        private MinionMaterials art;
        private Material flameMaterial, beamMaterial;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => SceneManager.sceneLoaded -= SceneLoaded;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= SceneLoaded;
            SceneManager.sceneLoaded += SceneLoaded;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void FirstScene() => Attach(SceneManager.GetActiveScene());
        private static void SceneLoaded(Scene scene, LoadSceneMode mode) => Attach(scene);
        private static void Attach(Scene scene)
        {
            if (!scene.IsValid() || !scene.isLoaded || BattleSceneFlow.IsPreviewScene(scene)) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var battle in root.GetComponentsInChildren<BattleSession>(true))
                    if (battle.SquadCombat && battle.GetComponent<SpecialTowerAttackEffects>() == null)
                        battle.gameObject.AddComponent<SpecialTowerAttackEffects>();
        }

        // Shared by the rotating turret head and its VFX, so both aim at the same unit.
        // An AOE attack raises one event for each victim; choosing the last event would
        // cause the cannon to point at whichever formation slot happens to be enumerated last.
        internal static UnitState FlameTarget(BattleSimulation battle, TowerState tower)
        {
            UnitState best = null;
            var bestDistance = float.PositiveInfinity;
            foreach (var unit in battle.Units)
            {
                if (!unit.IsAlive || !SquadCombatRules.Contains(unit.Position - tower.Position,
                    tower.Definition.Area, tower.Definition.Range, tower.Definition.AttackWidth)) continue;
                var offset = unit.Position - tower.Position; offset.y = 0;
                var distance = offset.sqrMagnitude;
                if (best == null || distance < bestDistance - .0001f ||
                    (Mathf.Abs(distance - bestDistance) <= .0001f && unit.Id < best.Id))
                { best = unit; bestDistance = distance; }
            }
            return best;
        }
        private void OnEnable()
        {
            session = GetComponent<BattleSession>();
            if (session == null) return;
            session.SimulationCreated += Bind;
            Bind(session.Simulation);
        }
        private void Bind(BattleSimulation next)
        {
            if (sim != null) sim.TowerAttacked -= OnAttack;
            foreach (var e in emitters.Values)
            {
                if (e.Root != null) { e.Root.gameObject.SetActive(false); Destroy(e.Root.gameObject); }
                if (e.Mesh != null) Destroy(e.Mesh);
            }
            emitters.Clear();
            sim = next;
            if (sim != null) sim.TowerAttacked += OnAttack;
        }
        private void OnAttack(TowerAttackEvent shot)
        {
            if (sim == null || shot.TowerId <= 0 || shot.TowerId > sim.Towers.Count) return;
            var tower = sim.Towers[shot.TowerId - 1];
            if (!FlamethrowerRules.IsFlame(tower.Definition) && !SquadCombatRules.IsLaser(tower.Definition.Area)) return;
            var now = sim.ElapsedTime;
            if (!emitters.TryGetValue(tower.Id, out var e))
            {
                e = Create(tower);
                emitters.Add(tower.Id, e);
                e.StreamStart = now;
            }
            else if (now - e.LastAttack > tower.Definition.AttackInterval + .12f)
                e.StreamStart = now;
            e.LastAttack = now;
        }
        private Emitter Create(TowerState tower)
        {
            var root = new GameObject("Directional attack VFX " + tower.Id).transform;
            root.SetParent(transform, false);
            var e = new Emitter { Tower = tower, Root = root };
            if (FlamethrowerRules.IsFlame(tower.Definition))
            {
                foreach (var model in session.Towers)
                {
                    if (model == null || model.RuntimeState == null || model.RuntimeState.Id != tower.Id) continue;
                    foreach (var part in model.GetComponentsInChildren<Transform>(true))
                        if (part.name == "Muzzle Opening") { e.Muzzle = part; break; }
                    break;
                }
                if (flameMaterial == null)
                {
                    var shader = Resources.Load<Shader>("FlamethrowerStream");
                    if (shader != null) flameMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                    else Debug.LogError("Missing FlamethrowerStream.shader in Assets/Rebuild/Resources.", this);
                }
                if (flameMaterial != null) CreateFlameMesh(e);
            }
            else
            {
                if (art == null) art = new MinionMaterials();
                if (beamMaterial == null) { beamMaterial = art.Glow(Color.white, null); beamMaterial.renderQueue = 3013; }
                e.Beam = MakeBeam(root, "Red laser envelope", 65);
                e.BeamCore = MakeBeam(root, "Laser core", 66);
            }
            root.gameObject.SetActive(false);
            return e;
        }
        private void CreateFlameMesh(Emitter e)
        {
            e.Mesh = new Mesh { name = "Tracked flame particles" };
            e.Mesh.MarkDynamic();
            e.Vertices = new Vector3[ParticleCount * 4];
            e.Colors = new Color[ParticleCount * 4];
            var uv = new Vector2[ParticleCount * 4];
            var triangles = new int[ParticleCount * 6];
            for (var i = 0; i < ParticleCount; i++)
            {
                var v = i * 4; var t = i * 6;
                uv[v] = new Vector2(0,0); uv[v+1] = new Vector2(0,1);
                uv[v+2] = new Vector2(1,1); uv[v+3] = new Vector2(1,0);
                triangles[t] = v; triangles[t+1] = v+1; triangles[t+2] = v+2;
                triangles[t+3] = v; triangles[t+4] = v+2; triangles[t+5] = v+3;
            }
            e.Mesh.vertices = e.Vertices; e.Mesh.uv = uv; e.Mesh.colors = e.Colors; e.Mesh.triangles = triangles;
            e.Root.gameObject.AddComponent<MeshFilter>().sharedMesh = e.Mesh;
            e.Renderer = e.Root.gameObject.AddComponent<MeshRenderer>();
            e.Renderer.sharedMaterial = flameMaterial;
            e.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            e.Renderer.receiveShadows = false; e.Renderer.sortingOrder = 72;
        }
        private LineRenderer MakeBeam(Transform root, string name, int order)
        {
            var line = new GameObject(name).AddComponent<LineRenderer>();
            line.transform.SetParent(root,false); line.sharedMaterial = beamMaterial;
            line.useWorldSpace = true; line.positionCount = 2;
            line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
            line.textureMode = LineTextureMode.Stretch; line.alignment = LineAlignment.View;
            line.sortingOrder = order; line.numCapVertices = 6; line.numCornerVertices = 4;
            return line;
        }
        private void LateUpdate()
        {
            if (sim == null) return;
            var camera = Camera.main;
            var facing = camera != null ? camera.transform.rotation : Quaternion.Euler(90,0,0);
            foreach (var e in emitters.Values)
            {
                var d = e.Tower.Definition;
                var flame = FlamethrowerRules.IsFlame(d);
                var age = (float)(sim.ElapsedTime - e.LastAttack);
                var life = flame ? d.AttackInterval + .12f : .20f;
                var active = sim.Outcome == BattleOutcome.Running && e.Tower.IsAlive &&
                    e.Tower.FrozenRemaining <= 0 && age >= 0 && age < life;
                var target = active && flame ? FlameTarget(sim,e.Tower) : null;
                if (flame && (target == null || e.Mesh == null)) active = false;
                e.Root.gameObject.SetActive(active);
                if (!active) continue;
                if (flame)
                {
                    var fade = 1f - Mathf.SmoothStep(0,1,Mathf.InverseLerp(d.AttackInterval,life,age));
                    DrawFlame(e,target,(float)(sim.ElapsedTime-e.StreamStart),fade,facing);
                }
                else
                {
                    var fade = 1f - Mathf.Clamp01(age / life);
                    var direction = SquadCombatRules.Direction(d.Area);
                    var start = e.Tower.Position + Vector3.up*.62f + direction*.35f;
                    var end = e.Tower.Position + Vector3.up*.45f + direction*d.Range;
                    DrawBeam(e.Beam,start,end,Mathf.Min(.22f,d.AttackWidth),new Color(1f,.10f,.08f,fade));
                    DrawBeam(e.BeamCore,start,end,Mathf.Min(.075f,d.AttackWidth*.35f),new Color(1f,.83f,.69f,fade));
                }
            }
        }
        private static float Noise(int seed, float offset) => Mathf.Repeat(Mathf.Sin(seed * 12.9898f + offset) * 43758.5453f, 1f);
        private static void DrawFlame(Emitter e, UnitState target, float time, float fade, Quaternion facing)
        {
            var direction = target.Position - e.Tower.Position; direction.y = 0;
            direction = direction.sqrMagnitude > .0001f ? direction.normalized : SquadCombatRules.Direction(e.Tower.Definition.Area);
            var start = e.Muzzle != null ? e.Muzzle.position : e.Tower.Position + Vector3.up*.62f + direction*.4f;
            start += direction * .04f;
            var end = target.Position + Vector3.up*.38f;
            var delta = end-start;
            var length = Mathf.Max(.15f,delta.magnitude);
            var along = delta.sqrMagnitude > .0001f ? delta.normalized : direction;
            var right = facing * Vector3.right; var up = facing * Vector3.up;
            var projected = new Vector2(Vector3.Dot(along,right),Vector3.Dot(along,up));
            if (projected.sqrMagnitude < .0001f) projected = Vector2.up;
            projected.Normalize();
            var longAxis = right*projected.x + up*projected.y;
            var crossAxis = right*projected.y - up*projected.x;
            var latest = Mathf.FloorToInt(time / SpawnInterval);
            // Oldest particles first; each particle travels out of the muzzle before it can appear at the target.
            for (var i=0;i<ParticleCount;i++)
            {
                var seed = latest - (ParticleCount-1-i);
                var age = time - seed*SpawnInterval;
                var speed = ParticleSpeed * Mathf.Lerp(.86f,1.15f,Noise(seed,2.7f));
                var distance = age * speed;
                var t = Mathf.Clamp01(distance / (length + .15f));
                var v = i*4;
                var visible = seed >= 0 && age >= 0 && distance <= length + .15f;
                var spread = Mathf.Lerp(.035f,.29f,t);
                var center = start + along*Mathf.Min(distance,length+.15f) + crossAxis*((Noise(seed,8.1f)-.5f)*2f*spread);
                var size = Mathf.Lerp(.28f,.82f,Mathf.SmoothStep(0,1,t)) * Mathf.Lerp(.8f,1.2f,Noise(seed,5.2f));
                var halfWidth = crossAxis * size*.5f;
                var halfLength = longAxis * size*.85f;
                // SmoothStep takes output endpoints, not input thresholds (unlike HLSL smoothstep).
                // Remap travel progress first: full opacity until the final 10% of flight.
                var tail = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.90f, 1f, t));
                var alpha = visible ? fade * Mathf.Lerp(1f, .97f, t) * tail : 0f;
                // red channel controls the amount of yellow heat at the center, alpha controls life.
                var color = new Color(Mathf.Lerp(.78f,.15f,t),0,0,alpha);
                e.Vertices[v] = e.Root.InverseTransformPoint(center-halfWidth-halfLength);
                e.Vertices[v+1] = e.Root.InverseTransformPoint(center-halfWidth+halfLength);
                e.Vertices[v+2] = e.Root.InverseTransformPoint(center+halfWidth+halfLength);
                e.Vertices[v+3] = e.Root.InverseTransformPoint(center+halfWidth-halfLength);
                e.Colors[v] = e.Colors[v+1] = e.Colors[v+2] = e.Colors[v+3] = color;
            }
            e.Mesh.vertices = e.Vertices;
            e.Mesh.colors = e.Colors;
            e.Mesh.RecalculateBounds();
        }
        private void DrawBeam(LineRenderer line, Vector3 start, Vector3 end, float width, Color color)
        {
            line.widthMultiplier = width; line.SetPosition(0,start); line.SetPosition(1,end);
            tint.Clear(); tint.SetColor("_BaseColor",color); tint.SetColor("_Color",color); line.SetPropertyBlock(tint);
        }
        private void OnDisable()
        {
            if (session != null) session.SimulationCreated -= Bind;
            Bind(null); art?.Dispose(); art = null; beamMaterial = null;
            if (flameMaterial != null) Destroy(flameMaterial);
            flameMaterial = null;
        }
    }
}
