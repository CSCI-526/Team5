using System.Collections;
using System.Collections.Generic;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using Team5.Rebuild.World;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Team5.Rebuild.Presentation.LegacyUI
{
    // Loads the actual upcoming Scene temporarily, without simulation or battle UI.
    public sealed class LegacyNextLevelPreview : MonoBehaviour
    {
        private const int PreviewLayer = 31;
        private const float Left = -536f;
        private static readonly Vector2 CardSize = new Vector2(1136f, 652f);
        private static readonly Vector2 MapCenter = new Vector2(0f, 4f);
        private static readonly Vector2 MapSize = new Vector2(1072f, 480f);
        private static readonly Quaternion BoardRotation = Quaternion.Euler(90f, 0f, 0f);
        private static readonly Color DimColor = LegacyUiKit.DimColor;

        private readonly List<TowerRangeView> ranges = new List<TowerRangeView>();
        private readonly List<Camera> strippedCameras = new List<Camera>();
        private LegacyUpgradeScene owner;
        private string path;
        private Scene scene;
        private AsyncOperation load;
        private RectTransform overlayRoot;
        private RawImage image;
        private TMP_Text status;
        private TMP_Text facts;
        private Button startButton;
        private RenderTexture texture;
        private Texture2D fallbackTexture;
        private Camera previewCamera;
        private NextMapData data;
        private bool closed, loadRunning = true, finishing, ended, neutralized;

        public bool IsReady { get; private set; }
        public Scene LoadedScene => scene;

        public static LegacyNextLevelPreview Open(LegacyUpgradeScene owner)
        {
            if (!Application.CanStreamedLevelBeLoaded(BattleSceneFlow.NextBattleScenePath) || !BattleSceneFlow.TryBeginLevelPreview()) return null;
            var host = new GameObject("Next Level Preview", typeof(RectTransform));
            var view = host.AddComponent<LegacyNextLevelPreview>();
            view.owner = owner;
            view.path = BattleSceneFlow.NextBattleScenePath;
            view.StripPreviewLayer();
            view.Build();
            SceneManager.sceneLoaded += view.OnPreviewSceneLoaded;
            view.StartCoroutine(view.LoadMap());
            return view;
        }

        private void Update()
        {
            if (startButton != null) startButton.interactable = !closed && owner != null && owner.CanStartWave;
        }

        private void Build()
        {
            LegacyUiKit.CreateCanvas(gameObject, 500, new Vector2(1280f, 720f), 0f);
            var dim = LegacyUiKit.CreateImage(transform, "Dim", Vector2.zero, Vector2.zero, DimColor);
            LegacyUiKit.Stretch(dim.rectTransform);
            dim.raycastTarget = true;
            // Cream Paint Squad board; the map sits in a recessed slate well.
            var frame = LegacyUiKit.CreateImage(transform, "Card Frame", new Vector2(0f, -3f), CardSize + new Vector2(10f, 16f), LegacyUiKit.CardRimColor, 24);
            LegacyUiKit.Panel(frame);
            LegacyUiKit.CreateShadow(frame.rectTransform);
            var card = LegacyUiKit.CreateImage(transform, "Card", Vector2.zero, CardSize, LegacyUiKit.CardColor, 20).rectTransform;
            BuildHeader(card);
            var close = LegacyUiKit.MakeButton(LegacyUiKit.CreateCircle(card, "Close", new Vector2(514f, 282f), 48f, LegacyUiKit.ButtonSlate));
            if (LegacyUiKit.CreateIcon(close.transform, "Icon", "close", new Vector2(0f, 2f), 28f) == null)
                LegacyUiKit.CreateText(close.transform, "Label", "X", Vector2.zero, new Vector2(44f, 40f), 22, Color.white, FontStyles.Bold);
            close.onClick.AddListener(Close);
            LegacyUiKit.CreateImage(card, "Map Frame", MapCenter, MapSize + new Vector2(8f, 8f), LegacyUiKit.CardRimColor, 14);
            var panel = LegacyUiKit.CreateImage(card, "Map Panel", MapCenter, MapSize, LegacyUiKit.SlateDark, 10);
            panel.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var map = new GameObject("Map", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            map.transform.SetParent(panel.transform, false);
            image = map.GetComponent<RawImage>();
            LegacyUiKit.Stretch(image.rectTransform);
            image.raycastTarget = false;
            image.enabled = false;
            overlayRoot = LegacyUiKit.CreateRect(panel.transform, "Overlay", Vector2.zero, MapSize);
            overlayRoot.gameObject.SetActive(false);
            status = LegacyUiKit.CreateText(panel.transform, "Status", "Loading map...", Vector2.zero, new Vector2(700f, 60f), 24, LegacyUiKit.MutedColor);
            NextMapOverlay.Legend(card, new Vector2(Left, -280f));
            LabeledButton(card, "Back", "BACK", new Vector2(247f, -280f), new Vector2(130f, 52f), LegacyUiKit.ButtonSlate, Color.white, 22, true)
                .onClick.AddListener(Close);
            startButton = LabeledButton(card, "Start Wave", "START WAVE", new Vector2(431f, -280f), new Vector2(210f, 52f), LegacyUiKit.Green, Color.white, 26, true);
            startButton.onClick.AddListener(StartWave);
        }

        private void BuildHeader(RectTransform card)
        {
            var name = BattleSceneFlow.IsTestRun ? "TEST LEVEL" : "LEVEL " + Mathf.Max(1, BattleSceneFlow.NextBattleLevelNumber);
            var title = LeftText(card, "Title", name, Left, 282f, 34, LegacyUiKit.Ink, FontStyles.Bold);
            var x = Left + title.GetPreferredValues(name).x + 26f;
            LegacyUiKit.CreateHeartIcon(card, Vector2.zero, 0.8f);
            var heart = (RectTransform)card.Find("Heart Icon");
            heart.anchorMin = heart.anchorMax = heart.pivot = new Vector2(0.5f, 0.5f);
            heart.anchoredPosition = new Vector2(x, 282f);
            var lives = BattleSceneFlow.CurrentLevelLivesRemaining + "/" + BattleSession.DefaultLivesPerLevel;
            var livesLabel = LeftText(card, "Lives", lives, x + 14f, 281f, 22, LegacyUiKit.Ink, FontStyles.Bold);
            facts = LeftText(card, "Facts", string.Empty, x + 14f + livesLabel.GetPreferredValues(lives).x + 22f, 281f, 18, LegacyUiKit.InkMuted, FontStyles.Normal);
        }

        private static TMP_Text LeftText(Transform parent, string name, string text, float left, float y, float size, Color color, FontStyles style)
        {
            const float width = 600f;
            var label = LegacyUiKit.CreateText(parent, name, text, new Vector2(left + width / 2f, y), new Vector2(width, 44f), size, color, style);
            label.alignment = TextAlignmentOptions.Left;
            return label;
        }

        private static Button LabeledButton(Transform parent, string name, string text, Vector2 position, Vector2 size, Color fill, Color ink, float fontSize, bool bold)
        {
            var button = LegacyUiKit.CreateButton(parent, name, position, size, fill, 14);
            LegacyUiKit.CreateText(button.transform, "Label", text, new Vector2(0f, 3f), size, fontSize, ink, bold ? FontStyles.Bold : FontStyles.Normal);
            return button;
        }

        private void StartWave()
        {
            if (owner != null) owner.StartWave();
        }

        private void OnPreviewSceneLoaded(Scene loaded, LoadSceneMode mode)
        {
            if (loaded.path != path) return;
            SceneManager.sceneLoaded -= OnPreviewSceneLoaded;
            scene = loaded;
            Neutralize();
        }

        private void Neutralize()
        {
            if (neutralized || !scene.IsValid() || !scene.isLoaded) return;
            neutralized = true;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var behaviour in root.GetComponentsInChildren<Behaviour>(true)) behaviour.enabled = false;
                foreach (var collider in root.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = PreviewLayer;
            }
        }

        private IEnumerator LoadMap()
        {
            try { load = SceneManager.LoadSceneAsync(path, LoadSceneMode.Additive); }
            catch (System.Exception error) { status.text = "Unable to load map."; Debug.LogException(error, this); }
            if (load == null) { loadRunning = false; if (closed) yield return Finish(); yield break; }
            yield return load;
            if (!scene.IsValid()) scene = SceneManager.GetSceneByPath(path);
            Neutralize();
            if (closed) { loadRunning = false; yield return Finish(); yield break; }
            var prepared = false;
            try { prepared = PrepareMap(); }
            catch (System.Exception error) { Debug.LogWarning("Scene-art preview failed for " + path + ": " + error, this); }
            if (!prepared)
            {
                try { prepared = PrepareFallback(); }
                catch (System.Exception error) { Debug.LogException(error, this); }
            }
            if (!prepared) { loadRunning = false; status.text = "Map preview unavailable"; yield break; }
            yield return null; // Let the camera render once before displaying its texture.
            loadRunning = false;
            if (closed) { yield return Finish(); yield break; }
            image.texture = fallbackTexture != null ? (Texture)fallbackTexture : texture;
            image.enabled = true;
            status.gameObject.SetActive(false);
            overlayRoot.gameObject.SetActive(true);
            IsReady = true;
        }

        private bool PrepareMap()
        {
            data = NextMapData.Capture(scene);
            if (!data.HasMap) { Debug.LogWarning("Preview has no logical grid or route: " + path, this); return false; }
            var tactical = false;
            foreach (var sceneRoot in scene.GetRootGameObjects())
            {
                var battle = sceneRoot.GetComponentInChildren<BattleSession>(true);
                if (battle == null) continue;
                tactical = battle.UsesTacticalRoad;
                try
                {
                    var road = TacticalRoadView.Create(battle, sceneRoot.transform, PreviewLayer);
                    if (tactical && (road == null || road.GetComponent<MeshRenderer>() == null)) return false;
                }
                catch (System.Exception error)
                {
                    // Geometry can still be previewed from the authored cells if the decorative shader fails.
                    Debug.LogWarning("Preview road art failed: " + error.Message, this);
                    return false;
                }
                break;
            }
            for (var i = 0; i < data.Towers.Count; i++)
            {
                var rangeObject = new GameObject("Preview Tower Range " + (i + 1));
                SceneManager.MoveGameObjectToScene(rangeObject, scene);
                var range = rangeObject.AddComponent<TowerRangeView>();
                range.BindPreview(data.Towers[i].Definition);
                foreach (var child in rangeObject.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = PreviewLayer;
                ranges.Add(range);
            }
            var projection = NextMapProjection.Fit(BoardRotation, FitPoints(), MapSize, 8f, 30f, 8f);
            var height = Mathf.Clamp(Mathf.RoundToInt(MapSize.y * Screen.width / 1280f), 270, 1080);
            var width = Mathf.RoundToInt(height * MapSize.x / MapSize.y);
            texture = new RenderTexture(width, height, 24) { name = "Next Map", antiAliasing = 1 };
            if (!texture.Create()) { Debug.LogWarning("Preview render texture creation failed: " + path, this); return false; }
            var cameraObject = new GameObject("Preview Camera");
            SceneManager.MoveGameObjectToScene(cameraObject, scene);
            previewCamera = cameraObject.AddComponent<Camera>();
            previewCamera.targetTexture = texture;
            previewCamera.cullingMask = 1 << PreviewLayer;
            previewCamera.clearFlags = CameraClearFlags.SolidColor;
            previewCamera.backgroundColor = LegacyUiKit.CellColor;
            projection.Apply(previewCamera);
            var lightObject = new GameObject("Preview Light");
            SceneManager.MoveGameObjectToScene(lightObject, scene);
            var lightSource = lightObject.AddComponent<Light>();
            lightSource.type = LightType.Directional;
            lightSource.intensity = 1.2f;
            lightSource.cullingMask = 1 << PreviewLayer;
            lightSource.shadows = LightShadows.None;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            var count = data.Towers.Count;
            facts.text = count + (count == 1 ? " tower" : " towers") +
                (tactical ? "  |  TACTICAL ROAD" : "  |  CLICK ROUTE") +
                "  |  CLICK TO MOVE";
            overlayRoot.gameObject.SetActive(true);
            overlayRoot.gameObject.AddComponent<NextMapOverlay>().Build(data, projection, ranges);
            overlayRoot.gameObject.SetActive(false);
            return true;
        }

        private bool PrepareFallback()
        {
            if (data == null) data = NextMapData.Capture(scene);
            if (!data.HasMap) return false;
            if (previewCamera != null) { previewCamera.enabled = false; previewCamera.targetTexture = null; }
            foreach (Transform child in overlayRoot) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            var oldOverlay = overlayRoot.GetComponent<NextMapOverlay>();
            if (oldOverlay != null) Destroy(oldOverlay);
            var projection = NextMapProjection.Fit(BoardRotation, FitPoints(), MapSize, 8f, 30f, 8f);
            // A 2D tactical board from the authoritative saved scene, not a stale screenshot.
            // Pixel centers map back to the same XZ positions used by the overlay and combat.
            const int height = 320;
            var width = Mathf.RoundToInt(height * MapSize.x / MapSize.y);
            var cells = new Dictionary<Vector2Int, NextMapTile>();
            foreach(var tile in data.Tiles)
            {
                var key=new Vector2Int(Mathf.RoundToInt(tile.Position.x),Mathf.RoundToInt(tile.Position.z));
                if(!cells.TryGetValue(key,out var old) || old.Position.y<tile.Position.y)cells[key]=tile;
            }
            var origin=projection.ToPanel(Vector3.zero);
            var pixels=new Color32[width*height];
            var road=new Color(.73f,.67f,.49f); var grass=new Color(.28f,.40f,.31f);
            var rock=new Color(.19f,.27f,.24f); var pad=new Color(.53f,.55f,.48f);
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                var p=new Vector2((x+.5f)/width*MapSize.x-MapSize.x*.5f,(y+.5f)/height*MapSize.y-MapSize.y*.5f);
                var pos=(p-origin)/projection.PixelsPerUnit;
                var key=new Vector2Int(Mathf.FloorToInt(pos.x+.5f),Mathf.FloorToInt(pos.y+.5f));
                var color=LegacyUiKit.SlateDark;
                if(cells.TryGetValue(key,out var tile))
                    color=tile.Kind==CellKind.Obstacle?rock:tile.Kind==CellKind.TowerPlatform?pad:tile.Kind==CellKind.Ground?grass:road;
                var world=new Vector3(pos.x,0,pos.y);
                foreach(var tower in data.Towers)
                {
                    var d=tower.Definition; if(d.IsWall)continue;
                    var off=world-d.Position;
                    if(SquadCombatRules.Contains(off,d.Area,d.Range,d.AttackWidth))
                        color=Color.Lerp(color,SquadCombatRules.IsLaser(d.Area)?new Color(1f,.3f,.25f):new Color(.16f,.55f,1f),.35f);
                    if(off.x*off.x+off.z*off.z<.45f*.45f)color=new Color(.15f,.34f,.60f);
                }
                pixels[y*width+x]=color;
            }
            fallbackTexture=new Texture2D(width,height,TextureFormat.RGBA32,false) { name="Logical map preview",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp };
            fallbackTexture.SetPixels32(pixels); fallbackTexture.Apply(false,true);
            facts.text=data.Towers.Count+" towers  |  TACTICAL MAP  |  CLICK TO MOVE";
            overlayRoot.gameObject.SetActive(true);
            overlayRoot.gameObject.AddComponent<NextMapOverlay>().Build(data,projection,new List<TowerRangeView>());
            overlayRoot.gameObject.SetActive(false);
            return true;
        }

        private IEnumerable<Vector3> FitPoints()
        {
            foreach (var corner in Corners(data.Cells)) yield return corner;
            foreach (var threat in data.Threats)
                foreach (var corner in Corners(threat.Footprint)) yield return corner;
            foreach (var tower in data.Towers)
            {
                if (tower.HasModel)
                    foreach (var corner in Corners(tower.Model)) yield return corner;
                var lane = tower.Lane;
                foreach (var corner in Corners(new Bounds(lane.center + Vector3.up * 0.035f, lane.size))) yield return corner;
            }
        }

        private static IEnumerable<Vector3> Corners(Bounds bounds)
        {
            for (var x = -1; x <= 1; x += 2)
                for (var y = -1; y <= 1; y += 2)
                    for (var z = -1; z <= 1; z += 2)
                        yield return bounds.center + Vector3.Scale(bounds.extents, new Vector3(x, y, z));
        }

        private void StripPreviewLayer()
        {
            foreach (var camera in FindObjectsByType<Camera>(FindObjectsSortMode.None))
            {
                if ((camera.cullingMask & (1 << PreviewLayer)) == 0) continue;
                camera.cullingMask &= ~(1 << PreviewLayer);
                strippedCameras.Add(camera);
            }
        }

        private void RestoreLayer()
        {
            foreach (var camera in strippedCameras)
                if (camera != null) camera.cullingMask |= 1 << PreviewLayer;
            strippedCameras.Clear();
        }

        public void Close()
        {
            if (closed) return;
            closed = true;
            IsReady = false;
            if (!loadRunning) StartCoroutine(Finish());
        }

        private IEnumerator Finish()
        {
            if (finishing) yield break;
            finishing = true;
            if (previewCamera != null) previewCamera.enabled = false;
            image.enabled = false;
            overlayRoot.gameObject.SetActive(false);
            status.gameObject.SetActive(true);
            status.text = "Closing preview...";
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            BattleSceneFlow.EndLevelPreview(path);
            ended = true;
            RestoreLayer();
            if (owner != null) owner.OnNextLevelPreviewClosed();
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnPreviewSceneLoaded;
            RestoreLayer();
            if (previewCamera != null) { previewCamera.enabled = false; previewCamera.targetTexture = null; }
            if (texture != null) { texture.Release(); Destroy(texture); }
            if (fallbackTexture != null) Destroy(fallbackTexture);
            if (ended) return;
            if (scene.IsValid() && scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
            if (load != null && !load.isDone)
            {
                var pendingPath = path;
                UnityEngine.Events.UnityAction<Scene, LoadSceneMode> cleanup = null;
                cleanup = (loaded, mode) =>
                {
                    if (loaded.path != pendingPath) return;
                    SceneManager.sceneLoaded -= cleanup;
                    foreach (var root in loaded.GetRootGameObjects()) root.SetActive(false);
                    SceneManager.UnloadSceneAsync(loaded);
                    BattleSceneFlow.EndLevelPreview(pendingPath);
                };
                SceneManager.sceneLoaded += cleanup;
            }
            else BattleSceneFlow.EndLevelPreview(path);
        }
    }
}
