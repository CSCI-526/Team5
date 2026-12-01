using Team5.Rebuild.Simulation;
using UnityEngine;
using TMPro;

namespace Team5.Rebuild.Presentation.LegacyUI
{
    public static class LegacyUnitIntroductionUI
    {
        /// <summary>
        /// Builds a unit card. Compact cards (Unit Storage) show identity only; the full
        /// stats live behind a click in the upgrade screen's unit details panel.
        /// </summary>
        public static TMP_Text Build(Transform panel, UnitDefinition stats, bool showAvailability = true, bool compact = false)
        {
            var role = stats.Role;
            var rarityColor = LegacyUnitLooks.RarityColor(stats.Rarity);
            // Compact cards drop the stat block, so lower the identity block to keep it centered.
            var y = compact ? -25f : 0f;

            // Paint Squad card art: the portrait on a big rarity disc with a rarity ring, larger than the old
            // emblem so the role reads at a glance in the small storage cards.
            var emblemY = compact ? 56f : 74f;
            var diameter = compact ? 100f : 88f;
            LegacyUiKit.CreateCircle(panel, "Emblem Ring", new Vector2(0, emblemY), diameter, rarityColor);
            var face = LegacyUiKit.CreateCircle(panel, "Emblem", new Vector2(0, emblemY), diameter - 8f, Color.Lerp(rarityColor, Color.white, 0.55f));
            LegacyUnitIconUI.Create(face.transform, new Vector2(0, -diameter * 0.04f), diameter * 2f).SetType(role);

            LegacyUiKit.CreateText(panel, "Name", $"{LegacyUnitLooks.Name(role)}  Lv.{stats.Level}", new Vector2(0, 18 + y), new Vector2(200, 24), 19,
                LegacyUiKit.Ink, FontStyles.Bold, 1);

            LegacyUiKit.CreateText(panel, "Rarity", stats.Rarity.ToString().ToUpperInvariant(), new Vector2(0, -2 + y), new Vector2(200, 18), 14,
                LegacyUiKit.Darker(rarityColor, 0.85f), FontStyles.Bold, 2);

            var status = showAvailability
                ? LegacyUiKit.CreateText(panel, "Availability", "", new Vector2(0, -20 + y), new Vector2(200, 20), 14, LegacyUiKit.InkMuted)
                : null;

            if (compact)
            {
                LegacyUiKit.CreateImage(panel, "Divider", new Vector2(0, -78), new Vector2(160, 3), LegacyUiKit.CardLineColor, 1.5f);
                LegacyUiKit.CreateText(panel, "Details Hint", "CLICK FOR DETAILS", new Vector2(0, -100), new Vector2(200, 20), 14,
                    LegacyUiKit.Blue, FontStyles.Bold, 2);
                return status;
            }

            LegacyUiKit.CreateText(panel, "Role", ShortDescription(role), new Vector2(0, -38), new Vector2(200, 18), 13, LegacyUiKit.InkMuted);
            LegacyUiKit.CreateImage(panel, "Divider", new Vector2(0, -54), new Vector2(160, 3), LegacyUiKit.CardLineColor, 1.5f);

            var isAttacker = SquadCombatRules.CanAttackTowers(role);
            var isLegendary = SquadCombatRules.IsLegendaryRole(role);
            var key = isLegendary ? "SKILL" : isAttacker ? "ATK" : role == UnitRole.Tank ? "DEF" : "HEAL";
            var value = isLegendary ? "ACTIVE"
                : isAttacker ? $"{stats.Damage:0.##}"
                : role == UnitRole.Tank ? $"{stats.Defense * 100:0}%"
                : $"{stats.HealFractionPerPulse * 100f:0.#}%/2s";

            BuildStat(panel, key, value, -76);
            BuildStat(panel, "HP", $"{stats.MaxHp:0.##}", -104);
            return status;
        }

        public static string ShortDescription(UnitRole role) => role switch
        {
            UnitRole.Captain => "Formation skill / unique",
            UnitRole.Frostweaver => "4 cold hits freeze enemy",
            UnitRole.Warcaller => "Boost ally tower damage",
            UnitRole.Aegis => "Block 2 hits per ally",
            UnitRole.Tank => "Heavy frontline shield",
            UnitRole.Heal => "Heals entire squad",
            UnitRole.Sniper => "Long-range tower hunter",
            UnitRole.Vanguard => "Armored bruiser / ATK+DEF",
            UnitRole.Demolisher => "2.25x Siege DMG vs Towers",
            _ => "1.5x DMG vs Towers"
        };

