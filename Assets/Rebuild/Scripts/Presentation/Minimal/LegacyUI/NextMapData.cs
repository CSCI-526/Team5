using System;
using System.Collections.Generic;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using Team5.Rebuild.World;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Team5.Rebuild.Presentation.LegacyUI
{
    public readonly struct NextMapThreat
    {
        public readonly Vector3 Position;
        public readonly bool IsSentry;
        public readonly float Radius;
        public readonly Vector3 Direction;
        public bool IsPulse => Kind == OpenStageThreat.ThreatKind.Sentry || Kind == OpenStageThreat.ThreatKind.GroundTrap;
        public readonly OpenStageThreat.ThreatKind Kind;
        public NextMapThreat(Vector3 position, bool isSentry) : this(position, isSentry ? OpenStageThreat.ThreatKind.Sentry : OpenStageThreat.ThreatKind.GroundTrap) { }
        public NextMapThreat(Vector3 position, OpenStageThreat.ThreatKind kind, float radius = 0f, Vector3 direction = default)
        { Position = position; Kind = kind; IsSentry = kind == OpenStageThreat.ThreatKind.Sentry; Radius = radius; Direction = direction; }
        public Bounds Footprint
        {
            get
            {
                var extent = Vector3.one * Radius;
                if (Kind == OpenStageThreat.ThreatKind.Boulder)
                    extent += new Vector3(Mathf.Abs(Direction.x),0,Mathf.Abs(Direction.z)) * TacticalTrapDefinition.BoulderHalfLength;
                extent.y = .1f;
                return new Bounds(Position,extent*2f);
            }
        }
    }

    public readonly struct NextMapTile
    {
        public readonly Vector3 Position;
        public readonly CellKind Kind;
        public NextMapTile(Vector3 position, CellKind kind) { Position=position; Kind=kind; }
    }

    public sealed class NextMapData
    {
        private NextMapData(NextMapRoute route, IReadOnlyList<NextMapTower> towers, IReadOnlyList<MinionPlacement> minions, Bounds cells, bool hasCells, Vector3 spawn, Vector3 goal, IReadOnlyList<NextMapThreat> threats, IReadOnlyList<NextMapTile> tiles)
        {
            Route = route;
            Towers = towers;
            Minions = minions;
            Cells = cells;
            HasCells = hasCells;
            Spawn = spawn;
            Goal = goal;
            Threats = threats;
            Tiles = tiles;
        }

        public NextMapRoute Route { get; }
        public IReadOnlyList<NextMapTower> Towers { get; }
        public IReadOnlyList<MinionPlacement> Minions { get; }
        public Bounds Cells { get; }
        public bool HasCells { get; }
        public Vector3 Spawn { get; }
        public Vector3 Goal { get; }
        public IReadOnlyList<NextMapThreat> Threats { get; }
        public IReadOnlyList<NextMapTile> Tiles { get; }
        public bool HasMap => HasCells && Route.Count >= 2;

        public static NextMapData Capture(Scene scene)
        {
            BattleSession session = null;
            SceneRoute sceneRoute = null;
            var cells = new List<BattleCell>();
            var sceneTowers = new List<BattleTower>();
            var threats = new List<NextMapThreat>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (session == null) session = root.GetComponentInChildren<BattleSession>(true);
                if (sceneRoute == null) sceneRoute = root.GetComponentInChildren<SceneRoute>(true);
                cells.AddRange(root.GetComponentsInChildren<BattleCell>(true));
                sceneTowers.AddRange(root.GetComponentsInChildren<BattleTower>(true));
                foreach (var threat in root.GetComponentsInChildren<Team5.Rebuild.Presentation.OpenStageThreat>(true))
                    threats.Add(new NextMapThreat(threat.GroundCenter,
                        threat.Kind, threat.Radius, threat.RollDirection));
            }
            if (session != null && session.Route != null) sceneRoute = session.Route;

            var tiles = new List<NextMapTile>();
            var hasCells = false;
            var cellBounds = new Bounds();
            Vector3 spawnSum = Vector3.zero, goalSum = Vector3.zero;
            int spawnCount = 0, goalCount = 0;
            foreach (var cell in cells)
            {
                if (cell == null || !cell.gameObject.activeInHierarchy) continue;
                // V7 hides every BattleCell renderer in favor of a single meadow/road mesh.
                // The serialized logical grid is still authoritative for camera framing.
                tiles.Add(new NextMapTile(cell.TopCenter,cell.Kind));
                var bounds = new Bounds(cell.transform.position, BattleCell.Size);
                if (hasCells) cellBounds.Encapsulate(bounds);
                else { cellBounds = bounds; hasCells = true; }
                if (cell.Kind == CellKind.Spawn) { spawnSum += cell.TopCenter; spawnCount++; }
                else if (cell.Kind == CellKind.Goal) { goalSum += cell.TopCenter; goalCount++; }
            }

            var routePoints = CaptureRoute(sceneRoute);
            var route = new NextMapRoute(routePoints);
            var towers = new List<NextMapTower>();
            var source = session != null ? session.Towers : sceneTowers;
            foreach (var tower in source)
            {
                if (tower == null || !tower.gameObject.activeInHierarchy || !tower.HasValidConfiguration) continue;
                var definition = session != null ? session.CaptureTowerDefinition(tower, towers.Count + 1, routePoints) : tower.CaptureDefinition(towers.Count + 1);
                if (Application.isPlaying && session != null && session.UsesTacticalRoad) tower.AlignVisual(definition, routePoints);
                var hasModel = RendererBounds(tower, out var model);
                towers.Add(new NextMapTower(definition, model, hasModel));
            }
            var minions = new List<MinionPlacement>();
            if (session != null && MinionRules.HasMinions(session.DisplayedLevelNumber))
            {
                var definitions = new List<TowerDefinition>();
                foreach (var tower in towers) definitions.Add(tower.Definition);
                try { minions = MinionPlanner.Plan(routePoints, definitions, session.DisplayedLevelNumber, MinionSiteScan.Scan(session)); }
                catch (Exception error) { Debug.LogWarning("Preview support-unit markers unavailable: " + error.Message); }
            }

            var start = route.Count > 0 ? route[0] : Vector3.zero;
            var end = route.Count > 0 ? route[route.Count - 1] : Vector3.zero;
            return new NextMapData(route, towers, minions, cellBounds, hasCells,
                spawnCount > 0 ? spawnSum / spawnCount : start,
                goalCount > 0 ? goalSum / goalCount : end, threats, tiles);
        }

        private static Vector3[] CaptureRoute(SceneRoute route)
        {
            if (route == null) return Array.Empty<Vector3>();
            try { return route.CaptureTopCenters(); }
            catch (Exception) { return Array.Empty<Vector3>(); }
        }

        private static bool RendererBounds(Component owner, out Bounds bounds)
        {
            bounds = new Bounds();
            var found = false;
            foreach (var renderer in owner.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                if (found) bounds.Encapsulate(renderer.bounds);
                else { bounds = renderer.bounds; found = true; }
            }
            return found;
        }
    }
}
