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
        private sealed class Bar { public RectTransform Root; public Image Fill; public TMP_Text PulseLabel, PlusLeft, PlusRight; public Image[] FrostIcons; public float Width, Height, Inset; }
        // Paint Squad pills: dark ink track, green to red fill.
        private static readonly Color backgroundColor = new Color(0.165f, 0.176f, 0.227f, 0.9f);
        private static readonly Color fullColor = LegacyUiKit.Green;
        private static readonly Color emptyColor = LegacyUiKit.Red;
        private readonly Dictionary<int, Bar> unitBars = new Dictionary<int, Bar>();
        private readonly Dictionary<int, Bar> towerBars = new Dictionary<int, Bar>();
        private readonly HashSet<int> damaged = new HashSet<int>();
        private readonly Dictionary<int, float> pulseUntil = new Dictionary<int, float>();
        private readonly Dictionary<int, float> pulsePercent = new Dictionary<int, float>();
        private sealed class HealFeedback
        {
            public float Age, Amount, From, To;
            public bool Interrupted;
        }
        private const float HealDuration = 1.10f;
        private readonly Dictionary<int, HealFeedback> healing = new Dictionary<int, HealFeedback>();
        private static readonly Color healGreen = new Color(.34f, 1f, .38f);
        private double lastSimTime;
        private Texture2D frostTexture;
        private Sprite frostSprite;
        private BattleSimulation simulation;
        private BattleSession session;
        private BattlePresentation presentation;
        public void Bind(BattleSession owner, BattleSimulation next)
        {
            if (simulation != null) { simulation.UnitDamaged -= OnDamaged; simulation.UnitHealed -= OnHealed; simulation.UnitRetired -= OnRetired; }
            foreach (Transform child in transform) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            unitBars.Clear(); towerBars.Clear(); damaged.Clear(); pulseUntil.Clear(); pulsePercent.Clear();
            healing.Clear();
            session = owner; simulation = next;
            lastSimTime = simulation != null ? simulation.ElapsedTime : 0;
            presentation = null;
            foreach (var view in Object.FindObjectsByType<BattlePresentation>(FindObjectsSortMode.None))
                if (view.Session == owner) { presentation = view; break; }
            if (simulation != null) { simulation.UnitDamaged += OnDamaged; simulation.UnitHealed += OnHealed; simulation.UnitRetired += OnRetired; }
        }
        private void OnRetired(UnitEndedEvent value)
        {
            var id = value.UnitId;
            if (unitBars.TryGetValue(id, out var bar))
            {
                unitBars.Remove(id);
                bar.Root.gameObject.SetActive(false);
                Destroy(bar.Root.gameObject);
            }
            damaged.Remove(id); healing.Remove(id); pulseUntil.Remove(id); pulsePercent.Remove(id);
        }
        private void OnDamaged(DamageEvent value)
        {
            damaged.Add(value.UnitId);
            if (healing.TryGetValue(value.UnitId, out var effect)) effect.Interrupted = true;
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
        private void OnHealed(HealEvent value)
        {
            if (value.Amount <= 0 || simulation == null) return;
            foreach (var unit in simulation.Units)
            {
                if (unit.Id != value.MemberId || !unit.IsAlive || unit.MaxHp <= 0) continue;
                var from = Mathf.Clamp01((value.RemainingHp - value.Amount) / unit.MaxHp);
                var to = Mathf.Clamp01(value.RemainingHp / unit.MaxHp);
                if (!healing.TryGetValue(unit.Id, out var effect))
                { effect = new HealFeedback(); healing.Add(unit.Id, effect); }
                // Merge simultaneous healers rather than overlapping their plus-sign feedback.
                if (effect.Age < .08f && effect.Amount > 0 && !effect.Interrupted)
                { from = Mathf.Min(from, effect.From); effect.Amount += value.Amount; }
                else effect.Amount = value.Amount;
                effect.From = from;
                effect.To = to;
                effect.Age = 0;
                effect.Interrupted = false;
                break;
            }
        }
        private void LateUpdate()
        {
            var camera = Camera.main;
            if (simulation == null || camera == null) return;
            var now = simulation.ElapsedTime;
            var speed = session != null ? session.EffectivePlaybackSpeed : 1f;
            var delta = Mathf.Max(0, (float)(now - lastSimTime)) / Mathf.Max(1f, speed);
            lastSimTime = now;
            foreach (var unit in simulation.Units)
            {
                if (!unitBars.TryGetValue(unit.Id, out var bar))
                { bar = Create("Unit HP " + unit.Id, 16, 2.7f, 0.5f); unitBars.Add(unit.Id, bar); }
                var position = unit.Position + Vector3.up * 0.9f;
                Transform model = null;
                if (presentation != null && presentation.TryGetView(unit.Id, out var view)) model = view.transform;
                var pulse=pulseUntil.TryGetValue(unit.Id,out var end) && end>Time.unscaledTime;
                var fraction = unit.Hp / unit.MaxHp;
                var healed = healing.TryGetValue(unit.Id, out var effect) && effect.Amount > 0 &&
                    unit.IsAlive && simulation.Outcome == BattleOutcome.Running;
                if (healed)
                {
                    effect.Age += delta;
                    healed = effect.Age < HealDuration;
                    if (healed && !effect.Interrupted)
                        fraction = Mathf.Min(fraction, Mathf.Lerp(effect.From, effect.To, Mathf.SmoothStep(0, 1, effect.Age / .32f)));
                }
                if (!healed && effect != null) healing.Remove(unit.Id);
                Present(bar, position, fraction, pulse || unit.IsAlive && (healed || damaged.Contains(unit.Id) || unit.Hp < unit.MaxHp), camera, model);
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
                if (healed) ShowHealing(bar, effect, pulse);
                else HideHealing(bar);
            }
            for (var i = 0; i < simulation.Towers.Count; i++)
            {
                var tower = simulation.Towers[i];
                if (!towerBars.TryGetValue(tower.Id, out var bar))
                { bar = Create("Tower HP " + tower.Id, 28, 3.5f, 0.6f); towerBars.Add(tower.Id, bar); }
                Transform towerModel = i < session.Towers.Count && session.Towers[i] != null ? session.Towers[i].transform : null;
                Present(bar, tower.Position + Vector3.up * 1.5f, tower.Hp / tower.Definition.MaxHp, tower.IsAlive, camera, towerModel);
                ShowFrost(bar, tower);
            }
        }
        // Draw a six-armed snowflake sprite in code so WebGL does not depend on
        // a particular TMP font having a snowflake glyph or a new external asset.
        private Sprite FrostSprite()
        {
            if (frostSprite != null) return frostSprite;
            const int size = 64;
            frostTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            frostTexture.name = "Frost stack snowflake";
            frostTexture.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[size * size];
            var arms = new List<Vector2>();
            for (int i = 0; i < 6; i++)
            {
                var angle = i * Mathf.PI / 3f;
                var d = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var n = new Vector2(-d.y, d.x);
                arms.Add(Vector2.zero); arms.Add(d * 24f);
                arms.Add(d * 15f); arms.Add(d * 20f + n * 7f);
                arms.Add(d * 15f); arms.Add(d * 20f - n * 7f);
            }
            for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x - 31.5f, y - 31.5f);
                var distance = float.MaxValue;
                for (int k = 0; k < arms.Count; k += 2)
                {
                    var a = arms[k]; var v = arms[k+1] - a;
                    distance = Mathf.Min(distance, Vector2.Distance(p, a + v * Mathf.Clamp01(Vector2.Dot(p-a,v)/v.sqrMagnitude)));
                }
                if (distance <= 2.7f) pixels[y*size+x] = new Color32(224, 253, 255, 255);
                else if (distance <= 5.2f) pixels[y*size+x] = new Color32(15, 65, 108, 255);
            }
            frostTexture.SetPixels32(pixels); frostTexture.Apply();
            frostSprite = Sprite.Create(frostTexture, new Rect(0,0,size,size), new Vector2(.5f,.5f));
            return frostSprite;
        }
        private void ShowFrost(Bar bar, TowerState tower)
        {
            var frozen = tower.IsAlive && tower.FrozenRemaining > 0;
            var count = !tower.IsAlive ? 0 : frozen ? LegendarySkillRules.FrostHitsToFreeze : tower.FrostStacks;
            if (count <= 0 && bar.FrostIcons == null) return;
            if (bar.FrostIcons == null)
            {
                bar.FrostIcons = new Image[LegendarySkillRules.FrostHitsToFreeze];
                for (int i=0; i<bar.FrostIcons.Length; i++)
                {
                    var icon = LegacyUiKit.CreateImage(bar.Root, "Frost stack " + (i+1), Vector2.zero, new Vector2(10f,10f), Color.white);
                    icon.sprite = FrostSprite();
                    icon.preserveAspect = true;
                    bar.FrostIcons[i] = icon;
                }
            }
            for (int i=0; i<bar.FrostIcons.Length; i++)
            {
                var icon = bar.FrostIcons[i];
                icon.gameObject.SetActive(i < count);
                if (i >= count) continue;
                icon.rectTransform.anchoredPosition = new Vector2((i - (count - 1)*.5f)*9f, bar.Height*.5f + 6f);
                icon.color = frozen ? Color.white : new Color(.55f,.91f,1f,1f);
            }
        }
        private void OnDestroy()
        {
            if (frostSprite != null) Destroy(frostSprite);
            if (frostTexture != null) Destroy(frostTexture);
        }
        private static TMP_Text HealText(Bar bar, string name, float size)
        {
            var label = LegacyUiKit.CreateText(bar.Root, name, "", Vector2.zero,
                new Vector2(35, 13), size, healGreen, FontStyles.Bold);
            label.outlineWidth = .24f;
            label.outlineColor = new Color32(12, 51, 19, 255);
            return label;
        }
        private static void ShowHealing(Bar bar, HealFeedback effect, bool pulseDamage)
        {
            if (bar.PlusLeft == null)
            {
                bar.PlusLeft = HealText(bar, "Healing plus left", 7f);
                bar.PlusRight = HealText(bar, "Healing plus right", 6f);
                bar.PlusLeft.text = bar.PlusRight.text = "+";
            }
            var t = Mathf.Clamp01(effect.Age / HealDuration);
            var alpha = 1f - Mathf.SmoothStep(.62f, 1f, t);
            var color = new Color(healGreen.r, healGreen.g, healGreen.b, alpha);
            bar.PlusLeft.gameObject.SetActive(true);
            bar.PlusRight.gameObject.SetActive(true);
            bar.PlusLeft.color = color;
            bar.PlusRight.color = color;
            bar.PlusLeft.rectTransform.anchoredPosition = new Vector2(-bar.Width * .55f - 3f * t + (pulseDamage ? -6f : 0f), -5f + 12f * t);
            bar.PlusRight.rectTransform.anchoredPosition = new Vector2(bar.Width * .55f + 3f * t + (pulseDamage ? 6f : 0f), -8f + 12f * t);
            if (!pulseDamage && !effect.Interrupted)
                bar.Fill.color = Color.Lerp(bar.Fill.color, healGreen, 1f - Mathf.SmoothStep(.5f, 1f, t));
        }
        private static void HideHealing(Bar bar)
        {
            if (bar.PlusLeft == null) return;
            bar.PlusLeft.gameObject.SetActive(false);
            bar.PlusRight.gameObject.SetActive(false);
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
        private void OnDisable() { if (simulation != null) { simulation.UnitDamaged -= OnDamaged; simulation.UnitHealed -= OnHealed; simulation.UnitRetired -= OnRetired; } }
    }
}
