// GordianQoL - quality of life, loot and progression tweaks for Gordian Quest
// (BepInEx 5 plugin, single DLL, one config file: BepInEx/config/gordianquest.qol.cfg)
//
//  1. Quality of Life
//   * Rote Mastery at quick camps: the Rote Mastery (Field Training) camp activity
//     is offered at every camp, not only at Campsite map nodes.
//   * Gold redraws: after the 2 Fate redraws on the skill draw screen are used up,
//     the Redraw button keeps working for gold (cost is configurable).
//   * Bigger inventory and stash limits (vanilla 200 / 300).
//
//  2. Loot (idea and base numbers from the MoreLoot mod by Kristoff_Victorson, which
//     grew out of nikkey2x2's Loot Amplifier; this is an independent rewrite)
//   * Loot level: Vanilla (1x), Normal (2x), Lots (3x), DadMode (4x). Each level
//     above vanilla adds another round of extra rewards and multiplies gold.
//   * Loot overflow fix: the reward screen only has 8 slots; anything beyond that
//     used to vanish. It now goes to your inventory and a popup lists it. The game's
//     own rewards are always listed first, so extra loot never takes their slots.
//
//  3. XP multiplier (off by default)
//  4. Solo Realm mode bonus: extra Action Points and card draw (off by default)
//
// Each feature is patched separately and fails safe:
//  * At startup it checks that everything it uses exists in this game version; if not,
//    it isn't applied at all (and nothing of it is left half applied).
//  * While the game runs, every hook catches its own errors and puts things back the way
//    the game had them, so that call simply behaves as in the unmodded game. After a few
//    errors the feature switches itself off until the game restarts.

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using GordianQuest;
using GordianQuest.Camp;

// Shown on Windows under the DLL's Properties > Details, so players can see which version they have.
[assembly: AssemblyTitle("GordianQoL")]
[assembly: AssemblyDescription("Quality of life, loot and progression mod for Gordian Quest (BepInEx 5)")]
[assembly: AssemblyProduct("GordianQoL")]
[assembly: AssemblyCopyright("Copyright (c) 2026 B-Man-AltF4. MIT License.")]
[assembly: AssemblyVersion(GordianQoL.Plugin.Version)]
[assembly: AssemblyFileVersion(GordianQoL.Plugin.Version)]
[assembly: AssemblyInformationalVersion(GordianQoL.Plugin.Version)]

namespace GordianQoL
{
    public enum LootLevel
    {
        Vanilla,   // 1x: no extra loot
        Normal,    // 2x: one round of extra rewards (the MoreLoot rates), 2x gold
        Lots,      // 3x: two rounds of extra rewards, 3x gold
        DadMode    // 4x: three rounds of extra rewards, 4x gold
    }

    /// <summary>Loot level for one kind of fight: follow the main loot level, or pick one.</summary>
    public enum FightLootLevel
    {
        Default,
        Vanilla,
        Normal,
        Lots,
        DadMode
    }

    /// <summary>A kind of reward the player can tune separately, and the game's reward classes behind it.</summary>
    internal sealed class FightType
    {
        public string Key, Label;
        public string[] CacheTypes;
        public ConfigEntry<FightLootLevel> Level;
    }

    /// <summary>
    /// Health of one feature. Every hook checks <see cref="Off"/> first. When something goes
    /// wrong, the hook puts things back the way the game had them (so that call behaves as in
    /// the unmodded game) and reports it with <see cref="Fail"/>. After a few errors the
    /// feature switches itself off until the game restarts.
    /// </summary>
    internal sealed class Feature
    {
        public const int MaxErrors = 3;

        public readonly string Name;
        private readonly string _offNote;
        private int _errors;

        public Feature(string name, string offNote = null)
        {
            Name = name;
            _offNote = offNote ?? "The game uses its normal behavior for it until you restart.";
        }

        /// <summary>True when the feature isn't running: it couldn't be enabled, another mod
        /// handles it, or it switched itself off after errors.</summary>
        public bool Off { get; private set; }

        /// <summary>Why it's off, for the log and the mod menu.</summary>
        public string Reason { get; private set; }

        public void SetOff(string reason)
        {
            Off = true;
            Reason = reason;
        }

        /// <summary>Records an error. The caller has already fallen back to the game's own behavior.</summary>
        public void Fail(string where, Exception e)
        {
            try
            {
                _errors++;
                if (_errors <= MaxErrors)
                    Plugin.Log.LogWarning(Name + ": " + where + " failed (" + Plugin.Describe(e) +
                                          "). The game's normal behavior was used instead.");
                if (!Off && _errors >= MaxErrors)
                {
                    SetOff("switched off after " + _errors + " errors, back after a restart");
                    Plugin.Log.LogError(Name + " is switched off after " + _errors + " errors. " + _offNote +
                                        " The rest of GordianQoL keeps working.");
                }
            }
            catch (Exception)
            {
                Off = true;   // even reporting failed: stop the feature rather than risk more
                Reason = "switched off after errors";
            }
        }
    }

    /// <summary>Every feature, in menu order.</summary>
    internal static class Features
    {
        public static readonly Feature RoteMastery = new Feature("Rote Mastery at quick camps");
        public static readonly Feature Exhaustion = new Feature("Rote Mastery exhaustion");
        public static readonly Feature Redraws = new Feature("Gold redraws");
        public static readonly Feature Limits = new Feature("Inventory and stash limits");
        public static readonly Feature Loot = new Feature("Extra loot");
        public static readonly Feature RewardScreen = new Feature("Reward screen (gold, overflow)");
        public static readonly Feature Xp = new Feature("XP multiplier");
        public static readonly Feature Solo = new Feature("Solo Realm bonus");
        public static readonly Feature SkillChoices = new Feature("More skill choices");
        public static readonly Feature PickChoices = new Feature("More pick-an-item choices");
        public static readonly Feature TakeAll = new Feature("Take All always available");
        public static readonly Feature Gamble = new Feature("Gamble reroll cost");
        public static readonly Feature Caps = new Feature("Fate and Supplies caps");
        public static readonly Feature CampHours = new Feature("Quick camp hours");
        public static readonly Feature StashSelect = new Feature("Stash Select All");
        public static readonly Feature Salvage = new Feature("Mass salvage");
        public static readonly Feature Enchanting = new Feature("Enchantress and socket crafting");
        public static readonly Feature Overlay = new Feature("Incoming damage overlay");
        public static readonly Feature AimPreview = new Feature("Damage preview on enemies");
        public static readonly Feature Menu = new Feature("Mod menu",
            "Your settings still apply; until you restart, change them in BepInEx\\config\\gordianquest.qol.cfg.");

        private static readonly Feature[] Gameplay = { RoteMastery, Exhaustion, Redraws, Limits, Loot, RewardScreen, Xp, Solo,
                                                       SkillChoices, PickChoices, TakeAll, Gamble, Caps, CampHours, StashSelect,
                                                       Salvage, Enchanting, Overlay, AimPreview };

        /// <summary>The gameplay features that aren't running, with the reason, or null if all are.</summary>
        public static string OffSummary()
        {
            string text = null;
            foreach (Feature f in Gameplay)
                if (f.Off) text = (text == null ? "" : text + "; ") + f.Name + " (" + f.Reason + ")";
            return text;
        }
    }

    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "gordianquest.qol";
        public const string Name = "GordianQoL";
        public const string Version = "1.5.0";

        // One DLL for every PC version of the game: the GOG and Steam builds, on Windows and on
        // Linux (Proton/Wine runs the Windows game). These are the game builds every feature has
        // been checked against; on any other build each feature still checks itself at startup.
        internal static readonly string[] TestedGameBuilds = { "1.3.7", "1.4.3" };

        /// <summary>The game's own version line, e.g. "Build 1.4.3 (2023-09-15 | Steam/default) 2030". Null until known.</summary>
        internal static string GameVersion;
        /// <summary>Just the number, e.g. "1.4.3". Null until known.</summary>
        internal static string GameBuild;

        // The game's session object holds its version. Asking for it before the game has made it
        // would create an empty one, so only look once it exists.
        private static void DetectGameVersion()
        {
            if (GameVersion != null || !Singleton<GameSession>.IsAlive) return;
            GQBuildInfo info = Singleton<GameSession>.Instance.buildInfo;
            if (info == null) return;
            GameVersion = (info.VersionString ?? "").Replace('\n', ' ').Trim();
            System.Text.RegularExpressions.Match m =
                System.Text.RegularExpressions.Regex.Match(GameVersion, @"\d+\.\d+\.\d+");
            GameBuild = m.Success ? m.Value : "?";
            bool tested = Array.IndexOf(TestedGameBuilds, GameBuild) >= 0;
            Log.LogInfo("Game version: " + GameVersion + " (" + info.CurrentPlatform + "). " +
                        (tested ? "GordianQoL has been tested with this build."
                                : "GordianQoL hasn't been tested with this build (tested: " + string.Join(", ", TestedGameBuilds) +
                                  "). Each feature checked itself at startup; any that didn't fit are switched off and listed above."));
        }

