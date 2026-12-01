using System.Collections.Generic;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using UnityEngine;

namespace Team5.Rebuild.Presentation
{
    [System.Serializable]
    public sealed class MemberVisualOverride
    {
        public int memberId;
        public UnitView prefab;
    }

    [DisallowMultipleComponent]
    public sealed class BattlePresentation : MonoBehaviour
    {
        [SerializeField] private BattleSession session;
        [SerializeField] private UnitView unitPrefab;
        [Tooltip("Optional role-based visuals for summoned members, independent of MemberId and rarity.")]
        [SerializeField] private UnitRoleVisualSet roleVisuals;
        [SerializeField] private bool showTowerRanges = true;
        [SerializeField] private bool showUnitLevels = false; // Levels remain available in inspection; no overlapping world badges.
        [Header("Optional single-member visual test (disabled in production scenes)")]
        [SerializeField] private bool useTestUnitVisual;
        [SerializeField] private int testVisualMemberId;
        [SerializeField] private UnitView testUnitPrefab;
        [SerializeField] private List<MemberVisualOverride> additionalTestVisuals = new List<MemberVisualOverride>();
        private bool runtimeTestVisual;
        private readonly Dictionary<int, UnitView> views = new Dictionary<int, UnitView>();
        private readonly List<TowerRangeView> ranges = new List<TowerRangeView>();
        private BattleSimulation simulation;
        private BattleUnitInspection inspection;
        private WallOcclusionView wallOcclusion;
        private HealingCombatEffects healingEffects;
        private LegacyUI.UnitStatusView unitStatus;
        private RectTransform levelBadgeLayer;
        private TacticalRoadView tacticalRoad;
        public BattleSession Session => session;
        public UnitView UnitPrefab => unitPrefab;
        public int ViewCount => views.Count;
        public bool ShowTowerRanges
        {
            get => showTowerRanges;
            set { showTowerRanges = value; foreach (var range in ranges) if (range != null) range.SetVisible(value && (simulation == null || simulation.Outcome == BattleOutcome.Running)); }
        }
        public bool TryGetView(int unitId, out UnitView view) => views.TryGetValue(unitId, out view);
        // The selected character set's catalog when this scene uses a selectable catalog, else the serialized one.
        public UnitRoleVisualSet EffectiveRoleVisuals => CharacterSetCatalogs.Resolve(roleVisuals);
        public void SetTestVisual(int memberId, UnitView prefab)
        {
            useTestUnitVisual = prefab != null;
            runtimeTestVisual = prefab != null;
            testVisualMemberId = memberId;
            testUnitPrefab = prefab;
            if (simulation == null) return;
            // Replace only this member's view, preserving the simulation and all other views.
            foreach (var unit in simulation.Units)
            {
                if (unit.MemberId != memberId || !unit.IsPresentOnBattlefield) continue;
                if (views.TryGetValue(unit.Id, out var old)) { views.Remove(unit.Id); RemoveView(old); }
                CreateView(unit);
            }
        }
        private void OnValidate()
        {
            foreach (var range in ranges) if (range != null) range.SetVisible(showTowerRanges && (simulation == null || simulation.Outcome == BattleOutcome.Running));
        }

        private void OnEnable()
        {
            if (BattleSceneFlow.IsPreviewScene(gameObject.scene)) return;
            if (session == null || unitPrefab == null)
            {
                Debug.LogWarning("BattlePresentation needs a session and UnitView prefab; combat can still run.", this);
                return;
            }
            var skillEffects = GetComponent<LegendarySkillEffects>();
            if (skillEffects == null) skillEffects = gameObject.AddComponent<LegendarySkillEffects>();
            skillEffects.Bind(session);
            skillEffects.enabled = true;
            healingEffects = GetComponent<HealingCombatEffects>();
            if (healingEffects == null) healingEffects = gameObject.AddComponent<HealingCombatEffects>();
            healingEffects.enabled = true;
            unitStatus = GetComponent<LegacyUI.UnitStatusView>();
            if (unitStatus == null) unitStatus = gameObject.AddComponent<LegacyUI.UnitStatusView>();
            unitStatus.Bind(session);
            unitStatus.enabled = true;
            wallOcclusion = GetComponent<WallOcclusionView>();
            if (wallOcclusion == null) wallOcclusion = gameObject.AddComponent<WallOcclusionView>();
            wallOcclusion.Bind(this);
            wallOcclusion.enabled = true;
            if (session.ContinuousSquadMovement)
            {
                var movementView = GetComponent<ContinuousMovementView>();
                if (movementView == null) movementView = gameObject.AddComponent<ContinuousMovementView>();
                movementView.Bind(this); movementView.enabled = true;
                if (session.UsesTacticalRoad)
                {
                    if (tacticalRoad == null) tacticalRoad = TacticalRoadView.Create(session, transform, gameObject.layer);
                    if (tacticalRoad != null) tacticalRoad.gameObject.SetActive(true);
                }
                var zones = GetComponent<BattleGoalZoneView>();
                if (zones == null) zones = gameObject.AddComponent<BattleGoalZoneView>();
                zones.Bind(session); zones.enabled = true;
            }
            if (session.ManualSquadMovement && !session.ContinuousSquadMovement)
            {
                var routeInput = GetComponent<SquadRouteInput>();
                if (routeInput == null) routeInput = gameObject.AddComponent<SquadRouteInput>();
                routeInput.Bind(this);
            }
            session.SimulationCreated += Bind;
            inspection = GetComponent<BattleUnitInspection>();
            if (inspection == null) inspection = gameObject.AddComponent<BattleUnitInspection>();
            inspection.Initialize(this);
            inspection.enabled = true;
            Bind(session.Simulation);
        }

