using System.Collections.Generic;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace Team5.Rebuild.Presentation.LegacyUI
{
    // Old HealthBar palette and left-aligned fill, adapted to an overlay for the 3D scene.
    public sealed class LegacyHealthBars : MonoBehaviour
    {
        private sealed class Bar { public RectTransform Root; public Image Fill; public TMP_Text PulseLabel; public float Width, Height, Inset; }
        // Paint Squad pills: dark ink track, green to red fill.
        private static readonly Color backgroundColor = new Color(0.165f, 0.176f, 0.227f, 0.9f);
        private static readonly Color fullColor = LegacyUiKit.Green;
        private static readonly Color emptyColor = LegacyUiKit.Red;
        private readonly Dictionary<int, Bar> unitBars = new Dictionary<int, Bar>();
        private readonly Dictionary<int, Bar> towerBars = new Dictionary<int, Bar>();
        private readonly HashSet<int> damaged = new HashSet<int>();
        private readonly Dictionary<int, float> pulseUntil = new Dictionary<int, float>();
        private readonly Dictionary<int, float> pulsePercent = new Dictionary<int, float>();
        private BattleSimulation simulation;
        private BattleSession session;
        private BattlePresentation presentation;
        public void Bind(BattleSession owner, BattleSimulation next)
        {
            if (simulation != null) simulation.UnitDamaged -= OnDamaged;
            foreach (Transform child in transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            unitBars.Clear(); towerBars.Clear(); damaged.Clear(); pulseUntil.Clear(); pulsePercent.Clear();
            session = owner; simulation = next;
            presentation = null;
            foreach (var view in Object.FindObjectsByType<BattlePresentation>(FindObjectsSortMode.None))
                if (view.Session == owner) { presentation = view; break; }
            if (simulation != null) simulation.UnitDamaged += OnDamaged;
        }
        private void OnDamaged(DamageEvent value)
        {
            damaged.Add(value.UnitId);
            if (simulation==null) return;
            foreach (var trap in simulation.TacticalTraps)
            {
                if(trap.Definition.Id!=value.TowerId || trap.Definition.Kind!=TacticalTrapKind.Pulse)continue;
                foreach(var unit in simulation.Units)
                    if(unit.Id==value.UnitId)
                    {
                        pulseUntil[value.UnitId]=Time.unscaledTime+1.0f;
                        pulsePercent[value.UnitId]=100f*value.Amount/unit.MaxHp;
                        break;
                    }
                break;
            }
        }
        private void LateUpdate()
        {
            var camera = Camera.main;
            if (simulation == null || camera == null) return;
            foreach (var unit in simulation.Units)
            {
                if (!unitBars.TryGetValue(unit.Id, out var bar))
                { bar = Create("Unit HP " + unit.Id, 16, 2.7f, 0.5f); unitBars.Add(unit.Id, bar); }
                var position = unit.Position + Vector3.up * 0.9f;
                Transform model = null;
                if (presentation != null && presentation.TryGetView(unit.Id, out var view)) model = view.transform;
                var pulse=pulseUntil.TryGetValue(unit.Id,out var end) && end>Time.unscaledTime;
                Present(bar, position, unit.Hp / unit.MaxHp, pulse || unit.IsAlive && (damaged.Contains(unit.Id) || unit.Hp < unit.MaxHp), camera, model);
                if(pulse)
                {
                    if(bar.PulseLabel==null)
                    {
                        bar.PulseLabel=LegacyUiKit.CreateText(bar.Root,"Pulse damage","",new Vector2(0,9),new Vector2(46,20),11,Color.white,FontStyles.Bold);
                        bar.PulseLabel.raycastTarget=false;
                        bar.PulseLabel.outlineWidth=.30f;
                        bar.PulseLabel.outlineColor=new Color32(42,11,20,255);
                    }
                    var age=1f-(end-Time.unscaledTime);
                    bar.PulseLabel.gameObject.SetActive(true);
                    bar.PulseLabel.text="-"+pulsePercent[unit.Id].ToString("0.#")+"%";
                    bar.PulseLabel.rectTransform.anchoredPosition=new Vector2(0,9+age*12f);
                    bar.PulseLabel.color=new Color(1f,.52f,.62f,Mathf.Clamp01((1-age)*3));
                    bar.Fill.color=Color.Lerp(bar.Fill.color,new Color(1f,.30f,.45f),Mathf.Clamp01((1-age)*2));
                    bar.Root.localScale=Vector3.one*(1f+.25f*(1-age));
                }
                else
                {
                    if(bar.PulseLabel!=null)bar.PulseLabel.gameObject.SetActive(false);
                    bar.Root.localScale=Vector3.one;
                }
            }
            for (var i = 0; i < simulation.Towers.Count; i++)
            {
                var tower = simulation.Towers[i];
                if (!towerBars.TryGetValue(tower.Id, out var bar))
                { bar = Create("Tower HP " + tower.Id, 28, 3.5f, 0.6f); towerBars.Add(tower.Id, bar); }
                Present(bar, tower.Position + Vector3.up * 1.5f, tower.Hp / tower.Definition.MaxHp, tower.IsAlive, camera, session.Towers[i].transform);
            }
        }
        private Bar Create(string name, float width, float height, float inset)
        {
            var background = LegacyUiKit.CreatePill(transform, name, Vector2.zero, new Vector2(width, height), backgroundColor);
            var rect = background.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            var fill = LegacyUiKit.CreatePill(rect, "Fill", Vector2.zero, new Vector2(width - inset * 2, height - inset * 2), fullColor);
            fill.rectTransform.anchorMin = fill.rectTransform.anchorMax = new Vector2(0, 0.5f);
            fill.rectTransform.pivot = new Vector2(0, 0.5f);
            fill.rectTransform.anchoredPosition = new Vector2(inset, 0);
            return new Bar { Root = rect, Fill = fill, Width = width, Height = height, Inset = inset };
        }
        private void Present(Bar bar, Vector3 position, float fraction, bool visible, Camera camera, Transform model)
        {
            var screen = camera.WorldToScreenPoint(position);
            if (model != null)
            {
                var renderers = model.GetComponentsInChildren<Renderer>();
                var bounds = default(Bounds);
                var found = false;
                foreach (var renderer in renderers)
                {
                    // Healing range rings are effects, not part of the unit's body.
                    // Match UnitView.TryGetVisibleBounds so badges and HP use the same silhouette.
                    if (!renderer.enabled || !renderer.gameObject.activeInHierarchy || renderer is LineRenderer) continue;
                    if (!found) { bounds = renderer.bounds; found = true; }
                    else bounds.Encapsulate(renderer.bounds);
                }
                if (found)
                {
                    var top = float.MinValue;
                    for (var z = -1; z <= 1; z += 2)
                    for (var y = -1; y <= 1; y += 2)
                    for (var x = -1; x <= 1; x += 2)
                        top = Mathf.Max(top, camera.WorldToScreenPoint(bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z))).y);
                    screen = camera.WorldToScreenPoint(bounds.center);
                    screen.y = top + (bar.Height / 2 + 1) * GetComponentInParent<Canvas>().scaleFactor;
                }
            }
            bar.Root.gameObject.SetActive(visible && screen.z > 0);
            if (!visible) return;
            var canvas = GetComponentInParent<Canvas>();
            var eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, screen, eventCamera, out var local))
                bar.Root.anchoredPosition = local;
            fraction = Mathf.Clamp01(fraction);
            bar.Fill.rectTransform.sizeDelta = new Vector2((bar.Width - bar.Inset * 2) * fraction, bar.Height - bar.Inset * 2);
            bar.Fill.color = Color.Lerp(emptyColor, fullColor, fraction);
        }
        private void OnDisable() { if (simulation != null) simulation.UnitDamaged -= OnDamaged; }
    }
}