        internal static readonly int[] InventoryChoices = { 200, 300, 400, 500, 1000, 2000, 5000 };
        internal static readonly int[] StashChoices = { 300, 500, 1000, 2000, 5000 };

        internal static readonly FightType[] FightTypes =
        {
            new FightType { Key = "NormalBattle", Label = "Normal battles", CacheTypes = new[] { "RewardCache_BattleCache" } },
            new FightType { Key = "Elite", Label = "Elite battles", CacheTypes = new[] { "RewardCache_RareBattleCache" } },
            new FightType { Key = "BigBattle", Label = "Big battles", CacheTypes = new[] { "RewardCache_BigBattleCache" } },
            new FightType { Key = "Boss", Label = "Bosses", CacheTypes = new[] { "RewardCache_BossDrop" } },
            new FightType { Key = "RealmBoss", Label = "Realm bosses", CacheTypes = new[] { "RewardCache_RealmBoss" } },
            new FightType { Key = "Raid", Label = "Raids", CacheTypes = new[] { "RewardCache_RaidBattleCache" } },
            new FightType { Key = "Exploration", Label = "Chests & caches", CacheTypes = new[] {
                "RewardCache_ComponentLockbox", "RewardCache_BronzeChest", "RewardCache_OrnateChest",
                "RewardCache_JewelleryBox", "RewardCache_WeaponRack", "RewardCache_ArmorStand",
                "RewardCache_RuneReceptacle", "RewardCache_ConsumableCache" } },
        };
        private static readonly Dictionary<string, FightType> FightTypeByCache = new Dictionary<string, FightType>();

        private const string Menu = "0. Mod Menu";
        private const string QoL = "1. Quality of Life";
        private const string Loot = "2. Loot";
        private const string Xp = "3. XP";
        private const string Solo = "4. Solo Realm Mode";

        internal static ManualLogSource Log;
        internal static Plugin Instance;

        internal static ConfigEntry<KeyboardShortcut> MenuHotkey;
        internal static ConfigEntry<bool> ShowMenuButton;
        internal static ConfigEntry<bool> LootEnabled;
        internal static ConfigEntry<bool> XpEnabled;

        internal static ConfigEntry<bool> RoteMasteryEnabled;
        internal static ConfigEntry<int> RoteMasteryExhaustion;
        internal static ConfigEntry<bool> GoldRerollEnabled;
        internal static ConfigEntry<int> GoldRerollCost;
        internal static ConfigEntry<int> MaxGoldRedraws;
        internal static ConfigEntry<int> InventoryLimit;
        internal static ConfigEntry<int> StashLimit;
        internal static ConfigEntry<int> QuickCampHours;
        internal static ConfigEntry<int> ExtraSkillChoices;
        internal static ConfigEntry<int> ExtraFateCap;
        internal static ConfigEntry<int> ExtraSuppliesCap;
        internal static ConfigEntry<bool> GambleFlatCost;
        internal static ConfigEntry<int> GambleRerollCost;
        internal static ConfigEntry<bool> StashSelectAll;
        internal static ConfigEntry<bool> MassSalvage;
        internal static ConfigEntry<bool> MassSalvageFilledSockets;
        internal static ConfigEntry<int> PickChoices;
        internal static ConfigEntry<bool> TakeAllAlways;
        internal static ConfigEntry<EnchantMode> EnchantingMode;
        internal static ConfigEntry<int> EnchantRerollCost;
        internal static ConfigEntry<int> CrafterCost;
        internal static ConfigEntry<bool> SocketCrafterChoose;
        internal static ConfigEntry<bool> PanelGameArt;
        internal static ConfigEntry<bool> CombatOverlay;
        internal static ConfigEntry<bool> AimPreview;
        internal static ConfigEntry<int> SocketCost;

        internal static ConfigEntry<LootLevel> LootLevelSetting;
        internal static ConfigEntry<float> GoldMultiplierOverride;
        internal static ConfigEntry<bool> LootOverflowFix;
        internal static ConfigEntry<bool> LootOverflowPopup;

        internal static ConfigEntry<float> XpMultiplier;

        internal static ConfigEntry<bool> SoloEnabled;
        internal static ConfigEntry<int> SoloBonusAP;
        internal static ConfigEntry<int> SoloBonusDraw;

        /// <summary>True when the standalone MoreLoot mod is installed. It then handles the
        /// extra loot and gold, so GordianQoL adds neither.</summary>
        internal static bool MoreLootInstalled;

        /// <summary>Loot level in effect for a reward class (e.g. "RewardCache_BattleCache").
        /// Fight types set to Default, and rewards that aren't a known fight type (events,
        /// key encounters...), follow the main loot level.</summary>
        internal static LootLevel LevelFor(string cacheTypeName)
        {
            if (!LootEnabled.Value) return LootLevel.Vanilla;
            FightType type;
            if (cacheTypeName != null && FightTypeByCache.TryGetValue(cacheTypeName, out type) &&
                type.Level != null && type.Level.Value != FightLootLevel.Default)
                return (LootLevel)((int)type.Level.Value - 1);
            return LootLevelSetting.Value;
        }

        /// <summary>Rounds of extra rewards for a reward class (0-3).</summary>
        internal static int RoundsFor(string cacheTypeName) => Math.Max(0, (int)LevelFor(cacheTypeName));

        /// <summary>Gold multiplier for a reward class: the override if set, otherwise 1x-4x from its loot level.
        /// Never below 1x: the game only applies gold bonuses, so a lower value would do nothing.</summary>
        internal static float GoldMultiplierFor(string cacheTypeName) =>
            !LootEnabled.Value || MoreLootInstalled ? 1f
            : GoldMultiplierOverride.Value > 0f ? Mathf.Clamp(GoldMultiplierOverride.Value, 1f, 10f)
            : 1 + RoundsFor(cacheTypeName);

        /// <summary>Gold multiplier from the main loot level (for display).</summary>
        internal static float GoldMultiplier => GoldMultiplierFor(null);

        internal static bool DadMode => LootEnabled.Value && LootLevelSetting.Value == LootLevel.DadMode;

        private ModMenu _menu;
        private float _saveAt = -1f;

