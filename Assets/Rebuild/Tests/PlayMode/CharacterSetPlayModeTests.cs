#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using Team5.Rebuild.Presentation;
using Team5.Rebuild.Presentation.LegacyUI;
using Team5.Rebuild.Session;
using Team5.Rebuild.Simulation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Team5.Rebuild.Tests
{
    public sealed class CharacterSetPlayModeTests
    {
        private const string Level1 = "Assets/Rebuild/Scenes/Level1GridBattle.unity";
        private const string CatgirlCatalog = "Assets/Rebuild/CatgirlFrontTest/RoleVisuals/CatgirlAllRoles.asset";
        private const string PaintSquadCatalog = "Assets/Rebuild/PaintSquad/RoleVisuals/PaintSquadAllRoles.asset";
        private Scene initial, opened;
        private CharacterSetPrefsScope prefs;

        [SetUp]
        public void SavePrefs() => prefs = new CharacterSetPrefsScope();

        // Level 1 serializes the Catgirl catalog plus a member override forcing the Catgirl Captain (member 110).
        [UnityTest]
        public IEnumerator Level1UsesTheSelectedSetIncludingTheOverriddenCaptain(
            [Values(CharacterSet.PaintSquad, CharacterSet.Catgirl)] CharacterSet set,
            [Values(UnitRole.Aegis, UnitRole.Sniper, UnitRole.Demolisher, UnitRole.Warcaller)] UnitRole additionalRole)
        {
            CharacterSetSelection.Set(set);
            initial = SceneManager.GetActiveScene(); Time.timeScale = 1;
            EditorSceneManager.LoadSceneInPlayMode(Level1, new LoadSceneParameters(LoadSceneMode.Additive));
            yield return null; yield return null;
            opened = SceneManager.GetSceneByPath(Level1); SceneManager.SetActiveScene(opened);
            foreach (var guide in opened.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LevelOneTutorial>())) guide.Skip();
            var owner = opened.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BattlePresentation>()).Single();
            var session = owner.Session;
            var fixture = new SerializedObject(session);
            fixture.FindProperty("initialRoster").objectReferenceValue = null;
            var roles = new[] { UnitRole.Captain, UnitRole.Attack, UnitRole.Tank, UnitRole.Frostweaver, UnitRole.Vanguard, additionalRole };
            var slots = new[] { 4, 3, 5, 1, 7, 0 };
            var members = fixture.FindProperty("members");
            members.arraySize = roles.Length;
            for (var i = 0; i < roles.Length; i++)
            {
                var member = members.GetArrayElementAtIndex(i);
                member.FindPropertyRelative("enabled").boolValue = true;
                member.FindPropertyRelative("memberId").intValue = 110 + i;
                member.FindPropertyRelative("slotId").intValue = slots[i];
                member.FindPropertyRelative("role").intValue = (int)roles[i];
                member.FindPropertyRelative("spawnTime").floatValue = 0;
            }
            fixture.ApplyModifiedPropertiesWithoutUndo();
            session.StartBattle();
            foreach (var guide in opened.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<LevelOneTutorial>())) guide.Skip();
            session.Simulation.SetPaused(false); session.AdvancePlaybackFrame(.05f);
            yield return null; yield return null;
            session.Simulation.SetPaused(true);

            var serialized = new SerializedObject(owner).FindProperty("roleVisuals").objectReferenceValue;
            Assert.That(AssetDatabase.GetAssetPath(serialized), Is.EqualTo(CatgirlCatalog), "the scene asset itself is unchanged");
            Assert.That(AssetDatabase.GetAssetPath(owner.EffectiveRoleVisuals),
                Is.EqualTo(set == CharacterSet.PaintSquad ? PaintSquadCatalog : CatgirlCatalog));
            Assert.That(owner.TryGetView(110, out var captain), Is.True);
            Assert.That(owner.TryGetView(111, out var attack), Is.True);
            Assert.That(owner.TryGetView(112, out var tank), Is.True);
            Assert.That(tank.State.Role, Is.EqualTo(UnitRole.Tank));
            Assert.That(owner.TryGetView(113, out var frostweaver), Is.True);
            Assert.That(frostweaver.State.Role, Is.EqualTo(UnitRole.Frostweaver));
            Assert.That(owner.TryGetView(114, out var vanguard), Is.True);
            Assert.That(vanguard.State.Role, Is.EqualTo(UnitRole.Vanguard));
            Assert.That(owner.TryGetView(115, out var additionalView), Is.True);
            Assert.That(additionalView.State.Role, Is.EqualTo(additionalRole));
            foreach (var view in new[] { captain, attack, tank, frostweaver, vanguard, additionalView })
            {
                if (set == CharacterSet.PaintSquad)
                {
                    Assert.That(view.GetComponent<PaintSquadUnitAnimation>(), Is.Not.Null, view.State.Role.ToString());
                    Assert.That(view.GetComponent<FWUnitVisual>(), Is.Null);
                }
                else
                {
                    Assert.That(view.GetComponent<FWUnitVisual>(), Is.Not.Null, view.State.Role.ToString());
                    Assert.That(view.GetComponent<PaintSquadUnitAnimation>(), Is.Null);
                }
            }
            if (set == CharacterSet.PaintSquad)
                Assert.That(captain.GetComponent<PaintSquadUnitAnimation>().CharacterAnimator.runtimeAnimatorController.name, Is.EqualTo("Hero"),
                    "the Captain must be the Paint Squad Captain (Hero), not the scene's Catgirl override");
            else
            {
                var crownModel = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Rebuild/SilverPinaforeCrown/SilverPinaforeCrown.prefab");
                Assert.That(crownModel, Is.Not.Null);
                Assert.That(owner.EffectiveRoleVisuals.TryGet(UnitRole.Captain, out var captainPrefab), Is.True);
                Assert.That(captainPrefab, Is.SameAs(crownModel.GetComponent<UnitView>()));
                var captainAnimator = captain.GetComponent<FWUnitVisual>().ActiveAnimator;
                Assert.That(captainAnimator.runtimeAnimatorController,
                    Is.SameAs(crownModel.GetComponentInChildren<Animator>(true).runtimeAnimatorController));
                Assert.That(captainAnimator.GetComponentsInChildren<SpriteRenderer>()
                    .Any(sprite => sprite.enabled && sprite.name == "Crown"), Is.True);
                var redHalo = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rebuild/RedHalo/RedHalo.prefab");
                Assert.That(redHalo, Is.Not.Null);
                Assert.That(owner.EffectiveRoleVisuals.TryGet(UnitRole.Attack, out var attackPrefab), Is.True);
                Assert.That(attackPrefab, Is.SameAs(redHalo.GetComponent<UnitView>()));
                var attackAnimator = attack.GetComponent<FWUnitVisual>().ActiveAnimator;
                Assert.That(attackAnimator.runtimeAnimatorController.name, Is.EqualTo("RedHalo"));
                Assert.That(attackAnimator.GetComponentsInChildren<SpriteRenderer>()
                    .Any(sprite => sprite.enabled && sprite.name == "Halo"), Is.True);
                var tankModel = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/Rebuild/SilverPinaforeTank/SilverPinaforeTank.prefab");
                Assert.That(tankModel, Is.Not.Null);
                Assert.That(owner.EffectiveRoleVisuals.TryGet(UnitRole.Tank, out var tankPrefab), Is.True);
                Assert.That(tankPrefab, Is.SameAs(tankModel.GetComponent<UnitView>()));
                var tankAnimator = tank.GetComponent<FWUnitVisual>().ActiveAnimator;
                Assert.That(tankAnimator.runtimeAnimatorController, Is.SameAs(
                    tankModel.GetComponentInChildren<Animator>(true).runtimeAnimatorController));
                var frostBeads = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rebuild/FrostBeads/FrostBeads.prefab");
                Assert.That(frostBeads, Is.Not.Null);
                Assert.That(owner.EffectiveRoleVisuals.TryGet(UnitRole.Frostweaver, out var frostweaverPrefab), Is.True);
                Assert.That(frostweaverPrefab, Is.SameAs(frostBeads.GetComponent<UnitView>()));
                Assert.That(frostweaver.GetComponent<FWUnitVisual>().ActiveAnimator.runtimeAnimatorController,
                    Is.SameAs(frostBeads.GetComponentInChildren<Animator>(true).runtimeAnimatorController));
                var indigo = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Rebuild/IndigoHorns/IndigoHorns.prefab");
                Assert.That(indigo, Is.Not.Null);
                Assert.That(owner.EffectiveRoleVisuals.TryGet(UnitRole.Vanguard, out var vanguardPrefab), Is.True);
                Assert.That(vanguardPrefab, Is.SameAs(indigo.GetComponent<UnitView>()));
                Assert.That(vanguard.GetComponent<FWUnitVisual>().ActiveAnimator.runtimeAnimatorController,
                    Is.SameAs(indigo.GetComponentInChildren<Animator>(true).runtimeAnimatorController));
                var modelName = additionalRole switch
                {
                    UnitRole.Sniper => "CyanHalo",
                    UnitRole.Demolisher => "AmberEars",
                    UnitRole.Warcaller => "SilverPinaforeWarcaller",
                    _ => "IndigoAegis"
                };
                var additionalModel = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Rebuild/{modelName}/{modelName}.prefab");
                Assert.That(additionalModel, Is.Not.Null);
                Assert.That(owner.EffectiveRoleVisuals.TryGet(additionalRole, out var additionalPrefab), Is.True);
                Assert.That(additionalPrefab, Is.SameAs(additionalModel.GetComponent<UnitView>()));
                Assert.That(additionalView.GetComponent<FWUnitVisual>().ActiveAnimator.runtimeAnimatorController,
                    Is.SameAs(additionalModel.GetComponentInChildren<Animator>(true).runtimeAnimatorController));
                Assert.That(session.GetComponent<WorldZSceneSorting>(), Is.Not.Null);
                yield return new WaitForSecondsRealtime(.6f);
                var road = owner.GetComponentInChildren<TacticalRoadView>().GetComponent<MeshRenderer>();
                Assert.That(road.sortingOrder, Is.LessThan(WorldZSceneSorting.Order(300f)),
                    "The road must keep a lower sorting order than all world-Z characters after a scene scan.");
                Assert.That(road.sortingOrder, Is.LessThan(captain.GetComponentInChildren<SortingGroup>().sortingOrder));
            }
        }

        [UnityTest]
        public IEnumerator SelectScreenStoresTheTappedSetAndContinues()
        {
            CharacterSetSelection.Set(CharacterSet.PaintSquad);
            CharacterSet? continued = null;
            var screen = CharacterSelectScreen.Show(set => continued = set);
            yield return null;
            Assert.That(CharacterSelectScreen.Active, Is.SameAs(screen));
            Assert.That(CharacterSelectScreen.Show(_ => { }), Is.SameAs(screen), "a second Start Game tap reuses the open screen");
            var texts = screen.GetComponentsInChildren<TMPro.TMP_Text>().Select(t => t.text).ToArray();
            Assert.That(texts, Does.Contain(CharacterSelectScreen.Title));
            Assert.That(texts, Does.Contain("PAINT SQUAD"));
            Assert.That(texts, Does.Contain("ANIME SQUAD"));
            foreach (var set in new[] { CharacterSet.PaintSquad, CharacterSet.Catgirl })
            {
                var card = screen.CardButton(set);
                Assert.That(card, Is.Not.Null, set.ToString());
                var preview = card.transform.GetComponentsInChildren<UnityEngine.UI.Image>().FirstOrDefault(i => i.name == "Captain Preview");
                Assert.That(preview, Is.Not.Null); Assert.That(preview.sprite, Is.Not.Null);
            }
            screen.CardButton(CharacterSet.Catgirl).onClick.Invoke();
            yield return null;
            Assert.That(continued, Is.EqualTo(CharacterSet.Catgirl));
            Assert.That(CharacterSetSelection.Current, Is.EqualTo(CharacterSet.Catgirl));
            Assert.That(PlayerPrefs.GetString(CharacterSetSelection.PrefsKey), Is.EqualTo("Catgirl"));
            Assert.That(CharacterSelectScreen.Active, Is.Null);
            Assert.That(screen == null, Is.True, "the screen closes after a pick");
        }

        [UnityTearDown]
        public IEnumerator Close()
        {
            try
            {
                Time.timeScale = 1;
                if (CharacterSelectScreen.Active != null) CharacterSelectScreen.Active.Close();
                var owner = opened.IsValid() && opened.isLoaded ? opened.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<BattleSession>()).FirstOrDefault() : null;
                if (owner != null && owner.Simulation != null) owner.Simulation.SetPaused(true);
                if (initial.IsValid() && initial.isLoaded) SceneManager.SetActiveScene(initial);
                if (opened.IsValid() && opened.isLoaded) yield return SceneManager.UnloadSceneAsync(opened);
                opened = default;
            }
            finally
            {
                // Runs even if the scene unload throws, so the PlayerPrefs scope is always restored.
                prefs.Dispose();
            }
        }
    }
}
#endif
