// Presets for the mod menu: one click sets every tab to the normal game ("Vanilla") or to
// the most generous settings ("Dad mode"). The settings from before the click are kept for
// the session, so a misclick can be undone. Every setting can still be adjusted afterwards.

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace GordianQoL
{
    internal sealed partial class ModMenu
    {
        private sealed class Preset
        {
            public string Name, Help;
            public Func<Dictionary<ConfigEntryBase, object>> Values;
        }

        private static readonly Preset[] Presets =
        {
            new Preset
            {
                Name = "Vanilla",
                Help = "Everything as in the normal game. (Rewards that don't fit on the reward screen still go to your inventory instead of being lost.)",
                Values = VanillaValues
            },
            new Preset
            {
                Name = "Dad mode",
                Help = "Everything generous: 4x loot and gold, Crafter Enchantress, bigger bags, more Fate and Supplies, 12-hour camps, more choices everywhere, and the damage previews on health bars. XP and solo boosts stay off (normal XP, no solo bonus).",
                Values = DadValues
            }
        };

        private Dictionary<ConfigEntryBase, object> _beforePreset;   // to undo the last preset
        private string _beforePresetName;

        // Every gameplay setting the presets cover (not the menu key, the Mods button or the panel look).
        private static Dictionary<ConfigEntryBase, object> VanillaValues()
        {
            var v = new Dictionary<ConfigEntryBase, object>
            {
                { Plugin.RoteMasteryEnabled, false }, { Plugin.RoteMasteryExhaustion, 3 },
                { Plugin.GoldRerollEnabled, false }, { Plugin.GoldRerollCost, Plugin.GoldRerollCost.DefaultValue }, { Plugin.MaxGoldRedraws, Plugin.MaxGoldRedraws.DefaultValue },
                { Plugin.InventoryLimit, 200 }, { Plugin.StashLimit, 300 }, { Plugin.StashSelectAll, false },
                { Plugin.MassSalvage, false }, { Plugin.MassSalvageFilledSockets, false },
                { Plugin.QuickCampHours, 5 }, { Plugin.ExtraSkillChoices, 0 },
                { Plugin.ExtraFateCap, 0 }, { Plugin.ExtraSuppliesCap, 0 },
                { Plugin.GambleFlatCost, false }, { Plugin.GambleRerollCost, Plugin.GambleRerollCost.DefaultValue },
                { Plugin.EnchantingMode, EnchantMode.Vanilla }, { Plugin.EnchantRerollCost, Plugin.EnchantRerollCost.DefaultValue }, { Plugin.CrafterCost, Plugin.CrafterCost.DefaultValue },
                { Plugin.SocketCrafterChoose, false }, { Plugin.SocketCost, Plugin.SocketCost.DefaultValue },
                { Plugin.CombatOverlay, false }, { Plugin.AimPreview, false },
                { Plugin.LootEnabled, false }, { Plugin.LootLevelSetting, LootLevel.Vanilla }, { Plugin.GoldMultiplierOverride, 0f },
                { Plugin.LootOverflowFix, true }, { Plugin.LootOverflowPopup, true },
                { Plugin.PickChoices, 3 }, { Plugin.TakeAllAlways, false },
                { Plugin.XpEnabled, false }, { Plugin.XpMultiplier, Plugin.XpMultiplier.DefaultValue },
                { Plugin.SoloEnabled, false }, { Plugin.SoloBonusAP, Plugin.SoloBonusAP.DefaultValue }, { Plugin.SoloBonusDraw, Plugin.SoloBonusDraw.DefaultValue }
            };
            foreach (FightType type in Plugin.FightTypes) v[type.Level] = FightLootLevel.Default;
            return v;
        }

        private static Dictionary<ConfigEntryBase, object> DadValues()
        {
            var v = new Dictionary<ConfigEntryBase, object>
            {
                { Plugin.RoteMasteryEnabled, true }, { Plugin.RoteMasteryExhaustion, 0 },
                { Plugin.GoldRerollEnabled, true }, { Plugin.GoldRerollCost, 50 }, { Plugin.MaxGoldRedraws, 0 },
                { Plugin.InventoryLimit, 2000 }, { Plugin.StashLimit, 5000 }, { Plugin.StashSelectAll, true },
                { Plugin.MassSalvage, true }, { Plugin.MassSalvageFilledSockets, false },
                { Plugin.QuickCampHours, 12 }, { Plugin.ExtraSkillChoices, 2 },
                { Plugin.ExtraFateCap, 10 }, { Plugin.ExtraSuppliesCap, 50 },
                { Plugin.GambleFlatCost, true }, { Plugin.GambleRerollCost, 25 },
                { Plugin.EnchantingMode, EnchantMode.Crafter }, { Plugin.EnchantRerollCost, 1 }, { Plugin.CrafterCost, 2 },
                { Plugin.SocketCrafterChoose, true }, { Plugin.SocketCost, 1 },
                { Plugin.CombatOverlay, true }, { Plugin.AimPreview, true },
                { Plugin.LootEnabled, true }, { Plugin.LootLevelSetting, LootLevel.DadMode }, { Plugin.GoldMultiplierOverride, 0f },
                { Plugin.LootOverflowFix, true }, { Plugin.LootOverflowPopup, true },
                { Plugin.PickChoices, 5 }, { Plugin.TakeAllAlways, true },
                // Dad mode is about loot and comfort: XP and the solo bonus stay as in the normal game.
                { Plugin.XpEnabled, false }, { Plugin.XpMultiplier, Plugin.XpMultiplier.DefaultValue },
                { Plugin.SoloEnabled, false }, { Plugin.SoloBonusAP, Plugin.SoloBonusAP.DefaultValue }, { Plugin.SoloBonusDraw, Plugin.SoloBonusDraw.DefaultValue }
            };
            foreach (FightType type in Plugin.FightTypes) v[type.Level] = FightLootLevel.Default;
            return v;
        }

        private static bool Matches(Dictionary<ConfigEntryBase, object> values)
        {
            foreach (KeyValuePair<ConfigEntryBase, object> kv in values)
                if (!Equals(kv.Key.BoxedValue, kv.Value)) return false;
            return true;
        }

        private void ApplyPreset(Preset preset)
        {
            Dictionary<ConfigEntryBase, object> values = preset.Values();
            var before = new Dictionary<ConfigEntryBase, object>();
            foreach (ConfigEntryBase entry in values.Keys) before[entry] = entry.BoxedValue;
            if (!Matches(values))
            {
                _beforePreset = before;
                _beforePresetName = preset.Name;
            }
            foreach (KeyValuePair<ConfigEntryBase, object> kv in values) kv.Key.BoxedValue = kv.Value;
        }

        private void UndoPreset()
        {
            if (_beforePreset == null) return;
            foreach (KeyValuePair<ConfigEntryBase, object> kv in _beforePreset) kv.Key.BoxedValue = kv.Value;
            _beforePreset = null;
            _beforePresetName = null;
        }

        // The preset bar at the top of the menu: the active preset is highlighted ("Custom" when
        // the settings match neither), with Undo after a preset was applied.
        private void DrawPresets()
        {
            if (Event.current.type == EventType.Layout)
            {
                _presetActive = -1;
                for (int i = 0; i < Presets.Length; i++)
                    if (Matches(Presets[i].Values())) _presetActive = i;
            }
            GUILayout.BeginHorizontal();
            GUILayout.Label("Preset", _plain, GUILayout.Width(70f));
            for (int i = 0; i < Presets.Length; i++)
            {
                if (GUILayout.Button(Presets[i].Name, i == _presetActive ? _tabActive : _tabStyle, GUILayout.Width(130f)))
                    ApplyPreset(Presets[i]);
                GUILayout.Space(6f);
            }
            GUILayout.Label(_presetActive < 0 ? "Custom" : "", _help, GUILayout.Width(120f));
            GUILayout.FlexibleSpace();
            if (Shown("presetUndo", _beforePreset != null))
            {
                if (GUILayout.Button("Undo " + (_beforePresetName ?? "preset"), _tabStyle, GUILayout.Width(170f)))
                    UndoPreset();
            }
            GUILayout.EndHorizontal();
            string help = _presetActive >= 0 ? Presets[_presetActive].Help
                : "Your own mix. Vanilla and Dad mode set every tab at once; you can still change anything afterwards.";
            GUILayout.Label(help, _help);
            GUILayout.Space(4f);
        }

        private int _presetActive = -1;
    }
}