        private void Awake()
        {
            Log = Logger;
            Instance = this;

            // The menu changes settings many times a second while a slider is dragged,
            // so save on a short delay instead of on every change.
            Config.SaveOnConfigSet = false;
            Config.SettingChanged += (s, e) => _saveAt = Time.realtimeSinceStartup + 1f;

            // ---- 0. Mod Menu
            MenuHotkey = Config.Bind(Menu, "Hotkey", new KeyboardShortcut(KeyCode.F9),
                "Key that opens and closes the GordianQoL mod menu, anywhere in the game.\n" +
                "Don't use F8: the game itself opens its developer bug-report form on F8.");
            // Older versions used F8, which also opens the game's own bug reporter. Move anyone
            // still on it to F9 (a different key someone picked on purpose is left alone).
            if (MenuHotkey.Value.MainKey == KeyCode.F8)
            {
                MenuHotkey.Value = new KeyboardShortcut(KeyCode.F9);
                Log.LogWarning("The mod menu key is now F9: F8 also opens the game's own bug-report form.");
            }
            ShowMenuButton = Config.Bind(Menu, "ShowButtonOnMainMenu", true,
                "Show a \"Mods\" button on the main menu screen.");

            // ---- 1. Quality of Life
            RoteMasteryEnabled = Config.Bind(QoL, "RoteMasteryAtQuickCamps", true,
                "Offer the Rote Mastery camp activity at every camp, not only at Campsite nodes.");
            RoteMasteryExhaustion = Config.Bind(QoL, "RoteMasteryExhaustion", 3, new ConfigDescription(
                "Exhaustion a hero gains from Rote Mastery (vanilla 3). Applies at every camp.",
                new AcceptableValueRange<int>(0, 5)));
            GoldRerollEnabled = Config.Bind(QoL, "GoldRedrawsEnabled", true,
                "Skill draw screen: after the 2 Fate redraws are used up, keep the Redraw button usable by paying gold.");
            GoldRerollCost = Config.Bind(QoL, "GoldRedrawCost", 50, new ConfigDescription(
                "Gold paid for each extra redraw on the skill draw screen, from 50 to 1000.",
                new AcceptableValueRange<int>(GoldRerollPatch.MinCost, 1000)));
            MaxGoldRedraws = Config.Bind(QoL, "MaxGoldRedraws", 3, new ConfigDescription(
                "Gold redraws allowed per skill pick, after the 2 Fate redraws (0 to 20). 0 = unlimited.\n" +
                "With LootLevel = DadMode, redraws are always unlimited while you have the gold.",
                new AcceptableValueRange<int>(0, 20)));
            InventoryLimit = Config.Bind(QoL, "InventoryLimit", 200, new ConfigDescription(
                "Most items you can carry (vanilla 200). When full, vendor purchases and stash withdrawals are blocked; loot never is.",
                new AcceptableValueList<int>(InventoryChoices)));
            StashLimit = Config.Bind(QoL, "StashLimit", 300, new ConfigDescription(
                "Most items the town stash can hold (vanilla 300).",
                new AcceptableValueList<int>(StashChoices)));
            StashSelectAll = Config.Bind(QoL, "StashSelectAllButtons", true,
                "In the town stash, show Select All buttons for the inventory and the stash side.");
            MassSalvage = Config.Bind(QoL, "MassSalvage", true,
                "At the blacksmith's Salvage screen, show a Mass salvage window: salvage every Common, Magic or Rare item, " +
                "every item of one tier, or everything marked as junk, after a confirmation that lists the items.");
            MassSalvageFilledSockets = Config.Bind(QoL, "MassSalvageIncludeFilledSockets", false,
                "Mass salvage also takes items with a rune or skill socketed (whatever is socketed is destroyed with the item). " +
                "Off by default, so those items are kept.");
            QuickCampHours = Config.Bind(QoL, "QuickCampHours", 5, new ConfigDescription(
                "Hours available at a quick camp (vanilla 5, up to 12). Campsites stay at 12.",
                new AcceptableValueRange<int>(5, 12)));
            ExtraSkillChoices = Config.Bind(QoL, "ExtraSkillChoices", 0, new ConfigDescription(
                "Extra cards to choose from when you learn or exchange a skill (0 to 2; vanilla 0).",
                new AcceptableValueRange<int>(0, 2)));
            ExtraFateCap = Config.Bind(QoL, "ExtraFateCap", 0, new ConfigDescription(
                "Raise the most Fate you can hold by this much (0 to 10; vanilla 0).",
                new AcceptableValueRange<int>(0, 10)));
            ExtraSuppliesCap = Config.Bind(QoL, "ExtraSuppliesCap", 0, new ConfigDescription(
                "Raise the most Supplies you can hold by this much (0 to 50; vanilla 0).",
                new AcceptableValueRange<int>(0, 50)));
            GambleFlatCost = Config.Bind(QoL, "GambleFlatRerollCost", false,
                "Gamble vendor: make every reroll cost the same, instead of 25 gold growing 4x per reroll.");
            GambleRerollCost = Config.Bind(QoL, "GambleRerollCost", 25, new ConfigDescription(
                "Gold per gamble reroll when GambleFlatRerollCost is on (25 to 1000).",
                new AcceptableValueRange<int>(25, 1000)));
            EnchantingMode = Config.Bind(QoL, "EnchantressMode", EnchantMode.PickOneOfThree,
                "How the Enchantress works.\n" +
                "Vanilla        = the normal game: random affixes and values.\n" +
                "PickOneOfThree = Enchant shows 3 random affixes and you choose one; pay to reroll the 3. Refine only raises values.\n" +
                "Crafter        = choose any affix the item can have (up to 2 prefixes + 2 suffixes); it starts at the tier's base\n" +
                "                 value; forge it +1 at a time up to the best roll for the tier. Remove single affixes.\n" +
                "                 Costs the game's prices x CrafterCostMultiplier.\n" +
                "The item's tier never changes.");
            EnchantRerollCost = Config.Bind(QoL, "EnchantRerollCostMultiplier", 1, new ConfigDescription(
                "PickOneOfThree: a reroll of the 3 choices costs the enchant's price times this (1 to 4; 1 = the game's price).",
                new AcceptableValueRange<int>(1, 4)));
            CrafterCost = Config.Bind(QoL, "CrafterCostMultiplier", 2, new ConfigDescription(
                "Crafter: every craft costs the game's price times this (2 to 4).",
                new AcceptableValueRange<int>(2, 4)));
            PanelGameArt = Config.Bind(QoL, "CraftingPanelGameArt", true,
                "Draw the Enchantress and socket crafter panels with the game's own button and frame art (borrowed from the\n" +
                "running game). Off = the mod's plain look.");
            SocketCrafterChoose = Config.Bind(QoL, "SocketCrafterChoose", true,
                "Socket crafter: choose which socket \"Make 1 socket Red/Green/Blue/White\" changes, and add sockets one at a time\n" +
                "(up to 3 on any item): rune sockets in a colour you choose, or skill sockets of a type you choose.");
            SocketCost = Config.Bind(QoL, "SocketCostMultiplier", 2, new ConfigDescription(
                "Socket crafter: these crafts cost the game's price times this (1 to 4). Each added socket costs more than the last.",
                new AcceptableValueRange<int>(1, 4)));
            ExtraFateCap.SettingChanged += (s, e) => _capsChanged = true;
            ExtraSuppliesCap.SettingChanged += (s, e) => _capsChanged = true;

            CombatOverlay = Config.Bind(QoL, "IncomingDamageOverlay", true,
                "In fights, darken the part of each hero's health bar the enemies' intents will take before that hero's next turn, with a skull when it would be lethal.");
            AimPreview = Config.Bind(QoL, "DamagePreviewOnEnemies", true,
                "In fights, while you aim a damage card, mark on each target's health bar the health it would take (counting their Guard), with a skull when it would kill.");

            // ---- 2. Loot
            LootEnabled = Config.Bind(Loot, "Enabled", true,
                "Turn the extra loot and gold on or off. The overflow fix below works either way.");
            LootLevelSetting = Config.Bind(Loot, "LootLevel", LootLevel.Normal,
                "How generous rewards are.\n" +
                "Vanilla = 1x, the normal game.\n" +
                "Normal  = 2x: extra items, runes, consumables, gems and tomes from fights, one extra reward from chests, 2x gold.\n" +
                "Lots    = 3x: the extra rewards are rolled twice, 3x gold.\n" +
                "DadMode = 4x: the extra rewards are rolled three times, 4x gold.");
            GoldMultiplierOverride = Config.Bind(Loot, "GoldMultiplier", 0f, new ConfigDescription(
                "Set one gold multiplier for everything yourself, from 1 to 10 (for example 1.5).\n" +
                "0 = use each fight's loot level (1x/2x/3x/4x).",
                new AcceptableValueRange<float>(0f, 10f)));
            foreach (FightType type in FightTypes)
            {
                type.Level = Config.Bind(Loot, "Level_" + type.Key, FightLootLevel.Default,
                    "Loot level for " + type.Label.ToLowerInvariant() + ". Default = follow LootLevel above.");
                foreach (string cache in type.CacheTypes) FightTypeByCache[cache] = type;
            }
            LootOverflowFix = Config.Bind(Loot, "OverflowFix", true,
                "The reward screen shows at most 8 rewards. Extra rewards go straight to your inventory instead of being lost.");
            LootOverflowPopup = Config.Bind(Loot, "OverflowPopup", true,
                "Show a popup listing the rewards that went straight to your inventory.");
            PickChoices = Config.Bind(Loot, "PickAnItemChoices", 3, new ConfigDescription(
                "Items to choose from in \"pick an item\" rewards (3 to 5; vanilla 3).",
                new AcceptableValueRange<int>(3, 5)));
            TakeAllAlways = Config.Bind(Loot, "TakeAllAlwaysAvailable", true,
                "Always offer Take All on the reward screen. Unopened \"pick an item\" rewards then give one random item each.");

            // ---- 3. XP
            XpEnabled = Config.Bind(Xp, "Enabled", false,
                "Turn the XP multiplier on or off.");
            XpMultiplier = Config.Bind(Xp, "Multiplier", 1.5f, new ConfigDescription(
                "Multiply all XP gained, from 0.1 to 10. 1.5 = +50%, 2.0 = double.",
                new AcceptableValueRange<float>(0.1f, 10f)));

            // ---- 4. Solo Realm Mode
            SoloEnabled = Config.Bind(Solo, "Enabled", false,
                "Solo Realm mode only: give your hero extra Action Points and card draw each turn.");
            SoloBonusAP = Config.Bind(Solo, "BonusActionPoints", 1, new ConfigDescription(
                "Extra Action Points per turn in solo Realm mode (0 to 5).", new AcceptableValueRange<int>(0, 5)));
            SoloBonusDraw = Config.Bind(Solo, "BonusCardDraw", 1, new ConfigDescription(
                "Extra cards drawn per turn in solo Realm mode (0 to 5).", new AcceptableValueRange<int>(0, 5)));

            TryPatch(Features.RoteMastery, typeof(RoteMasteryPatch), RoteMasteryPatch.Apply);
            TryPatch(Features.Exhaustion, typeof(RoteMasteryExhaustionPatch), RoteMasteryExhaustionPatch.Apply);
            TryPatch(Features.Redraws, typeof(GoldRerollPatch), GoldRerollPatch.Apply);
            TryPatch(Features.Limits, typeof(LimitsPatch), LimitsPatch.Apply);
            TryPatch(Features.SkillChoices, typeof(SkillChoicesPatch), SkillChoicesPatch.Apply);
            TryPatch(Features.PickChoices, typeof(PickChoicesPatch), PickChoicesPatch.Apply);
            TryPatch(Features.TakeAll, typeof(TakeAllPatch), TakeAllPatch.Apply);
            TryPatch(Features.Gamble, typeof(GambleCostPatch), GambleCostPatch.Apply);
            TryPatch(Features.Caps, typeof(ResourceCapsPatch), ResourceCapsPatch.Apply);
            TryPatch(Features.CampHours, typeof(CampHoursPatch), CampHoursPatch.Apply);
            TryPatch(Features.StashSelect, typeof(StashSelectPatch), StashSelectPatch.Apply);
            TryPatch(Features.Salvage, typeof(MassSalvagePatch), MassSalvagePatch.Apply);
            TryPatch(Features.Enchanting, typeof(EnchantPatch), EnchantPatch.Apply);
            TryPatch(Features.Overlay, typeof(CombatOverlayPatch), CombatOverlayPatch.Apply);
            TryPatch(Features.AimPreview, typeof(AimPreviewPatch), AimPreviewPatch.Apply);

            MoreLootInstalled = OtherModLoaded("mod.GordianQuest.MoreLoot", "MoreLoot");
            if (MoreLootInstalled)
            {
                Features.Loot.SetOff("MoreLoot.dll handles this");
                Log.LogWarning("MoreLoot.dll is installed, so GordianQoL's extra loot and gold are off to avoid doubling them. Remove MoreLoot.dll to use GordianQoL's version.");
            }
            else
            {
                TryPatch(Features.Loot, typeof(LootPatch), LootPatch.Apply);
            }
            TryPatch(Features.RewardScreen, typeof(RewardScreenPatch), RewardScreenPatch.Apply);

            if (OtherModLoaded("mod.GordianQuest.XPMod", "XPMod"))
            {
                Features.Xp.SetOff("XPMod.dll handles this");
                Log.LogWarning("XPMod.dll is installed, so GordianQoL's XP multiplier is off.");
            }
            else
            {
                TryPatch(Features.Xp, typeof(XpPatch), XpPatch.Apply);
            }

            if (OtherModLoaded("mod.GordianQuest.SoloMod", "SoloMod"))
            {
                Features.Solo.SetOff("SoloMod.dll handles this");
                Log.LogWarning("SoloMod.dll is installed, so GordianQoL's solo bonus is off.");
            }
            else
            {
                TryPatch(Features.Solo, typeof(SoloPatch), SoloPatch.Apply);
            }

            // Drop settings left over from older versions so the file only lists what exists.
            try
            {
                var orphans = Traverse.Create(Config).Property("OrphanedEntries").GetValue() as System.Collections.IDictionary;
                if (orphans != null && orphans.Count > 0)
                {
                    Log.LogInfo("Removing " + orphans.Count + " old setting(s) no longer used.");
                    orphans.Clear();
                }
            }
            catch (Exception) { /* cosmetic only */ }

            SaveNow();
            _menu = new ModMenu();
            Log.LogInfo("Mod menu: press " + MenuHotkey.Value + " or use the Mods button on the main menu.");
        }

