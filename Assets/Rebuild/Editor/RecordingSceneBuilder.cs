using System;
using System.IO;
using System.Linq;
using Team5.Rebuild.Editor.LevelAuthoring;
using Team5.Rebuild.Presentation;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using Team5.Rebuild.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Team5.Rebuild.Editor
{
    // Standalone recording fixtures. No campaign scene, prefab or build list is edited.
    public static class RecordingSceneBuilder
    {
        public const string Folder = "Assets/Rebuild/Scenes/Recording";
        private const string Menu = "Team5/Rebuild/Recording Scenes/";
        private static readonly string[] Names =
        {
            "01_Captain", "02_Aegis", "03_Frostweaver", "04_Warcaller",
            "05_PulseTrap", "06_FrostTrap", "07_MeteorTrap", "08_BoulderTrap", "09_Formation",
            "10_HealingCues", "11_LobberAttacks", "12_LaserTower", "13_IceLobber", "14_Flamethrower"
        };

        [MenuItem(Menu + "Create All 14 Scenes", false, 0)]
        public static void CreateAll()
        {
            if (!Ready()) return;
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EnsureFolder();
                for (int i = 0; i < Names.Length; i++)
                    if (!File.Exists(PathFor(i))) Build(i);
                AssetDatabase.SaveAssets();
                Debug.Log("Recording scenes ready: " + Folder + ". Open a scene from the Recording Scenes menu, then press Play.");
            }
            finally { if (setup.Length > 0) EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }
        [MenuItem(Menu + "Abilities/01 Captain - Call Backup")] private static void Captain() => Open(0);
        [MenuItem(Menu + "Abilities/02 Aegis - Guardian Ward")] private static void Aegis() => Open(1);
        [MenuItem(Menu + "Abilities/03 Frostweaver - Time Lock")] private static void Frostweaver() => Open(2);
        [MenuItem(Menu + "Abilities/04 Warcaller - Battle Cry")] private static void Warcaller() => Open(3);
        [MenuItem(Menu + "Traps/05 Pulse")] private static void Pulse() => Open(4);
        [MenuItem(Menu + "Traps/06 Frost")] private static void Frost() => Open(5);
        [MenuItem(Menu + "Traps/07 Meteor")] private static void Meteor() => Open(6);
        [MenuItem(Menu + "Traps/08 Boulder")] private static void Boulder() => Open(7);
        [MenuItem(Menu + "09 Formation - Preparation Grid")] private static void Formation() => Open(8);
        [MenuItem(Menu + "Feedback/10 Healing Cues")] private static void Healing() => Open(9);
        [MenuItem(Menu + "Feedback/11 Lobber Attacks")] private static void Lobber() => Open(10);
        [MenuItem(Menu + "New Content/12 Laser Tower")] private static void LaserTower() => Open(11);
        [MenuItem(Menu + "New Content/14 Flamethrower Tower")] private static void FlameTower() => Open(13);
        [MenuItem(Menu + "New Content/13 Ice Lobber")] private static void IceLobber() => Open(12);

        private static bool Ready()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            { Debug.LogWarning("Stop Play Mode before opening another recording scene."); return false; }
            return EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        }
        private static string PathFor(int i) => Folder + "/" + Names[i] + ".unity";
        private static void EnsureFolder()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Rebuild/Scenes", "Recording");
        }
        private static void Open(int i)
        {
            if (!Ready()) return;
            EnsureFolder();
            if (!File.Exists(PathFor(i))) Build(i);
            else EditorSceneManager.OpenScene(PathFor(i), OpenSceneMode.Single);
            if (i == 0) UpdateCaptainRoster(SceneManager.GetActiveScene());
            if (i == 13) UpdateFlamethrowerRecording(SceneManager.GetActiveScene());
        }

        // Also update previously generated Captain scenes without rebuilding their map or camera.
        private static void UpdateCaptainRoster(Scene scene)
        {
            if (scene.path != PathFor(0)) return;
            var session = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BattleSession>(true)).Single();
            var data = new SerializedObject(session);
            var members = Prop(data, "members");
            var changed = false;
            for (var j = members.arraySize - 1; j >= 0; j--)
            {
                var member = members.GetArrayElementAtIndex(j);
                if (member.FindPropertyRelative("role").intValue != (int)UnitRole.Tank) continue;
                members.DeleteArrayElementAtIndex(j);
                changed = true;
            }
            if (!changed) return;
            if (members.arraySize != 1 || members.GetArrayElementAtIndex(0).FindPropertyRelative("role").intValue != (int)UnitRole.Captain)
                throw new InvalidOperationException("Unexpected Captain recording roster; no changes saved.");
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(session);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save Captain recording roster.");
        }


        private static void UpdateFlamethrowerRecording(Scene scene)
        {
            if (scene.path != PathFor(13)) return;
            var session = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<BattleSession>(true)).Single();
            var tower = session.Towers.Single(t => t != null && !t.IsWall && !t.IsMinion);
            var data = new SerializedObject(tower);
            Float(data, "damage", .28f);
            Float(data, "attackInterval", FlamethrowerRules.TickInterval);
            Bool(data, "isAoe", true);
            Int(data, "attackArea", (int)AttackArea.ConeNegativeZ);
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.RecordPrefabInstancePropertyModifications(tower);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Unable to save Flamethrower recording scene.");
        }

        private static void Build(int i)
        {
            if (File.Exists(PathFor(i))) throw new IOException("Recording scene already exists: " + PathFor(i));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (i == 8)
            {
                var camera = new GameObject("Recording Camera", typeof(Camera)).GetComponent<Camera>();
                camera.tag = "MainCamera"; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.81f,.78f,.68f); camera.transform.position = Vector3.back * 10;
                new GameObject("Formation recording setup").AddComponent<RecordingFormationBoard>();
            }
            else
            {
                var draft = ScriptableObject.CreateInstance<MapDraft>();
                try { BuildBattle(i, scene, draft); }
                finally { Object.DestroyImmediate(draft); }
            }
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, PathFor(i))) throw new IOException("Unable to save " + PathFor(i));
            Debug.Log("Created " + PathFor(i));
        }

        private static void BuildBattle(int i, Scene scene, MapDraft draft)
        {
            bool trap = i >= 4 && i <= 7;
            bool healing = i == 9, lobber = i == 10, laser = i == 11, iceLobber = i == 12, flame = i == 13;
            bool newTowers = laser || flame;
            draft.ResetGrid(newTowers ? 22 : 18, 13);
            // Level 1 recording fixtures bypass campaign-only early-laser conversion.
            draft.levelNumber = trap ? 3 : 1;
            for (int z = 0; z < draft.length; z++)
                for (int x = 0; x < draft.width; x++)
                    draft.Paint(new Vector2Int(x,z), (int)(x >= 1 && x <= draft.width - 2 && z >= 4 && z <= 8 ? CellKind.Road : CellKind.Ground), 1);
            var start = new Vector2Int(newTowers ? 4 : 2,6); var goal = new Vector2Int(draft.width - 3,6);
            draft.Paint(start,(int)CellKind.Spawn,1); draft.Paint(goal,(int)CellKind.Goal,1);
            draft.AppendRoute(start); draft.AppendRoute(goal);

            bool hasTower = i == 1 || i == 2 || i == 3 || healing || newTowers;
            if (hasTower)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MapBuilderUtility.Kit + "Towers/Tower_Attack_1x1.prefab");
                if (newTowers)
                {
                    var p = new Vector2Int(4,9);
                    draft.Paint(p,(int)CellKind.TowerPlatform,1);
                    draft.PlaceTower(p,prefab,flame ? AttackArea.ConeNegativeZ : AttackArea.NegativeZ);
                }
                else
                {
                    var p = new Vector2Int(healing ? 2 : 4,9);
                    draft.Paint(p,(int)CellKind.TowerPlatform,1);
                    draft.PlaceTower(p,prefab,AttackArea.Circle);
                }
            }
            var session = MapBuilderUtility.Populate(draft,scene);
            var data = new SerializedObject(session);
            Set(data,"initialRoster",null);
            Bool(data,"useSceneRosterOnly",!healing); Bool(data,"autoStart",true); Bool(data,"logEvents",false);
            Bool(data,"squadCombat",true); Int(data,"formationSize",3); Int(data,"unitCount",6);
            Bool(data,"manualSquadMovement",false); Bool(data,"continuousSquadMovement",true);
            Bool(data,"restrictToTacticalRoad",true); Bool(data,"compactSquadMovement",false);
            Float(data,"continuousFormationSpacing",.86f); Float(data,"continuousSoldierRadius",.18f);
            Float(data,"continuousVisualFootprint",.38f); Float(data,"continuousMovementSpeedMultiplier",trap ? 1.45f : newTowers ? 1.22f : 1.28f);
            Float(data,"levelTimeMultiplier",1.16f); Int(data,"displayedLevelNumber",draft.levelNumber);

            var members = i switch
            {
                0 => new[]{ (UnitRole.Captain,4) },
                1 => new[]{ (UnitRole.Aegis,4), (UnitRole.Tank,7), (UnitRole.Attack,5), (UnitRole.Sniper,3) },
                2 => new[]{ (UnitRole.Frostweaver,4), (UnitRole.Tank,7) },
                3 => new[]{ (UnitRole.Warcaller,4), (UnitRole.Attack,7), (UnitRole.Vanguard,5), (UnitRole.Sniper,3) },
                9 => new[]{ (UnitRole.Tank,7), (UnitRole.Heal,1) },
                10 => new[]{ (UnitRole.Tank,4), (UnitRole.Tank,7) },
                11 => new[]{ (UnitRole.Tank,4) },
                13 => new[]{ (UnitRole.Tank,3), (UnitRole.Tank,4), (UnitRole.Tank,5) },
                12 => new[]{ (UnitRole.Tank,4), (UnitRole.Tank,7) },
                _ => new[]{ (UnitRole.Tank,4), (UnitRole.Attack,1), (UnitRole.Sniper,7) }
            };
            var list = data.FindProperty("members"); list.arraySize = members.Length;
            for (int j = 0; j < members.Length; j++)
            {
                var m = list.GetArrayElementAtIndex(j);
                m.FindPropertyRelative("enabled").boolValue = true;
                m.FindPropertyRelative("memberId").intValue = j + 1;
                m.FindPropertyRelative("slotId").intValue = members[j].Item2;
                m.FindPropertyRelative("role").intValue = (int)members[j].Item1;
                m.FindPropertyRelative("spawnTime").floatValue = 0;
            }
            data.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.RecordPrefabInstancePropertyModifications(session);

            var regularTowers = session.Towers.Where(t => t != null && !t.IsWall && !t.IsMinion).ToArray();
            for (var index = 0; index < regularTowers.Length; index++)
            {
                var tower = regularTowers[index];
                var td = new SerializedObject(tower);
                if (newTowers)
                {
                    Float(td,"maxHp",72f);
                    Float(td,"range",flame ? 4.8f : 6.2f);
                    Float(td,"damage",flame ? .28f : 1.1f);
                    Float(td,"attackInterval",flame ? FlamethrowerRules.TickInterval : 1.3f);
                    Float(td,"attackWidth",.6f);
                    Bool(td,"isAoe",flame);
                    Int(td,"attackArea",(int)(flame ? AttackArea.ConeNegativeZ : AttackArea.NegativeZ));
                }
                else
                {
                    Float(td,"maxHp",80); Float(td,"range",healing ? 3.0f : 5.0f); Float(td,"damage",healing ? 1.35f : .55f); Float(td,"attackInterval",healing ? 2.2f : 1.8f);
                    Float(td,"attackWidth",.6f); Bool(td,"isAoe",false); Int(td,"attackArea",(int)AttackArea.Circle);
                }
                td.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.RecordPrefabInstancePropertyModifications(tower);
            }

            if (trap)
            {
                var kind = i switch {4=>OpenStageThreat.ThreatKind.GroundTrap,5=>OpenStageThreat.ThreatKind.Freeze,
                    6=>OpenStageThreat.ThreatKind.Meteor,_=>OpenStageThreat.ThreatKind.Boulder};
                var go = new GameObject(Names[i]); go.transform.position = new Vector3(i == 7 ? 7 : 6,.035f,6);
                go.AddComponent<OpenStageThreat>().Configure(kind,i == 7 ? .73f : 1.85f,.6f,3.2f,Vector3.right);
            }
            if (healing || lobber || iceLobber)
            {
                BattleTower enemy = null;
                if (lobber || iceLobber)
                {
                    var cell = session.Grid.SceneCells.Single(c => Mathf.RoundToInt(c.TopCenter.x) == 4 && Mathf.RoundToInt(c.TopCenter.z) == 9);
                    var go = new GameObject(iceLobber ? "Recording Ice Lobber" : "Recording Fire Lobber");
                    go.transform.position = cell.TopCenter;
                    enemy = go.AddComponent<BattleTower>();
                    JsonUtility.FromJsonOverwrite("{\"isWall\":true,\"isMinion\":true,\"maxHp\":30,\"damage\":0,\"range\":0,\"attackInterval\":1,\"attackWidth\":0.9,\"attackArea\":5}", enemy);
                }
                session.gameObject.AddComponent<RecordingFeedbackShowcase>().Configure(healing, enemy, iceLobber);
            }

            var errors = session.ValidateConfiguration();
            if (errors.Count != 0) throw new InvalidOperationException(Names[i]+": "+string.Join(" | ",errors));
            var definition = session.CaptureDefinition();
            if (iceLobber && (definition.Towers.Count != 1 || !definition.Towers[0].IsMinion || definition.Members.Count != 2))
                throw new InvalidOperationException("Ice Lobber recording requires exactly one enemy minion and two Tanks.");
            if (newTowers && (definition.Towers.Count != 1 || (laser
                ? !SquadCombatRules.IsLaser(definition.Towers[0].Area) || definition.Towers[0].IsAoe
                : !FlamethrowerRules.IsFlame(definition.Towers[0]))))
                throw new InvalidOperationException("Recording fixture has the wrong tower attack type.");
            if (session.gameObject.GetComponent<RecordingBattleView>() == null) session.gameObject.AddComponent<RecordingBattleView>();
            var view = scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<BattlePresentation>(true)).Single();
            var vd = new SerializedObject(view); Bool(vd,"showUnitLevels",false); Bool(vd,"showTowerRanges",true);
            var catalogs=AssetDatabase.LoadAssetAtPath<CharacterSetCatalogs>("Assets/Rebuild/Resources/CharacterSetCatalogs.asset");
            if(catalogs != null && catalogs.TryGet(CharacterSetSelection.Default,out var entry))
                Set(vd,"roleVisuals",entry.roleVisuals);
            else Debug.LogWarning("Recording scene: character catalog missing; using the base unit prefab.");
            vd.ApplyModifiedPropertiesWithoutUndo(); PrefabUtility.RecordPrefabInstancePropertyModifications(view);

            var meadow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Rebuild/Materials/StageV7_Meadow.mat");
            if (meadow != null)
            {
                foreach (var cell in session.Grid.SceneCells)
                    foreach (var r in cell.GetComponentsInChildren<Renderer>(true))
                    { r.enabled=false; PrefabUtility.RecordPrefabInstancePropertyModifications(r); }
                var floor=GameObject.CreatePrimitive(PrimitiveType.Plane); floor.name="Recording meadow";
                floor.layer=2; floor.transform.position=new Vector3(draft.width * .5f - .5f,.242f,6); floor.transform.localScale=new Vector3(24,1,20);
                floor.GetComponent<Renderer>().sharedMaterial=meadow;
                Object.DestroyImmediate(floor.GetComponent<Collider>());
            }

            var camera=scene.GetRootGameObjects().SelectMany(r=>r.GetComponentsInChildren<Camera>(true)).First(c=>c.CompareTag("MainCamera"));
            foreach(var follow in camera.GetComponents<StageOverviewCamera>()) follow.enabled=false;
            foreach(var follow in camera.GetComponents<Level3SquadCamera>()) follow.enabled=false;
            camera.orthographic=true;
            camera.orthographicSize = healing ? 3.35f : (lobber || iceLobber) ? 3.8f : newTowers ? 4.05f : i==0 ? 3.4f : i==7 ? 5.4f : 4.65f;
            var focus = healing ? new Vector3(2,.45f,7.1f)
                : (lobber || iceLobber) ? new Vector3(3,.6f,7.25f)
                : newTowers ? new Vector3(4f,.55f,6.3f)
                : new Vector3(i==0 ? 2.5f : trap ? 5.1f : 3.65f,.45f,trap ? 6f : 7.1f);
            var rotation=Quaternion.Euler(63,0,0); camera.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*20,rotation);
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=new Color(.34f,.49f,.36f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(camera); PrefabUtility.RecordPrefabInstancePropertyModifications(camera.transform);
        }

        private static SerializedProperty Prop(SerializedObject obj,string name) => obj.FindProperty(name) ?? throw new InvalidOperationException("Missing field: "+name);
        private static void Set(SerializedObject obj,string name,Object value)=>Prop(obj,name).objectReferenceValue=value;
        private static void Bool(SerializedObject obj,string name,bool value)=>Prop(obj,name).boolValue=value;
        private static void Int(SerializedObject obj,string name,int value)=>Prop(obj,name).intValue=value;
        private static void Float(SerializedObject obj,string name,float value)=>Prop(obj,name).floatValue=value;
    }
}
