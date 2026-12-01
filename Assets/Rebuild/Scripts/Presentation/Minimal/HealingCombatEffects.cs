using System.Collections.Generic;
using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Simulation;
using UnityEngine;
using UnityEngine.Rendering;

namespace Team5.Rebuild.Presentation
{
    // Visible cast pulse every healing tick; recipient feedback is handled by LegacyHealthBars.
    // All geometry lives outside UnitView so it cannot inflate model/health-bar bounds.
    [DefaultExecutionOrder(350), DisallowMultipleComponent]
    public sealed class HealingCombatEffects : MonoBehaviour
    {
        private const int Segments = 48;
        private const float CastDuration = 1.05f;
        private static readonly Color Deep = new Color(.045f, .38f, .19f, 1f);
        private sealed class Pulse
        {
            public Transform Root;
            public LineRenderer Outer, Inner, Edge;
            public bool Active;
            public int Id;
            public float Age;
        }
        private readonly List<Pulse> pool = new List<Pulse>();
        private readonly MaterialPropertyBlock tint = new MaterialPropertyBlock();
        private BattlePresentation owner;
        private BattleSimulation sim;
        private Transform root;
        private MinionMaterials art;
        private Material ink;
        private double lastTime;

        internal void Bind(BattlePresentation presentation, BattleSimulation next)
        {
            if (sim != null) sim.HealerPulsed -= OnHealerPulsed;
            Clear();
            owner = presentation;
            sim = next;
            if (sim == null || owner == null) return;
            lastTime = sim.ElapsedTime;
            if (Shader.Find("Universal Render Pipeline/Unlit") == null && Shader.Find("Sprites/Default") == null) return;
            art = new MinionMaterials();
            ink = art.Glow(Color.white, null);
            ink.renderQueue = 3010;
            root = new GameObject("Healing Combat VFX").transform;
            root.SetParent(transform, false);
            sim.HealerPulsed += OnHealerPulsed;
        }

        private bool View(int id, out UnitView view)
        {
            view = null;
            return owner != null && owner.TryGetView(id, out view) && view != null &&
                view.isActiveAndEnabled && view.State != null && view.State.IsAlive;
        }

        private void OnHealerPulsed(int healerId)
        {
            if (root == null || !View(healerId, out var healer)) return;
            var cast = GetPulse(healerId);
            cast.Root.position = healer.transform.position;
        }

        private Pulse GetPulse(int id)
        {
            Pulse spare = null;
            foreach (var p in pool)
            {
                if (p.Active && p.Id == id) { p.Age = 0; return p; }
                if (!p.Active && spare == null) spare = p;
            }
            if (spare == null)
            {
                spare = CreatePulse();
                pool.Add(spare);
            }
            spare.Id = id;
            spare.Age = 0;
            spare.Active = true;
            spare.Root.gameObject.SetActive(true);
            return spare;
        }

        private Pulse CreatePulse()
        {
            var p = new Pulse();
            p.Root = new GameObject("Healing cast pulse").transform;
            p.Root.SetParent(root, false);
            p.Edge = Line(p.Root, "Dark green contrast edge", Segments, true);
            p.Outer = Line(p.Root, "Emerald pulse", Segments, true);
            p.Inner = Line(p.Root, "Mint pulse core", Segments, true);
            return p;
        }

        private LineRenderer Line(Transform parent, string label, int points, bool loop)
        {
            var go = new GameObject(label);
            go.transform.SetParent(parent, false);
            go.layer = owner.gameObject.layer;
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = loop;
            line.positionCount = points;
            line.sharedMaterial = ink;
            line.alignment = LineAlignment.View;
            line.numCapVertices = 3;
            line.numCornerVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sortingOrder = 105;
            line.enabled = false;
            return line;
        }

        private void Style(LineRenderer line, Color color, float width, float alpha)
        {
            line.enabled = alpha > .015f;
            if (!line.enabled) return;
            color.a = Mathf.Clamp01(alpha);
            line.widthMultiplier = width;
            // URP Unlit uses material tint instead of vertex colors.
            line.startColor = line.endColor = Color.white;
            tint.Clear();
            tint.SetColor("_BaseColor", color);
            tint.SetColor("_Color", color);
            line.SetPropertyBlock(tint);
        }

        private void Ring(LineRenderer line, Vector3 center, float radius, float width, Color hue, float alpha)
        {
            Style(line, hue, width, alpha);
            if (!line.enabled) return;
            for (var i = 0; i < Segments; i++)
            {
                var a = i * Mathf.PI * 2f / Segments;
                line.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius));
            }
        }

        private void LateUpdate()
        {
            if (sim == null || root == null) return;
            if (sim.IsClosed || sim.Outcome != BattleOutcome.Running)
            {
                foreach (var p in pool) Sleep(p);
                return;
            }
            var now = sim.ElapsedTime;
            // Sim-time pause/inspection behavior; limit speed-up so 3x pulses remain readable.
            var speed = owner.Session != null ? owner.Session.EffectivePlaybackSpeed : 1f;
            var delta = Mathf.Max(0, (float)(now - lastTime)) / Mathf.Max(1f, speed / 1.4f);
            lastTime = now;
            var spacing = owner.Session != null && owner.Session.ContinuousSquadMovement
                ? owner.Session.ContinuousFormationSpacing : 1f;
            foreach (var p in pool)
            {
                if (!p.Active) continue;
                p.Age += delta;
                if (p.Age >= CastDuration || !View(p.Id, out var view))
                { Sleep(p); continue; }
                var pos = view.transform.position;
                p.Root.position = pos;
                DrawCast(p, pos, spacing);
            }
        }

        private void DrawCast(Pulse p, Vector3 pos, float spacing)
        {
            var t = Mathf.Clamp01(p.Age / CastDuration);
            // Travel quickly, then linger at the edge. Bright for most of the pulse.
            var radius = Mathf.Lerp(.26f * spacing, SquadCombatRules.HealRadiusInSlots * spacing, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / .78f)));
            var fade = 1f - Mathf.SmoothStep(.65f, 1f, t);
            var width = Mathf.Lerp(.22f, .15f, t);
            // Raised above road decals; dark edge provides contrast on pale ground.
            Ring(p.Edge, pos + Vector3.up * .23f, radius, width + .08f, Deep, fade * .95f);
            Ring(p.Outer, pos + Vector3.up * .26f, radius, width, new Color(.10f, 1f, .28f), fade);
            Ring(p.Inner, pos + Vector3.up * .29f, radius, width * .40f, new Color(.76f, 1f, .68f), fade);
        }

        private static void Sleep(Pulse p)
        {
            if (!p.Active) return;
            p.Active = false;
            p.Root.gameObject.SetActive(false);
        }

        private void Clear()
        {
            if (root != null) { root.gameObject.SetActive(false); Destroy(root.gameObject); }
            root = null;
            pool.Clear();
            art?.Dispose();
            art = null;
            ink = null;
        }

        private void OnDisable() => Bind(null, null);
        private void OnDestroy() => Bind(null, null);
    }
}