        public static string LongDescription(UnitDefinition unit) => unit.Role switch
        {
            UnitRole.Attack => "A steady tower breaker with fast attacks and 1.5x damage against towers. Place it where it can fire while tougher teammates take the hits.",
            UnitRole.Tank => "High health and damage reduction help this unit absorb incoming fire. Protect teammates through positioning. It cannot attack or taunt enemies.",
            UnitRole.Heal => $"Restores {unit.HealFractionPerPulse * 100f:0.#}% of each other teammate's max HP every 2 seconds, from any formation slot. Cannot heal itself.",
            UnitRole.Sniper => "The longest attack range in the squad, with powerful shots and 1.85x damage against towers. Its low health makes safe positioning essential.",
            UnitRole.Vanguard => "An armored fighter that combines damage reduction with tower attacks. Useful in positions that need to absorb damage while helping break towers.",
            UnitRole.Demolisher => "A siege specialist dealing 2.25x damage against towers. Its attacks hit one tower at a time. Keep it protected and within range to make the most of its damage.",
            UnitRole.Captain or UnitRole.Frostweaver or UnitRole.Warcaller or UnitRole.Aegis =>
                LegendarySkillRules.Description(unit.Role, unit.Level),
            _ => "Arrange this unit in your squad before starting the next battle."
        };

        private static void BuildStat(Transform panel, string name, string value, float y)
        {
            var size = new Vector2(148, 24);
            var label = LegacyUiKit.CreateText(panel, "Stat", name, new Vector2(0, y), size, 15, LegacyUiKit.InkMuted, FontStyles.Bold, 2);
            label.alignment = TextAlignmentOptions.Left;
            var number = LegacyUiKit.CreateText(panel, "Value", value, new Vector2(0, y), size, 19, LegacyUiKit.Ink, FontStyles.Bold);
            number.alignment = TextAlignmentOptions.Right;
        }
    }

    public class LegacyUnitIconUI : MonoBehaviour
    {
        private const float ShadowAlpha = 0.5f;
        // Portrait edge in world units; the block icon's outline is 0.4 to 0.44, the portrait has transparent margins.
        public const float PortraitSize = 0.56f;
        private static readonly Vector2 shadowOffset = new Vector2(0.03f, -0.05f);

        private RectTransform rect;
        private float pixelsPerUnit;
        private UnitRole shown = UnitRole.Test;

        public RectTransform Rect => rect;

        public static LegacyUnitIconUI Create(Transform parent, Vector2 position, float pixelsPerUnit)
        {
            var rect = LegacyUiKit.CreateRect(parent, "Unit Icon", position, Vector2.one * pixelsPerUnit * 0.5f);
            var icon = rect.gameObject.AddComponent<LegacyUnitIconUI>();
            icon.rect = rect;
            icon.pixelsPerUnit = pixelsPerUnit;
            return icon;
        }

        public void SetType(UnitRole type)
        {
            if (type == shown) return;
            shown = type;

            for (var i = transform.childCount - 1; i >= 0; i--)
                Destroy(transform.GetChild(i).gameObject);

            if (type == UnitRole.Test) return;

            var k = pixelsPerUnit;
            // A character set with rendered role portraits (Paint Squad) shows them; Catgirl has none and
            // keeps the block icons below unchanged.
            if (CharacterSetCatalogs.TryGetSelectedPortrait(type, out var portrait))
            {
                var picture = LegacyUiKit.CreateImage(transform, "Portrait", Vector2.zero, Vector2.one * PortraitSize * k, Color.white);
                picture.sprite = portrait;
                picture.preserveAspect = true;
                return;
            }

            var look = LegacyUnitLooks.For(type);
            var outer = Vector2.one * look.OuterSize * k;
            LegacyUiKit.CreateImage(transform, "Shadow", shadowOffset * k, outer, new Color(0f, 0f, 0f, ShadowAlpha));
            LegacyUiKit.CreateImage(transform, "Outline", Vector2.zero, outer, look.Outline);
            LegacyUiKit.CreateImage(transform, "Body", Vector2.zero, Vector2.one * look.InnerSize * k, look.Body);

            switch (look.Mark)
            {
                case SoldierMark.Crown:
                    for (var i = 0; i < SoldierLook.CrownSegments.Length; i += 2)
                    {
                        var start = SoldierLook.CrownSegments[i];
                        var end = SoldierLook.CrownSegments[i + 1];
                        var delta = end - start;
                        var line = LegacyUiKit.CreateImage(transform, "Crown " + i, (start + end) * (k / 2),
                            new Vector2(delta.magnitude, SoldierLook.CrownStroke) * k, look.MarkColor);
                        line.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
                    }
                    break;
                case SoldierMark.Diamond:
                    LegacyUiKit.CreateImage(transform, "Mark", Vector2.zero, Vector2.one * SoldierLook.DiamondSize * k, look.MarkColor)
                        .rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                    break;
                case SoldierMark.Plate:
                    LegacyUiKit.CreateImage(transform, "Mark", Vector2.zero, Vector2.one * SoldierLook.PlateSize * k, look.MarkColor);
                    break;
                case SoldierMark.Cross:
                    LegacyUiKit.CreateImage(transform, "Mark Across", Vector2.zero, new Vector2(SoldierLook.CrossLength, SoldierLook.CrossWidth) * k, look.MarkColor);
                    LegacyUiKit.CreateImage(transform, "Mark Upright", Vector2.zero, new Vector2(SoldierLook.CrossWidth, SoldierLook.CrossLength) * k, look.MarkColor);
                    break;
            }
        }
    }
}