        private void OnDisable()
        {
            var skillEffects = GetComponent<LegendarySkillEffects>();
            if (skillEffects != null) skillEffects.enabled = false;
            if (unitStatus != null) unitStatus.enabled = false;
            if (tacticalRoad != null) tacticalRoad.gameObject.SetActive(false);
            var movementView = GetComponent<ContinuousMovementView>();
            if (movementView != null) movementView.enabled = false;
            var zones = GetComponent<BattleGoalZoneView>();
            if (zones != null) zones.enabled = false;
            var routeInput = GetComponent<SquadRouteInput>();
            if (routeInput != null) routeInput.Cancel();
            if (wallOcclusion != null) wallOcclusion.enabled = false;
            if (inspection != null) inspection.enabled = false;
            if (session != null) session.SimulationCreated -= Bind;
            Unbind();
            ClearViews();
            ClearRanges();
            if (levelBadgeLayer != null)
            {
                levelBadgeLayer.gameObject.SetActive(false);
                Destroy(levelBadgeLayer.gameObject);
                levelBadgeLayer = null;
            }
        }

        private void Bind(BattleSimulation next)
        {
            var routeInput = GetComponent<SquadRouteInput>();
            if (routeInput != null) routeInput.Cancel();
            if (inspection != null) inspection.CloseImmediately();
            Unbind();
            ClearViews();
            ClearRanges();
            simulation = next;
            if (simulation == null) return;
            foreach (var tower in simulation.Towers)
            {
                var range = new GameObject($"Tower Range {tower.Id}").AddComponent<TowerRangeView>();
                range.transform.SetParent(transform, false);
                range.Bind(tower);
                range.SetVisible(showTowerRanges && (simulation == null || simulation.Outcome == BattleOutcome.Running));
                ranges.Add(range);
            }
            simulation.BattleEnded += OnBattleEnded;
            simulation.UnitSpawned += OnSpawned;
            simulation.UnitMoved += OnMoved;
            simulation.UnitDied += OnUnitEnded;
            simulation.UnitRetired += OnUnitRetired;
            simulation.UnitReachedGoal += OnUnitEnded;
            simulation.FormationChanged += OnFormationChanged;
            foreach (var unit in simulation.Units) if (unit.IsPresentOnBattlefield) CreateView(unit);
            if (healingEffects != null) healingEffects.Bind(this, simulation);
        }

        private void OnBattleEnded(BattleEndedEvent result)
        {
            foreach (var range in ranges) if (range != null) range.SetVisible(false);
            if (simulation == null) return;
            // Do not play a death animation for a temporary ally simply expiring.
            foreach (var unit in simulation.RetiredUnits) RemoveRetiredView(unit.Id);
            if (inspection != null) inspection.CloseImmediately();
        }

        private void Unbind()
        {
            if (healingEffects != null) healingEffects.Bind(this, null);
            if (simulation == null) return;
            simulation.BattleEnded -= OnBattleEnded;
            simulation.UnitSpawned -= OnSpawned;
            simulation.UnitMoved -= OnMoved;
            simulation.UnitDied -= OnUnitEnded;
            simulation.UnitRetired -= OnUnitRetired;
            simulation.UnitReachedGoal -= OnUnitEnded;
            simulation.FormationChanged -= OnFormationChanged;
            simulation = null;
        }

        private void OnSpawned(UnitSpawnedEvent value)
        {
            foreach (var unit in simulation.Units)
                if (unit.Id == value.UnitId) { CreateView(unit); break; }
        }