        private void Update()
        {
            if (GameVersion == null)
            {
                try { DetectGameVersion(); }
                catch (Exception e)
                {
                    GameVersion = GameBuild = "?";   // only informational: don't try again
                    Log.LogWarning("Could not read the game's version: " + Describe(e));
                }
            }
            if (!Features.Enchanting.Off)
            {
                try { EnchantPatch.Tick(); }   // keeps the Enchantress panel's data current
                catch (Exception e) { Features.Enchanting.Fail("updating the Enchantress panel", e); }
            }
            if (!Features.Salvage.Off)
            {
                try { MassSalvagePatch.Tick(); }   // the counts on the Mass salvage buttons
                catch (Exception e) { Features.Salvage.Fail("counting items to salvage", e); }
            }
            if (!Features.Overlay.Off || !Features.AimPreview.Off)
            {
                try { CombatOverlayPatch.UpdateCovered(); }
                catch (Exception e)
                {
                    CombatOverlayPatch.Covered = false;
                    Features.Overlay.Fail("checking for open game windows", e);
                }
            }
            if (!Features.Overlay.Off)
            {
                try { CombatOverlayPatch.Tick(); }   // the incoming damage forecast, a few times a second
                catch (Exception e) { Features.Overlay.Fail("working out incoming damage", e); }
            }
            if (!Features.AimPreview.Off)
            {
                try { AimPreviewPatch.Tick(); }   // drops previews that no longer apply
                catch (Exception e) { Features.AimPreview.Fail("updating the damage preview", e); }
            }
            if (_menu != null) _menu.Update();
            if (_saveAt > 0f && Time.realtimeSinceStartup >= _saveAt) SaveNow();
            if (_capsChanged)
            {
                _capsChanged = false;
                try { ResourceCapsPatch.RefreshNow(); }   // the new caps apply straight away
                catch (Exception e) { Features.Caps.Fail("updating the caps", e); }
            }
        }

        private static bool _capsChanged;

        private void OnGUI()
        {
            if (_menu != null) _menu.OnGUI();
        }

        private void OnDestroy()
        {
            if (_menu != null) _menu.Close();   // never throws; gives the game its input back
            SaveNow();
        }

        internal void SaveNow()
        {
            _saveAt = -1f;
            try { Config.Save(); }
            catch (Exception e) { Log.LogWarning("Could not save settings: " + e.Message); }
        }

        // The original standalone mods may load before or after us, so look for their
        // files as well as their registrations. If one is present we step aside for it
        // instead of applying the same change twice.
        private static bool OtherModLoaded(string guid, string fileName)
        {
            if (Chainloader.PluginInfos.ContainsKey(guid)) return true;
            try
            {
                return System.IO.Directory.GetFiles(Paths.PluginPath, fileName + ".dll", System.IO.SearchOption.AllDirectories).Length > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Error text for the log without building a stack trace. Formatting stack traces
        // that run through patched game methods is the riskiest thing Mono does with
        // Harmony; the type and message are enough to tell which feature misbehaved.
        internal static string Describe(Exception e)
        {
            return e == null ? "unknown error" : e.GetType().Name + ": " + e.Message;
        }

        private static void TryPatch(Feature feature, Type patchClass, Action<Harmony> apply)
        {
            // Each feature patches under its own Harmony id, so a feature that fails part-way
            // through can be removed completely instead of being left half applied.
            var harmony = new Harmony(Guid + "." + patchClass.Name);
            try
            {
                CheckGameReferences(patchClass);
                apply(harmony);
                Log.LogInfo("Ready: " + feature.Name);
            }
            catch (Exception e)
            {
                feature.SetOff("not available in this game version");   // its hooks now do nothing
                try
                {
                    harmony.UnpatchSelf();
                }
                catch (Exception u)
                {
                    Log.LogWarning("Could not fully remove '" + feature.Name + "' (it stays inactive): " + Describe(u));
                }
                Log.LogWarning("Could not enable '" + feature.Name + "' (game version mismatch?). The game runs without it. " + Describe(e));
            }
        }

        // Mono compiles a method the first time it runs. If the method uses anything the
        // game doesn't have (a different game version), the whole method fails before its
        // own try/catch can step in, and the error lands in the game's code instead.
        // So read through each feature's code before patching: anything it uses that this
        // game version lacks turns up here, and that feature is skipped.
        internal static void CheckGameReferences(Type patchClass)
        {
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static |
                                     BindingFlags.Instance | BindingFlags.DeclaredOnly;
            var types = new List<Type> { patchClass };
            for (int i = 0; i < types.Count; i++)   // plus nested classes, lambdas and iterators
                types.AddRange(types[i].GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic));

            foreach (Type type in types)
            {
                var methods = new List<MethodBase>(type.GetMethods(All));
                methods.AddRange(type.GetConstructors(All));
                foreach (MethodBase method in methods)
                {
                    if (method.GetMethodBody() == null) continue;
                    foreach (KeyValuePair<OpCode, object> ins in PatchProcessor.ReadMethodBody(method))
                    {
                        OperandType kind = ins.Key.OperandType;
                        if (ins.Value == null && (kind == OperandType.InlineMethod || kind == OperandType.InlineField ||
                                                  kind == OperandType.InlineType || kind == OperandType.InlineTok))
                            throw new MissingMemberException(type.Name + "." + method.Name +
                                " uses something this game version doesn't have.");
                    }
                }
            }
        }

        internal static void PatchOrThrow(Harmony harmony, Type type, string method, Type patchClass,
            string prefix = null, string postfix = null, string finalizer = null, Type[] args = null,
            string transpiler = null)
        {
            MethodInfo target = type == null ? null : AccessTools.Method(type, method, args);
            if (target == null) throw new MissingMethodException((type == null ? "?" : type.Name) + "." + method);
            harmony.Patch(target,
                prefix: prefix == null ? null : new HarmonyMethod(patchClass, prefix),
                postfix: postfix == null ? null : new HarmonyMethod(patchClass, postfix),
                finalizer: finalizer == null ? null : new HarmonyMethod(patchClass, finalizer),
                transpiler: transpiler == null ? null : new HarmonyMethod(patchClass, transpiler),
                ilmanipulator: null);
        }
    }