        private void CreateView(UnitState unit)
        {
            if (!unit.IsPresentOnBattlefield || views.ContainsKey(unit.Id)) return;
            var visuals = EffectiveRoleVisuals;
            var prefab = visuals != null && visuals.TryGet(unit.Role, out var rolePrefab) ? rolePrefab : unitPrefab;
            // Scene-authored per-member overrides belong to the scene's own catalog (Level 1 forces the
            // Catgirl Captain). When the player picked another set they are skipped so that set's look wins;
            // an explicit runtime SetTestVisual call still applies.
            var sceneOverrides = useTestUnitVisual && visuals == roleVisuals;
            if ((sceneOverrides || runtimeTestVisual) && unit.MemberId == testVisualMemberId && testUnitPrefab != null) prefab = testUnitPrefab;
            if (sceneOverrides)
                foreach (var entry in additionalTestVisuals)
                    if (entry != null && entry.memberId == unit.MemberId && entry.prefab != null)
                    { prefab = entry.prefab; break; }
            var view = Instantiate(prefab, transform);
            view.name = $"Unit View {unit.Id}";
            // Track the instance before any character-specific binding can throw.
            // A partially initialized Catgirl/Paint Squad model must never become an orphan.
            views.Add(unit.Id, view);
            try
            {
                view.Bind(unit);
                var platform = GetComponent<SquadPlatformView>();
                if (platform != null && platform.IsPlatformMode) view.SetPlatform(platform);
                if (session.ContinuousSquadMovement) view.SetFormationDisplaySpacing(session.ContinuousFormationSpacing);
                var animatedCharacter = view.GetComponent<HaonUnitAnimation>();
                if (animatedCharacter != null) animatedCharacter.Bind(view, session);
                var spriteCharacter = view.GetComponent<FWUnitVisual>();
                if (spriteCharacter != null)
                {
                    spriteCharacter.Bind(view, session);
                    // Keep the full rig and animations; slightly reduce the large billboard
                    // in campaign formations without altering hitboxes or other character sets.
                    if (session.UsesTacticalRoad) spriteCharacter.ApplyCampaignVisualScale(session.ContinuousFormationSpacing);
                }
                var paintSquad = view.GetComponent<PaintSquadUnitAnimation>();
                if (paintSquad != null) paintSquad.Bind(view, session);
                if (showUnitLevels && levelBadgeLayer == null)
                {
                    var host = new GameObject("Unit Level Badges", typeof(RectTransform));
                    host.transform.SetParent(transform, false);
                    var canvas = LegacyUI.LegacyUiKit.CreateCanvas(host, 5, new Vector2(1280, 720), 0.5f);
                    // Informational labels must never intercept battlefield clicks or drags.
                    var raycaster = host.GetComponent<UnityEngine.UI.GraphicRaycaster>();
                    raycaster.enabled = false;
                    levelBadgeLayer = (RectTransform)canvas.transform;
                }
                if (showUnitLevels) view.CreateLevelBadge(levelBadgeLayer);
            }
            catch
            {
                views.Remove(unit.Id);
                RemoveView(view);
                throw;
            }
        }

        private void OnMoved(UnitMovedEvent value)
        {
            if (views.TryGetValue(value.UnitId, out var view)) view.CaptureState();
        }

        private void OnFormationChanged()
        {
            if (session.ContinuousSquadMovement) return;
            foreach (var view in views.Values) view.SnapToState();
        }

        private void OnUnitRetired(UnitEndedEvent value) => RemoveRetiredView(value.UnitId);

        private void RemoveRetiredView(int id)
        {
            if (views.TryGetValue(id, out var view))
            {
                views.Remove(id);
                RemoveView(view);
            }
            // Also remove an already-detached Paint Squad death animation, if present.
            for (var i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                var orphan = child.GetComponent<UnitView>();
                var isBackupView = orphan != null && orphan.State != null && orphan.State.Id == id && orphan.State.IsCaptainReinforcement;
                if (child.name != $"PaintSquad Fallen {id}" && !isBackupView) continue;
                if (orphan != null && orphan == view) continue; // already scheduled above
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
            if (inspection != null) inspection.CloseImmediately();
        }

        private void OnUnitEnded(UnitEndedEvent value)
        {
            if (!views.TryGetValue(value.UnitId, out var view)) return;
            views.Remove(value.UnitId);
            // Paint Squad units keep their model briefly so the Die take can play after the view is gone.
            if (view != null && view.State != null && view.State.LifeState == UnitLifeState.Dead)
            {
                var paintSquad = view.GetComponent<PaintSquadUnitAnimation>();
                if (paintSquad != null) paintSquad.LeaveFallenBody(transform);
            }
            RemoveView(view);
        }

        private static void RemoveView(UnitView view)
        {
            if (view == null) return;
            view.gameObject.SetActive(false);
            Destroy(view.gameObject);
        }

        private void ClearViews()
        {
            foreach (var view in views.Values) RemoveView(view);
            views.Clear();
            // Paint Squad death bodies are parented here (LeaveFallenBody) and outlive their views; clear them too.
            for (var i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                var orphan = child.GetComponent<UnitView>();
                var isRuntimeView = orphan != null && child.name.StartsWith("Unit View ", System.StringComparison.Ordinal);
                if (!child.name.StartsWith("PaintSquad Fallen", System.StringComparison.Ordinal) && !isRuntimeView) continue;
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        }

        private void ClearRanges()
        {
            foreach (var range in ranges)
            {
                if (range == null) continue;
                range.gameObject.SetActive(false);
                Destroy(range.gameObject);
            }
            ranges.Clear();
        }
    }
}