    // ================================================================ Rote Mastery
    internal static class RoteMasteryPatch
    {
        private const int VanillaMinPartyLevel = 3;

        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(CampAbilitiesController), "InitCommonActivities",
                typeof(RoteMasteryPatch), postfix: nameof(Postfix));
        }

        private static void Postfix(CampAbilitiesController __instance)
        {
            if (Features.RoteMastery.Off || !Plugin.RoteMasteryEnabled.Value) return;
            MapSkillButton button = null;
            bool shown = false;
            try
            {
                button = __instance.fieldTrainingButton;
                if (button == null || button.gameObject.activeSelf) return; // vanilla already shows it
                // Same rule as vanilla Campsites: party average character level 3+.
                if (PartyManager.GetAveragePartyLevel() < VanillaMinPartyLevel) return;

                TalentEntity talent = TalentFactory.Create(TalentId.Camp_FieldTraining);
                button.gameObject.SetActive(true);   // same order as the game: show it, then set it up
                shown = true;
                button.Init(ref talent, null);
            }
            catch (Exception e)
            {
                // Back to how the game left this camp: no Rote Mastery button.
                if (shown)
                {
                    try { button.gameObject.SetActive(false); }
                    catch (Exception) { }
                }
                Features.RoteMastery.Fail("adding Rote Mastery to the camp", e);
            }
        }
    }

    // ================================================================ Rote Mastery exhaustion
    // CampAction_MasterSkill.GQ_CompletedBy ends with hero.stats.RaiseExhaustion(3).
    // Swap that 3 for the configured amount, and fix the number in the activity's
    // description ("Gain 3 Exhaustion.") in whatever language the game is in.
    internal static class RoteMasteryExhaustionPatch
    {
        private const int Vanilla = 3;
        private const string DescriptionKey = "Camp/MasterSkill_desc";

        // Called from inside the game's own code in place of the 3, so it must never throw.
        public static int Amount
        {
            get
            {
                try
                {
                    return Features.Exhaustion.Off ? Vanilla : Mathf.Clamp(Plugin.RoteMasteryExhaustion.Value, 0, 5);
                }
                catch (Exception)
                {
                    return Vanilla;
                }
            }
        }

        public static void Apply(Harmony harmony)
        {
            Type action = AccessTools.TypeByName("GordianQuest.Camp.CampAction_MasterSkill");
            Plugin.PatchOrThrow(harmony, action, "GQ_CompletedBy", typeof(RoteMasteryExhaustionPatch),
                transpiler: nameof(Transpiler));
            try
            {
                Plugin.PatchOrThrow(harmony, typeof(GameResources), "TranslateTerm", typeof(RoteMasteryExhaustionPatch),
                    postfix: nameof(DescriptionPostfix), args: new[] { typeof(string) });
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Rote Mastery description will keep showing 3 Exhaustion: " + e.Message);
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            MethodInfo raise = AccessTools.Method(typeof(UnitStatsData), "RaiseExhaustion");
            MethodInfo amount = AccessTools.PropertyGetter(typeof(RoteMasteryExhaustionPatch), nameof(Amount));
            var list = new List<CodeInstruction>(code);
            int replaced = 0;
            for (int i = 1; i < list.Count; i++)
            {
                if (!list[i].Calls(raise) || list[i - 1].opcode != OpCodes.Ldc_I4_3) continue;
                var call = new CodeInstruction(OpCodes.Call, amount);
                call.labels.AddRange(list[i - 1].labels);
                call.blocks.AddRange(list[i - 1].blocks);
                list[i - 1] = call;
                replaced++;
            }
            if (replaced == 0) throw new InvalidOperationException("RaiseExhaustion(3) not found in CampAction_MasterSkill");
            return list;
        }

        // Runs for nearly every piece of text the game shows, so it does as little as
        // possible and can never throw back into the game.
        private static void DescriptionPostfix(string term, ref string __result)
        {
            if (Features.Exhaustion.Off) return;
            try
            {
                if (term != DescriptionKey || string.IsNullOrEmpty(__result) || Amount == Vanilla) return;
                int at = __result.LastIndexOf(Vanilla.ToString(), StringComparison.Ordinal);
                if (at >= 0) __result = __result.Substring(0, at) + Amount + __result.Substring(at + 1);
            }
            catch (Exception e)
            {
                // __result is only assigned as the last step, so the game's own text is unchanged.
                Features.Exhaustion.Fail("updating the description", e);
            }
        }
    }

    // ================================================================ Gold redraws
    // The game's Redraw handler always charges 1 Fate and redraws; normally the game stops
    // further clicks by disabling the button once the free redraws are gone. Here the button
    // stays enabled with a gold price. A gold redraw is paid *before* the handler runs, and
    // the handler's own Fate charge is then skipped, so a failed payment simply cancels the
    // click: no free redraws and no double charges, whatever goes wrong.
    internal static class GoldRerollPatch
    {
        private static FieldInfo _redrawChances;
        private static bool _skipFateCharge;   // true only while a redraw already paid in gold runs

        public static void Apply(Harmony harmony)
        {
            _redrawChances = AccessTools.Field(typeof(RedrawGroup), "redrawChances");
            if (_redrawChances == null) throw new MissingFieldException("RedrawGroup.redrawChances");

            Plugin.PatchOrThrow(harmony, typeof(RedrawGroup), "CheckFate", typeof(GoldRerollPatch),
                postfix: nameof(CheckFatePostfix));
            Plugin.PatchOrThrow(harmony, typeof(GameData), "ConsumeItem", typeof(GoldRerollPatch),
                prefix: nameof(ConsumeItemPrefix), args: new[] { typeof(ItemId), typeof(int) });

            // Both skill draw screens have their own Redraw button handler.
            int screens = 0;
            foreach (Type screen in new[] { typeof(SelectorModal), typeof(DrawCardView) })
            {
                if (AccessTools.Method(screen, "ButtonEvent_Redraw") == null) continue;
                Plugin.PatchOrThrow(harmony, screen, "ButtonEvent_Redraw", typeof(GoldRerollPatch),
                    prefix: nameof(RedrawPrefix), finalizer: nameof(RedrawFinalizer));
                screens++;
            }
            if (screens == 0) throw new MissingMethodException("ButtonEvent_Redraw");
        }

        public const int MinCost = 50;

        private static int Cost => Math.Max(MinCost, Plugin.GoldRerollCost.Value);
        private static int Gold => GameData.GetItemStackSize(ItemId.Gold);

        /// <summary>Gold redraws allowed per skill pick; -1 = unlimited (DadMode or MaxGoldRedraws = 0).</summary>
        private static int MaxGoldRedraws =>
            Plugin.DadMode || Plugin.MaxGoldRedraws.Value <= 0
                ? -1 : Plugin.MaxGoldRedraws.Value;

        private static int Chances(RedrawGroup group) => (int)_redrawChances.GetValue(group);

        private static bool FreeRedrawsUsedUp(RedrawGroup group)
        {
            return group != null && Chances(group) <= 0;
        }

        // The game counts redraws down from 2 and keeps counting below zero once we
        // let the button work for gold, so gold redraws used = minus the chances left.
        private static int GoldRedrawsLeft(RedrawGroup group)
        {
            int max = MaxGoldRedraws;
            return max < 0 ? int.MaxValue : Math.Max(0, max + Math.Min(0, Chances(group)));
        }

        private static bool Active => !Features.Redraws.Off && Plugin.GoldRerollEnabled.Value;

        // Re-enable the Redraw button with a gold price once the free redraws are gone.
        private static void CheckFatePostfix(RedrawGroup __instance)
        {
            if (!Active) return;
            try
            {
                if (!FreeRedrawsUsedUp(__instance)) return;
                int left = GoldRedrawsLeft(__instance);
                bool canAfford = Gold >= Cost;
                string text = left <= 0 ? "No redraws left"
                    : !canAfford ? "Redraw needs " + Cost + " gold"
                    : "Redraw: " + Cost + " gold" + (left == int.MaxValue ? "" : " (" + left + " left)");
                __instance.redrawButton.Interactable = canAfford && left > 0;
                if (__instance.chancesLeftText != null) __instance.chancesLeftText.text = text;
            }
            catch (Exception e)
            {
                // Back to what the game itself shows: no redraws once the free ones are gone.
                try { __instance.redrawButton.Interactable = Chances(__instance) > 0; }
                catch (Exception) { }
                Features.Redraws.Fail("updating the Redraw button", e);
            }
        }

        // Runs before either screen's Redraw handler.
        private static bool RedrawPrefix(object __instance)
        {
            _skipFateCharge = false;
            RedrawGroup group;
            bool usedUp;
            try
            {
                group = Traverse.Create(__instance).Field("redrawGroup").GetValue<RedrawGroup>();
                usedUp = FreeRedrawsUsedUp(group);
            }
            catch (Exception e)
            {
                Features.Redraws.Fail("reading the redraw count", e);
                return true;   // the game's handler runs exactly as it normally would
            }
            if (!usedUp) return true;    // a normal Fate redraw
            if (!Active) return false;   // as in the game: no redraws once the free ones are gone

            int goldBefore = -1;
            try
            {
                if (Gold < Cost || GoldRedrawsLeft(group) <= 0) return false;   // ignore the click
                goldBefore = Gold;
                GameData.ConsumeItem(ItemId.Gold, Cost);
                if (Gold >= goldBefore) return false;   // nothing was taken: no redraw
                _skipFateCharge = true;                 // paid: skip the handler's own Fate charge
                return true;
            }
            catch (Exception e)
            {
                Features.Redraws.Fail("paying gold for a redraw", e);
                bool paid = false;
                try { paid = goldBefore >= 0 && Gold < goldBefore; }
                catch (Exception) { }
                _skipFateCharge = paid;
                return paid;   // paid: the redraw goes ahead; not paid: the click is ignored
            }
        }

        private static Exception RedrawFinalizer(Exception __exception)
        {
            _skipFateCharge = false;
            return __exception;   // the game's own errors are passed on untouched
        }

        // Only ever skips the one Fate charge of a redraw that was already paid in gold.
        private static bool ConsumeItemPrefix(ItemId id)
        {
            if (!_skipFateCharge || id != ItemId.Fate) return true;
            _skipFateCharge = false;
            return false;
        }
    }

    // ================================================================ Extra loot
    internal static class LootPatch
    {
        // One extra reward: a loot table by name, the chance it drops, and whether it
        // is a "pick one of several" reward. Optionally a second table rolled when the
        // first one misses (Chance + AltChance is the total chance of getting either).
        private sealed class Extra
        {
            public string Table; public float Chance = 1f; public bool Pick;
            public string AltTable; public float AltChance;
        }

        private sealed class Rule
        {
            public bool Combat;           // a fight (for documentation; levels are set per fight type)
            public List<Extra> Extras = new List<Extra>();
            public Rule Add(string table, float chance = 1f, bool pick = false)
            {
                Extras.Add(new Extra { Table = table, Chance = chance, Pick = pick }); return this;
            }
            public Rule OneOf(string table, float chance, string alt, float altChance)
            {
                Extras.Add(new Extra { Table = table, Chance = chance, AltTable = alt, AltChance = altChance }); return this;
            }
        }

        // One round of extras per reward type, keyed by the game's reward class name.
        // These are MoreLoot 1.0.0's numbers; LootLevel Normal/Lots/DadMode roll 1/2/3 rounds.
        private static readonly Dictionary<string, Rule> Rules = new Dictionary<string, Rule>
        {
            ["RewardCache_BattleCache"] = new Rule { Combat = true }
                .Add("AllCommonItems").Add("AllCommonItems").Add("PartySkewedItems")
                .Add("AllTier1Runes", 0.2f).Add("CommonConsumable", 0.3f),
            ["RewardCache_RareBattleCache"] = new Rule { Combat = true }
                .Add("AllCommonItems").Add("PartySkewedItems").Add("PartySkewedItems")
                .Add("AllTier1Runes", 0.6f).Add("UncommonConsumable", 0.6f),
            ["RewardCache_BigBattleCache"] = new Rule { Combat = true }
                .Add("PartySkewedItems", pick: true).Add("PartySkewedItems")
                .OneOf("AllTier2Runes", 0.6f, "AllTier1Runes", 0.3f)
                .Add("UncommonConsumable", 0.6f).Add("AttunedGemTier1", 0.25f).Add("AllTomes", 0.2f),
            ["RewardCache_BossDrop"] = new Rule { Combat = true }
                .Add("AllItems", pick: true).Add("AllTier2Runes").Add("PartySkewedItems")
                .Add("AttunedGemTier1", 0.5f).Add("AllTomes", 0.3f),
            ["RewardCache_RealmBoss"] = new Rule { Combat = true }
                .Add("AllItems", pick: true).Add("AllTier2Runes").Add("PartySkewedItems")
                .Add("AttunedGemTier1", 0.5f).Add("AllTomes", 0.3f),
            ["RewardCache_RaidBattleCache"] = new Rule { Combat = true }
                .Add("AllTier2Runes").Add("PartySkewedItems"),

            ["RewardCache_ComponentLockbox"] = new Rule().Add("CommonCraftingMaterial").Add("CommonCraftingMaterial"),
            ["RewardCache_BronzeChest"] = new Rule().Add("AllCommonItems"),
            ["RewardCache_OrnateChest"] = new Rule().Add("CommonJewelry"),
            ["RewardCache_JewelleryBox"] = new Rule().Add("CommonJewelry"),
            ["RewardCache_WeaponRack"] = new Rule().Add("CommonWeapons"),
            ["RewardCache_ArmorStand"] = new Rule().Add("CommonArmor"),
            ["RewardCache_RuneReceptacle"] = new Rule().Add("AllTier1Runes"),
            ["RewardCache_ConsumableCache"] = new Rule().Add("AllConsumables"),
        };

        public static void Apply(Harmony harmony)
        {
            int patched = 0;
            foreach (KeyValuePair<string, Rule> rule in Rules)
            {
                foreach (Extra extra in rule.Value.Extras)
                {
                    LootTableId unused;
                    if (!TryTable(extra.Table, out unused) || (extra.AltTable != null && !TryTable(extra.AltTable, out unused)))
                        Plugin.Log.LogWarning("Loot table '" + extra.Table + "' not found in this game version; that extra drop is skipped.");
                }

                Type type = AccessTools.TypeByName(rule.Key);
                MethodInfo init = type == null ? null : AccessTools.DeclaredMethod(type, "Init");
                if (init == null)
                {
                    Plugin.Log.LogWarning("Reward type " + rule.Key + " not found; its extra loot is skipped.");
                    continue;
                }
                harmony.Patch(init, postfix: new HarmonyMethod(typeof(LootPatch), nameof(InitPostfix)));
                patched++;
            }
            if (patched == 0) throw new MissingMethodException("RewardCache_*.Init");
        }

        // Marks the rewards this mod adds, so the reward screen can list the game's own
        // rewards first. The game never reads LootCache.nameKey, and the mark survives the
        // copy the game makes when it combines several caches into one reward screen.
        internal const string Tag = "GordianQoL.extra";

        internal static bool IsExtra(LootCache cache) => cache.nameKey == Tag;

        // Tables are looked up by name, so a game update that renumbers the table list
        // can't turn an extra drop into some unrelated reward.
        internal static bool TryTable(string name, out LootTableId id)
        {
            id = default(LootTableId);
            if (name == null || !Enum.IsDefined(typeof(LootTableId), name)) return false;
            id = (LootTableId)Enum.Parse(typeof(LootTableId), name);
            return true;
        }

        private static void InitPostfix(RewardCache __instance)
        {
            if (Features.Loot.Off) return;
            List<LootCache> drops = null;
            int before = -1;
            try
            {
                Rule rule;
                if (__instance == null || __instance.drops == null || !Rules.TryGetValue(__instance.GetType().Name, out rule)) return;
                drops = __instance.drops;
                before = drops.Count;
                int rounds = Plugin.RoundsFor(__instance.GetType().Name);
                for (int round = 0; round < rounds; round++)
                {
                    foreach (Extra extra in rule.Extras)
                    {
                        float roll = UnityEngine.Random.value;
                        string table = roll < extra.Chance ? extra.Table
                            : (extra.AltTable != null && roll < extra.Chance + extra.AltChance ? extra.AltTable : null);
                        LootTableId id;
                        if (table == null || !TryTable(table, out id)) continue;
                        drops.Add(new LootCache
                        {
                            type = extra.Pick ? RewardType.PickAnItem : RewardType.SingleItem,
                            id = id,
                            nameKey = Tag
                        });
                    }
                }
            }
            catch (Exception e)
            {
                // Take back any extras added before the error: the game's own rewards stay exactly as rolled.
                try
                {
                    if (drops != null && before >= 0 && drops.Count > before) drops.RemoveRange(before, drops.Count - before);
                }
                catch (Exception) { }
                Features.Loot.Fail("adding extra loot", e);
            }
        }
    }

    // ================================================================ Reward screen
    // PickRewardView.DisplayMainList turns the reward list into cards.
    //  * Prefix: multiply gold. It runs after map boons have set their own gold bonus
    //    (which would overwrite ours if we set it earlier), so the two stack.
    //  * Order: the game's own rewards come first and the extra loot last, so extra loot
    //    never pushes one of the game's rewards (map boons, artifact bonuses, gold found
    //    in battle, trap rewards...) off the 8 visible slots. Done in the prefix for the
    //    rewards added before the screen opens, and again (transpiler) right after the
    //    method adds its own rewards and before it builds the cards.
    //  * Postfix: the screen fills exactly 8 card slots and silently ignores the rest
    //    of the list. Roll whatever is left the same way the game does, put it in the
    //    inventory, and fix the "all picked" count so the screen still closes on its
    //    own once the visible rewards are taken.
    // Each step works out its changes on the side and applies them only at the end, so an
    // error part-way leaves the reward list exactly as the game made it.
    internal static class RewardScreenPatch
    {
        private const int Slots = 8;
        private const string PopupPath = "UI/Modal_Acquisition";
        private static readonly HashSet<LootTableId> GoldTables = new HashSet<LootTableId>();
        private static RewardCache _lastMultiplied;
        private static FieldInfo _removeRunes;

        public static void Apply(Harmony harmony)
        {
            foreach (string name in new[] { "Gold0", "Gold1", "Gold2", "Gold3", "Gold4", "Gold5", "Gold6", "Gold7",
                                            "Gold10", "Gold20", "Gold30" })
            {
                LootTableId id;
                if (LootPatch.TryTable(name, out id)) GoldTables.Add(id);
            }
            _removeRunes = AccessTools.Field(typeof(PickRewardView), "_removeRunes");
            Plugin.PatchOrThrow(harmony, typeof(PickRewardView), "DisplayMainList", typeof(RewardScreenPatch),
                prefix: nameof(Prefix), postfix: nameof(Postfix), transpiler: nameof(Transpiler));
        }

        private static void Prefix(PickRewardView __instance)
        {
            if (Features.RewardScreen.Off) return;
            ArrangeDrops(__instance);
            MultiplyGold(__instance);
        }

        private static void MultiplyGold(PickRewardView view)
        {
            try
            {
                RewardCache cache = view.rewardCache;
                float mult = Plugin.GoldMultiplierFor(cache == null ? null : cache.GetType().Name);
                if (cache == null || cache.drops == null || Math.Abs(mult - 1f) < 0.001f) return;
                if (ReferenceEquals(cache, _lastMultiplied)) return;   // never apply twice to one reward

                // Work out every change first, then apply them all at once.
                List<LootCache> drops = cache.drops;
                var changed = new List<KeyValuePair<int, LootCache>>();
                for (int i = 0; i < drops.Count; i++)
                {
                    LootCache c = drops[i];
                    if (c.productEntity != null || c.willOverrideStackSize || !GoldTables.Contains(c.id)) continue;
                    // multiplier is a percentage bonus: stack += stack * multiplier / 100
                    c.multiplier = Mathf.RoundToInt((100 + c.multiplier) * mult) - 100;
                    changed.Add(new KeyValuePair<int, LootCache>(i, c));
                }
                _lastMultiplied = cache;
                foreach (KeyValuePair<int, LootCache> change in changed) drops[change.Key] = change.Value;
            }
            catch (Exception e)
            {
                Features.RewardScreen.Fail("multiplying gold", e);
            }
        }

        // DisplayMainList ends its own additions with "numLoot = rewardCache.drops.Count;"
        // and then builds the cards. Call ArrangeDrops(this) right after that line. The
        // evaluation stack is empty after the store, so the two added instructions are a
        // complete statement of their own. If the line isn't found the method is left as it
        // is (the prefix has already put the game's earlier rewards first).
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
        {
            var list = new List<CodeInstruction>(code);
            try
            {
                FieldInfo numLoot = AccessTools.Field(typeof(PickRewardView), "numLoot");
                MethodInfo arrange = AccessTools.Method(typeof(RewardScreenPatch), nameof(ArrangeDrops));
                if (numLoot != null && arrange != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        if (list[i].opcode != OpCodes.Stfld || !Equals(list[i].operand, numLoot)) continue;
                        list.InsertRange(i + 1, new[]
                        {
                            new CodeInstruction(OpCodes.Ldarg_0),
                            new CodeInstruction(OpCodes.Call, arrange)
                        });
                        return list;
                    }
                }
                Plugin.Log.LogWarning("Reward screen: rewards the game adds while opening the screen may be listed after the extra loot.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Reward screen ordering not applied: " + Plugin.Describe(e));
            }
            return list;
        }

        // Called from inside the game's method, so it must never throw.
        private static void ArrangeDrops(PickRewardView view)
        {
            if (Features.RewardScreen.Off) return;
            try
            {
                if ((object)view != null && view.rewardCache != null) ExtrasLast(view.rewardCache.drops);
            }
            catch (Exception e)
            {
                Features.RewardScreen.Fail("ordering the rewards", e);
            }
        }

        // Stable: the game's rewards keep their order, followed by the extra loot in its order.
        // The new order is built on the side and only then written back.
        internal static void ExtrasLast(List<LootCache> drops)
        {
            if (drops == null) return;
            var ordered = new List<LootCache>(drops.Count);
            List<LootCache> extras = null;
            foreach (LootCache c in drops)
            {
                if (LootPatch.IsExtra(c))
                    (extras ?? (extras = new List<LootCache>())).Add(c);
                else
                    ordered.Add(c);
            }
            if (extras == null) return;
            ordered.AddRange(extras);
            for (int i = 0; i < ordered.Count; i++) drops[i] = ordered[i];   // same entries, same count
        }

        private static void Postfix(PickRewardView __instance)
        {
            if (Features.RewardScreen.Off) return;
            try
            {
                List<LootCache> drops = __instance.rewardCache == null ? null : __instance.rewardCache.drops;
                if (drops == null || drops.Count <= Slots) return;

                if (!Plugin.LootOverflowFix.Value)
                {
                    // The rest stay unshown, as in the base game. The game counts the whole list
                    // and would wait for rewards it never shows; with 8 the screen still closes.
                    __instance.numLoot = Slots;
                    return;
                }

                // Roll everything first. Until the reward list is changed below, an error
                // leaves the screen exactly as the game set it up.
                bool runesBecomeGold = RunesBecomeGold(__instance);
                var rolled = new List<VendorProductEntity>();
                for (int i = Slots; i < drops.Count; i++)
                {
                    // One bad entry must not stop the rest from being delivered.
                    try
                    {
                        VendorProductEntity product = Roll(drops[i], runesBecomeGold);
                        if (product != null && product.itemEntity != null && product.stackSize > 0) rolled.Add(product);
                    }
                    catch (Exception e)
                    {
                        Features.RewardScreen.Fail("rolling a reward that didn't fit (" + drops[i].id + ")", e);
                    }
                }

                drops.RemoveRange(Slots, drops.Count - Slots);
                __instance.numLoot = Slots;

                var received = new List<VendorProductEntity>();
                foreach (VendorProductEntity product in rolled)
                {
                    try
                    {
                        GameData.AddItem(product.itemEntity, product.stackSize);
                        received.Add(product);
                    }
                    catch (Exception e)
                    {
                        Features.RewardScreen.Fail("adding a reward to the inventory", e);
                    }
                }
                Plugin.Log.LogInfo(received.Count + " overflow reward(s) added to the inventory.");

                if (received.Count > 0 && Plugin.LootOverflowPopup.Value) ShowPopup(received);
            }
            catch (Exception e)
            {
                Features.RewardScreen.Fail("handling rewards that don't fit", e);
            }
        }

        private static void ShowPopup(List<VendorProductEntity> received)
        {
            UIStackView before = null;
            try
            {
                before = SharedUIHandler.TryGetDisplayedUI(PopupPath);
                Singleton<MainUIController>.Instance.DisplayAcquiredItems(received,
                    received.Count + " more reward" + (received.Count == 1 ? "" : "s") +
                    " didn't fit on the reward screen and went straight to your inventory.");
            }
            catch (Exception e)
            {
                // The items are already in the inventory; only the popup is lost. A popup that
                // opened half way must not stay on the game's UI stack: the game waits for it
                // to close before it carries on, so remove it.
                Features.RewardScreen.Fail("showing the popup", e);
                try
                {
                    UIStackView popup = SharedUIHandler.TryGetDisplayedUI(PopupPath);
                    if (popup != null && popup != before)
                    {
                        try { popup.ForceClose(); }
                        catch (Exception) { }
                        SharedUIHandler.Pop(popup);
                        UnityEngine.Object.Destroy(popup.gameObject);
                    }
                }
                catch (Exception) { }
            }
        }

        // The Trouble in Westmire campaign turns rune rewards into 50 gold until the
        // "find Barnaby's tools" quest is done. Same rule as DisplayMainList.
        private static bool RunesBecomeGold(PickRewardView view)
        {
            try
            {
                if (_removeRunes != null && (bool)_removeRunes.GetValue(view)) return true;
                if (GameData.session == null || GameData.session.id != CampaignId.TroubleInWestmire) return false;
                QuestEntity quest = GameData.session.GetQuest(QuestId.Act1_FindBarnabysTools);
                return quest == null || quest.state != QuestEntity.State.Archived;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // Mirrors how DisplayMainList turns a reward entry into an item. A
        // "pick one" entry that overflows becomes a single item from its table.
        private static VendorProductEntity Roll(LootCache cache, bool runesBecomeGold)
        {
            VendorProductEntity product = cache.productEntity;
            if (product == null)
            {
                var drop = RewardFactory.Create(cache.id).GetDroplist().RandomWeightedKey();
                product = new VendorProductEntity
                {
                    productType = VendorProductType.Item,
                    itemEntity = ItemGenerator.Roll(drop.id),
                    stackSize = UnityEngine.Random.Range(drop.minCount, drop.maxCount),
                    currency = ItemId.None
                };
            }
            if (product.itemEntity == null) return null;
            bool toGold = runesBecomeGold && product.itemEntity.equipType == EquipmentType.Rune;
            if (toGold)
            {
                product.itemEntity = ItemFactory.Create(ItemId.Gold);
                product.stackSize = 50;
            }
            if (cache.willOverrideStackSize) product.stackSize = cache.overrideStackSize;
            if (cache.multiplier > 0)
                product.stackSize += Mathf.RoundToInt(product.stackSize * cache.multiplier * 0.01f);
            product.stackSize += cache.bonus;
            if (toGold) return product;
            if (cache.fixedRarity.HasValue)
            {
                if (cache.fixedRarity.Value == ItemRarity.Magic) product.itemEntity.RollMagic();
                else if (cache.fixedRarity.Value == ItemRarity.Rare) product.itemEntity.RollRare();
            }
            if (cache.augmentChance > 0f && UnityEngine.Random.value < cache.augmentChance)
                product.itemEntity.Augment();
            if (product.itemEntity.equipType == EquipmentType.Artifact)
                product.itemEntity.isUnstable = true;
            return product;
        }
    }

    // ================================================================ Inventory / stash limits
    // The game's limits are compile-time constants (MaxInventorySize = 200,
    // MaxStashSize = 300), so the numbers are baked into each method that checks
    // them. Swap those numbers for the configured limits in exactly these methods.
    internal static class LimitsPatch
    {
        private const int VanillaInventory = 200;
        private const int VanillaStash = 300;

        // Called from inside the game's own code in place of 200 / 300, so they must never throw.
        public static int Inventory
        {
            get
            {
                try { return Features.Limits.Off ? VanillaInventory : Math.Max(VanillaInventory, Plugin.InventoryLimit.Value); }
                catch (Exception) { return VanillaInventory; }
            }
        }

        public static int Stash
        {
            get
            {
                try { return Features.Limits.Off ? VanillaStash : Math.Max(VanillaStash, Plugin.StashLimit.Value); }
                catch (Exception) { return VanillaStash; }
            }
        }

        public static void Apply(Harmony harmony)
        {
            int ok = 0;
            ok += Patch(harmony, typeof(GameData), "IsInventoryFull", nameof(InventoryTranspiler));
            ok += Patch(harmony, typeof(GameData), "GetInventoryCountString", nameof(InventoryTranspiler));
            ok += Patch(harmony, typeof(StashView), "ButtonEvent_TransferFromStash", nameof(InventoryTranspiler));
            ok += Patch(harmony, typeof(GameData), "GetStashCountString", nameof(StashTranspiler));
            ok += Patch(harmony, typeof(StashView), "ButtonEvent_TransferToStash", nameof(StashTranspiler));
            if (ok == 0) throw new MissingMethodException("inventory limit checks");
        }

        private static int Patch(Harmony harmony, Type type, string method, string transpiler)
        {
            MethodInfo target = AccessTools.Method(type, method);
            if (target == null)
            {
                Plugin.Log.LogWarning("Limit check " + type.Name + "." + method + " not found; skipped.");
                return 0;
            }
            harmony.Patch(target, transpiler: new HarmonyMethod(typeof(LimitsPatch), transpiler));
            return 1;
        }

        private static IEnumerable<CodeInstruction> InventoryTranspiler(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            return Replace(code, VanillaInventory, AccessTools.PropertyGetter(typeof(LimitsPatch), nameof(Inventory)), original);
        }

        private static IEnumerable<CodeInstruction> StashTranspiler(IEnumerable<CodeInstruction> code, MethodBase original)
        {
            return Replace(code, VanillaStash, AccessTools.PropertyGetter(typeof(LimitsPatch), nameof(Stash)), original);
        }

        private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> code, int constant,
            MethodInfo getter, MethodBase original)
        {
            int replaced = 0;
            foreach (CodeInstruction ins in code)
            {
                if ((ins.opcode == OpCodes.Ldc_I4 || ins.opcode == OpCodes.Ldc_I4_S) &&
                    ins.operand != null && Convert.ToInt32(ins.operand) == constant)
                {
                    var call = new CodeInstruction(OpCodes.Call, getter);
                    call.labels.AddRange(ins.labels);
                    call.blocks.AddRange(ins.blocks);
                    replaced++;
                    yield return call;
                }
                else
                {
                    yield return ins;
                }
            }
            if (replaced == 0)
                Plugin.Log.LogWarning("No limit value found in " + original.DeclaringType.Name + "." + original.Name + "; it keeps the vanilla limit.");
        }
    }

    // ================================================================ XP
    internal static class XpPatch
    {
        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(UnitStatsData), "AddXP", typeof(XpPatch), prefix: nameof(Prefix));
        }

        private static void Prefix(ref int delta)
        {
            if (Features.Xp.Off || !Plugin.XpEnabled.Value || delta <= 0) return;
            try
            {
                float mult = Mathf.Clamp(Plugin.XpMultiplier.Value, 0.1f, 10f);
                if (Math.Abs(mult - 1f) < 0.001f) return;
                double scaled = delta * (double)mult;          // no int overflow, however large the XP
                delta = scaled >= int.MaxValue ? int.MaxValue : (int)scaled;   // last step: unchanged on error
            }
            catch (Exception e)
            {
                Features.Xp.Fail("multiplying XP", e);
            }
        }
    }

    // ================================================================ Solo Realm bonus
    internal static class SoloPatch
    {
        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(UnitItemsData), "PrecalculateStats", typeof(SoloPatch),
                postfix: nameof(Postfix));
        }

        // PrecalculateStats resets the "from items" stats and rebuilds them from gear
        // each time, so adding here never stacks up between calls.
        private static void Postfix(UnitItemsData __instance)
        {
            if (Features.Solo.Off || !Plugin.SoloEnabled.Value) return;
            try
            {
                UnitEntity unit = __instance.unit;
                if (unit == null || (int)unit.aiClass != 0) return;   // heroes only, not enemies
                if (GameData.session == null || !GameData.session.realmModeSolo) return;
                int ap = Mathf.Clamp(Plugin.SoloBonusAP.Value, 0, 5);
                int draw = Mathf.Clamp(Plugin.SoloBonusDraw.Value, 0, 5);
                UnitStatsData stats = unit.stats;
                stats.apFromItems += ap;
                stats.maxCardsFromItems += draw;
            }
            catch (Exception e)
            {
                // Nothing lasting to undo: the game resets these numbers on every recalculation.
                Features.Solo.Fail("adding the solo bonus", e);
            }
        }
    }
}
