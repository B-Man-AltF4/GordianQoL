// In-game settings menu for GordianQoL (Unity IMGUI, no extra files).
//
// Opens with the hotkey (F8 by default) anywhere in the game, or with the "Mods"
// button on the main menu. Every control edits the same BepInEx config entries the
// .cfg file holds, so changes apply immediately and are saved to the file.

using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GordianQuest;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GordianQoL
{
    internal sealed class ModMenu
    {
        private const int WindowId = 0x6751; // arbitrary, just needs to be unique
        private const float Width = 680f;
        private const float LabelWidth = 230f, SliderWidth = 170f, ValueWidth = 90f, StepButtonWidth = 32f;

        // Main menu button: top-right corner, below the game's compass ornament.
        private const float MenuButtonRightMargin = 20f, MenuButtonTop = 110f;

        private static readonly string[] Tabs = { "Quality of Life", "Loot", "XP", "Solo" };
        private static readonly string[] LootLevelNames = { "Vanilla (1x)", "Normal (2x)", "Lots (3x)", "Dad mode (4x)" };
        private static readonly string[] FightLevelNames = { "Main", "1x", "2x", "3x", "4x" };
        private static readonly string[] LootLevelHelp =
        {
            "The normal game: no extra rewards, normal gold.",
            "Extra items, runes, consumables, gems and tomes from fights; one extra reward from chests; 2x gold.",
            "The extra rewards are rolled twice; 3x gold.",
            "The extra rewards are rolled three times; 4x gold; unlimited gold redraws."
        };

        private bool _open;
        private int _tab;
        private Rect _window;
        private Vector2 _scroll;
        // Measured on each repaint so the window can fit its content: the height of the
        // tab's content, and of everything around the scroll area (title, tabs, footer).
        private float _contentHeight = 400f, _chromeHeight = 170f;
        // Every event system the menu switched off, so all of them come back on close.
        private readonly List<EventSystem> _pausedEventSystems = new List<EventSystem>();
        private static bool _sceneCheckFailed;
        private Exception _lastError;
        private string _status;   // features that aren't running, as shown this frame

        private bool _stylesReady;
        private GUIStyle _title, _section, _label, _plain, _help, _warn, _value, _tabStyle, _tabActive, _small, _window_, _bigButton;

        // ------------------------------------------------------------------ open / close

        public void Update()
        {
            if (Features.Menu.Off) return;
            try
            {
                if (Plugin.MenuHotkey.Value.IsDown()) Toggle();
                if (!_open) return;
                // Keep the game's own UI from reacting to clicks meant for the menu, even if
                // a scene change created a new event system while the menu was open. Turning
                // one off makes the next one current, so repeat until none is active.
                for (int i = 0; i < 8; i++)
                {
                    EventSystem current = EventSystem.current;
                    if (current == null || !current.enabled) break;
                    current.enabled = false;
                    _pausedEventSystems.Add(current);
                }
            }
            catch (Exception e)
            {
                Fail("handling input", e);
            }
        }

        // Any error in the menu closes it, which also gives the game its input back. After a
        // few errors the menu stays off until the game restarts; the settings still apply.
        private void Fail(string where, Exception e)
        {
            if (ReferenceEquals(e, _lastError)) return;   // the same error seen by two handlers
            _lastError = e;
            Close();
            Features.Menu.Fail(where, e);
        }

        public void Toggle()
        {
            if (_open) Close(); else Open();
        }

        public void Open()
        {
            _open = true;
            _window = new Rect(0, 0, Width, 0);   // re-centred on the next draw
        }

        // Never throws: it is also the way back to a working game after an error.
        public void Close()
        {
            bool wasOpen = _open;
            _open = false;
            foreach (EventSystem paused in _pausedEventSystems)
            {
                try
                {
                    if (paused != null) paused.enabled = true;   // skips ones destroyed by a scene change
                }
                catch (Exception) { }
            }
            _pausedEventSystems.Clear();
            if (wasOpen && Plugin.Instance != null) Plugin.Instance.SaveNow();   // SaveNow catches its own errors
        }

        private static bool OnMainMenu()
        {
            if (_sceneCheckFailed) return false;
            try
            {
                return SceneIsMainMenu();
            }
            catch (Exception)
            {
                _sceneCheckFailed = true;   // no Mods button then; the hotkey still works
                return false;
            }
        }

        // The game code is used in its own method so that, on a game version without it,
        // the failure happens inside the try above instead of in OnGUI.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static bool SceneIsMainMenu() =>
            GameSceneManager.IsAlive && GameSceneManager.Instance.currentSceneId == "MenuScene";

        // ------------------------------------------------------------------ drawing

        public void OnGUI()
        {
            if (Features.Menu.Off) return;
            try
            {
                DrawMenu();
            }
            catch (Exception e) when (!(e is ExitGUIException))   // ExitGUI is Unity's normal control flow
            {
                Fail("drawing the menu", e);
                throw;   // let Unity finish its own clean-up of this frame's GUI
            }
        }

        private void DrawMenu()
        {
            // Scale everything with the screen so the menu is readable from 720p to 4K.
            float scale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 3f);
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float screenW = Screen.width / scale, screenH = Screen.height / scale;
            EnsureStyles();

            if (!_open)
            {
                if (Plugin.ShowMenuButton.Value && OnMainMenu() &&
                    GUI.Button(new Rect(screenW - 130f - MenuButtonRightMargin, MenuButtonTop, 130f, 44f), "Mods", _bigButton))
                    Open();
                return;
            }

            // Dim the game behind the menu.
            Color old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, screenW, screenH), Texture2D.whiteTexture);
            GUI.color = old;

            // As tall as the content needs; only when the screen is too short does the
            // tab get a scroll bar.
            float height = Mathf.Min(_chromeHeight + _contentHeight, screenH - 40f);
            if (_window.x <= 0f && _window.y <= 0f)
                _window = new Rect((screenW - Width) / 2f, 20f, Width, height);
            _window.height = height;
            _window.y = Mathf.Clamp((screenH - height) / 2f, 20f, Mathf.Max(20f, screenH - height - 20f));
            _window.x = Mathf.Clamp(_window.x, 0f, Mathf.Max(0f, screenW - Width));
            _window = GUI.Window(WindowId, _window, DrawWindow, "", _window_);
        }

        private float _topY, _scrollBottomY;

        // Unity's immediate-mode GUI lays a window out in one pass (Layout) and then
        // handles clicks and painting in later passes of the same frame. If a click
        // shows or hides controls part-way through, the passes disagree and Unity throws
        // an ArgumentException. So which tab and which optional rows are visible is
        // decided only during Layout, and a click takes visible effect on the next frame.
        private int _shownTab;
        private readonly Dictionary<string, bool> _shown = new Dictionary<string, bool>();

        private bool Shown(string key, bool now)
        {
            bool value;
            if (Event.current.type == EventType.Layout || !_shown.TryGetValue(key, out value))
            {
                _shown[key] = now;
                return now;
            }
            return value;
        }

        private void DrawWindow(int id)
        {
            try
            {
                DrawWindowContents();
            }
            catch (Exception e) when (!(e is ExitGUIException))
            {
                Fail("drawing the menu", e);
                throw;
            }
        }

        private void DrawWindowContents()
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("GordianQoL  v" + Plugin.Version, _title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", _bigButton, GUILayout.Width(100f))) Close();
            GUILayout.EndHorizontal();

            // Features that aren't running: another mod handles them, this game version lacks
            // something they need, or they switched themselves off after errors.
            if (Event.current.type == EventType.Layout) _status = Features.OffSummary();
            if (_status != null)
                GUILayout.Label("Not running: " + _status + ". The game uses its normal behavior for these.", _warn);

            GUILayout.BeginHorizontal();
            for (int i = 0; i < Tabs.Length; i++)
                if (GUILayout.Button(Tabs[i], i == _tab ? _tabActive : _tabStyle)) { _tab = i; _scroll = Vector2.zero; }
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);

            if (Event.current.type == EventType.Repaint) _topY = GUILayoutUtility.GetLastRect().yMax;

            // No horizontal scroll bar ever; a vertical one only when the content is taller
            // than the space the screen allows.
            float viewHeight = Mathf.Max(80f, _window.height - _chromeHeight);
            _scroll = GUILayout.BeginScrollView(_scroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar,
                GUILayout.Height(viewHeight));
            GUILayout.BeginVertical();
            if (Event.current.type == EventType.Layout) _shownTab = _tab;
            switch (_shownTab)
            {
                case 0: DrawQualityOfLife(); break;
                case 1: DrawLoot(); break;
                case 2: DrawXp(); break;
                case 3: DrawSolo(); break;
            }
            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint) _contentHeight = GUILayoutUtility.GetLastRect().height + 4f;
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint) _scrollBottomY = GUILayoutUtility.GetLastRect().yMax;

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Changes apply right away and are saved automatically.  " +
                            Plugin.MenuHotkey.Value + " opens this menu.", _help);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Set to Default (vanilla settings)", _tabStyle, GUILayout.Width(270f))) SetTabToVanilla(_tab);
            GUILayout.EndHorizontal();

            if (Event.current.type == EventType.Repaint)
            {
                // Where the footer really ends, in window coordinates (layout positions are
                // not clipped, so this is right even when the window is currently too short).
                // Grow or shrink the non-scrolling part until the footer just fits.
                float needed = GUILayoutUtility.GetLastRect().yMax + _window_.padding.bottom + 8f;
                if (Mathf.Abs(needed - _window.height) > 0.5f) _chromeHeight += needed - _window.height;
            }

            GUI.DragWindow(new Rect(0, 0, 10000f, 40f));
        }

        private void DrawQualityOfLife()
        {
            Section("Camp");
            Toggle(Plugin.RoteMasteryEnabled, "Rote Mastery at every camp",
                "Also offer Rote Mastery (raise a skill's rank) at quick camps, not just at Campsites.");
            IntSlider(Plugin.RoteMasteryExhaustion, "Rote Mastery exhaustion", 0, 5, 1, v => v == 0 ? "None" : "+" + v,
                "Exhaustion the hero gains from Rote Mastery, at every camp. Vanilla 3.");

            Section("Skill draw redraws");
            Toggle(Plugin.GoldRerollEnabled, "Pay gold for more redraws",
                "After the 2 Fate redraws are used up, the Redraw button keeps working for gold.");
            if (Shown("goldRedraws", Plugin.GoldRerollEnabled.Value))
            {
                IntSlider(Plugin.GoldRerollCost, "Gold per redraw", GoldRerollPatch.MinCost, 1000, 10,
                    v => v + " gold", "Minimum 50.");
                if (Shown("dadMode", Plugin.DadMode))
                    Help("Gold redraws per skill pick: unlimited (Dad mode loot level).");
                else
                    IntSlider(Plugin.MaxGoldRedraws, "Gold redraws per skill pick", 0, 20, 1,
                        v => v == 0 ? "Unlimited" : v.ToString(), "0 = unlimited. Dad mode loot level is always unlimited.");
            }

            Section("Inventory");
            Choice(Plugin.InventoryLimit, "Inventory limit", Plugin.InventoryChoices,
                "Vanilla 200. When full, vendor purchases and stash withdrawals are blocked; loot never is.");
            Choice(Plugin.StashLimit, "Town stash limit", Plugin.StashChoices, "Vanilla 300.");
        }

        private void DrawLoot()
        {
            if (Plugin.MoreLootInstalled)
                Help("MoreLoot.dll is installed, so it handles extra loot and gold and these loot settings are off. " +
                     "Remove MoreLoot.dll to use them.");
            Toggle(Plugin.LootEnabled, "Extra loot and gold",
                "Turn the loot boost on or off. The overflow fix below works either way.");
            if (Shown("loot", Plugin.LootEnabled.Value))
            {
                Section("Main loot level");
                int level = (int)Plugin.LootLevelSetting.Value;
                int picked = GUILayout.SelectionGrid(level, LootLevelNames, 4, _tabStyle);
                if (picked != level) Plugin.LootLevelSetting.Value = (LootLevel)picked;
                Help(LootLevelHelp[Mathf.Clamp(picked, 0, LootLevelHelp.Length - 1)]);

                Section("Loot level by fight type");
                Help("\"Main\" follows the main loot level above. Gold follows each fight's level too.");
                foreach (FightType type in Plugin.FightTypes)
                {
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(type.Label, _plain, GUILayout.Width(150f));
                    int cur = (int)type.Level.Value;
                    int sel = GUILayout.SelectionGrid(cur, FightLevelNames, FightLevelNames.Length, _small);
                    if (sel != cur) type.Level.Value = (FightLootLevel)sel;
                    GUILayout.EndHorizontal();
                }

                Section("Gold");
                bool custom = Plugin.GoldMultiplierOverride.Value > 0f;
                bool wantCustom = GUILayout.Toggle(custom, " Set the gold multiplier myself", _label);
                if (wantCustom != custom) Plugin.GoldMultiplierOverride.Value = wantCustom ? Plugin.GoldMultiplier : 0f;
                if (Shown("customGold", custom))
                    FloatSlider(Plugin.GoldMultiplierOverride, "Gold multiplier", 1f, 10f, 0.25f, v => v.ToString("0.##") + "x", null);
                else
                    Help("Gold follows each fight's loot level: 1x / 2x / 3x / 4x.");
            }

            Section("Reward screen");
            Toggle(Plugin.LootOverflowFix, "Keep rewards that don't fit",
                "The reward screen holds 8 rewards; extras normally vanish. This puts them straight in your inventory.");
            if (Shown("overflow", Plugin.LootOverflowFix.Value))
                Toggle(Plugin.LootOverflowPopup, "Show a popup listing them", null);
            Help("Loot changes apply from the next reward screen.");
        }

        private void DrawXp()
        {
            Toggle(Plugin.XpEnabled, "XP multiplier", "Multiply all XP your heroes gain.");
            if (Shown("xp", Plugin.XpEnabled.Value))
                FloatSlider(Plugin.XpMultiplier, "Multiplier", 1f, 5f, 0.1f, v => v.ToString("0.0") + "x",
                    "1.5x = +50%. Solo Realm mode's own XP bonus stacks on top.");
        }

        private void DrawSolo()
        {
            Toggle(Plugin.SoloEnabled, "Solo Realm mode bonus",
                "Only in solo Realm mode: your hero gets extra Action Points and card draw every turn.");
            if (Shown("solo", Plugin.SoloEnabled.Value))
            {
                IntSlider(Plugin.SoloBonusAP, "Extra Action Points per turn", 0, 5, 1, v => "+" + v, null);
                IntSlider(Plugin.SoloBonusDraw, "Extra cards drawn per turn", 0, 5, 1, v => "+" + v, null);
                Help("Applies from the hero's next stat update (at the latest, the next battle).");
            }
        }

        // ------------------------------------------------------------------ controls

        private void Section(string text)
        {
            GUILayout.Space(10f);
            GUILayout.Label(text, _section);
        }

        private void Help(string text)
        {
            if (!string.IsNullOrEmpty(text)) GUILayout.Label(text, _help);
        }

        // A row of buttons, one per allowed value.
        private void Choice(ConfigEntry<int> entry, string label, int[] values, string help)
        {
            GUILayout.Label(label, _plain);
            int index = Array.IndexOf(values, entry.Value);
            string[] names = Array.ConvertAll(values, v => v.ToString("#,0"));
            int picked = GUILayout.SelectionGrid(index, names, values.Length, _small);
            if (picked != index && picked >= 0) entry.Value = values[picked];
            Help(help);
        }

        private void Toggle(ConfigEntry<bool> entry, string label, string help)
        {
            bool v = GUILayout.Toggle(entry.Value, " " + label, _label);
            if (v != entry.Value) entry.Value = v;
            Help(help);
        }

        // The setting only changes when the player uses the -, slider or + control. Just
        // showing a value (one set in the .cfg file, say, that isn't on the slider's steps
        // or is outside its range) leaves it exactly as it is.
        private void IntSlider(ConfigEntry<int> entry, string label, int min, int max, int step,
            Func<int, string> format, string help)
        {
            int value = entry.Value, shown = Mathf.Clamp(value, min, max);
            bool changed = false;
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _plain, GUILayout.Width(LabelWidth));
            if (GUILayout.Button("-", _tabStyle, GUILayout.Width(StepButtonWidth)))
            {
                value = Math.Max(min, shown - step); changed = true;
            }
            float raw = GUILayout.HorizontalSlider(shown, min, max, GUILayout.Width(SliderWidth));
            if (raw != shown)
            {
                value = Mathf.Clamp(min + Mathf.RoundToInt((raw - min) / step) * step, min, max); changed = true;
            }
            if (GUILayout.Button("+", _tabStyle, GUILayout.Width(StepButtonWidth)))
            {
                value = Math.Min(max, shown + step); changed = true;
            }
            GUILayout.Label(format(value), _value, GUILayout.Width(ValueWidth));
            GUILayout.EndHorizontal();
            if (changed && value != entry.Value) entry.Value = value;
            Help(help);
        }

        private void FloatSlider(ConfigEntry<float> entry, string label, float min, float max, float step,
            Func<float, string> format, string help)
        {
            float value = entry.Value, shown = Mathf.Clamp(value, min, max);
            bool changed = false;
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, _plain, GUILayout.Width(LabelWidth));
            if (GUILayout.Button("-", _tabStyle, GUILayout.Width(StepButtonWidth)))
            {
                value = Mathf.Max(min, shown - step); changed = true;
            }
            float raw = GUILayout.HorizontalSlider(shown, min, max, GUILayout.Width(SliderWidth));
            if (raw != shown)
            {
                value = Mathf.Clamp(min + Mathf.Round((raw - min) / step) * step, min, max); changed = true;
            }
            if (GUILayout.Button("+", _tabStyle, GUILayout.Width(StepButtonWidth)))
            {
                value = Mathf.Min(max, shown + step); changed = true;
            }
            if (changed) value = (float)Math.Round(value, 2);
            GUILayout.Label(format(value), _value, GUILayout.Width(ValueWidth));
            GUILayout.EndHorizontal();
            if (changed && Math.Abs(value - entry.Value) > 0.0001f) entry.Value = value;
            Help(help);
        }

        // Put every feature on this tab back to how the unmodded game behaves. Numbers that
        // only matter while a feature is on (gold cost, bonuses...) go back to the mod's
        // defaults, so switching the feature on again starts from sensible values.
        private static void SetTabToVanilla(int tab)
        {
            switch (tab)
            {
                case 0:
                    Plugin.RoteMasteryEnabled.Value = false;
                    Plugin.RoteMasteryExhaustion.Value = 3;
                    Plugin.GoldRerollEnabled.Value = false;
                    Default(Plugin.GoldRerollCost, Plugin.MaxGoldRedraws);
                    Plugin.InventoryLimit.Value = 200;
                    Plugin.StashLimit.Value = 300;
                    break;
                case 1:
                    Plugin.LootEnabled.Value = false;
                    Plugin.LootLevelSetting.Value = LootLevel.Vanilla;
                    Plugin.GoldMultiplierOverride.Value = 0f;
                    foreach (FightType type in Plugin.FightTypes) type.Level.Value = FightLootLevel.Default;
                    // The overflow fix stays as it is: it changes nothing in a vanilla game
                    // except that rewards beyond the 8 visible ones are no longer lost.
                    break;
                case 2:
                    Plugin.XpEnabled.Value = false;
                    Default(Plugin.XpMultiplier);
                    break;
                case 3:
                    Plugin.SoloEnabled.Value = false;
                    Default(Plugin.SoloBonusAP, Plugin.SoloBonusDraw);
                    break;
            }
        }

        private static void Default(params ConfigEntryBase[] entries)
        {
            foreach (ConfigEntryBase e in entries) e.BoxedValue = e.DefaultValue;
        }

        // ------------------------------------------------------------------ look

        private void EnsureStyles()
        {
            if (_stylesReady) return;
            _stylesReady = true;

            Texture2D panel = Solid(new Color(0.11f, 0.10f, 0.09f, 0.97f));
            Texture2D button = Solid(new Color(0.24f, 0.21f, 0.17f, 1f));
            Texture2D buttonHover = Solid(new Color(0.33f, 0.28f, 0.21f, 1f));
            Texture2D buttonActive = Solid(new Color(0.55f, 0.42f, 0.22f, 1f));
            Color text = new Color(0.93f, 0.89f, 0.80f);
            Color gold = new Color(1f, 0.80f, 0.42f);
            Color muted = new Color(0.68f, 0.64f, 0.57f);

            _window_ = new GUIStyle(GUI.skin.window) { padding = new RectOffset(18, 18, 14, 14) };
            _window_.normal.background = _window_.onNormal.background = panel;

            _title = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, wordWrap = false };
            _title.normal.textColor = gold;

            _section = new GUIStyle(GUI.skin.label) { fontSize = 17, fontStyle = FontStyle.Bold };
            _section.normal.textColor = gold;

            _label = new GUIStyle(GUI.skin.toggle) { fontSize = 16 };
            _label.normal.textColor = _label.onNormal.textColor = _label.hover.textColor = _label.onHover.textColor = text;

            _plain = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            _plain.normal.textColor = text;

            _help = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, padding = new RectOffset(26, 4, 0, 4) };
            _help.normal.textColor = muted;

            _warn = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true, padding = new RectOffset(4, 4, 2, 6) };
            _warn.normal.textColor = new Color(1f, 0.62f, 0.35f);

            _value = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleRight };
            _value.normal.textColor = gold;

            _tabStyle = new GUIStyle(GUI.skin.button) { fontSize = 15, padding = new RectOffset(10, 10, 8, 8) };
            _tabStyle.normal.background = button;
            _tabStyle.hover.background = buttonHover;
            _tabStyle.active.background = _tabStyle.onNormal.background = _tabStyle.onHover.background = buttonActive;
            _tabStyle.normal.textColor = _tabStyle.hover.textColor = _tabStyle.active.textColor = text;
            _tabStyle.onNormal.textColor = _tabStyle.onHover.textColor = Color.white;

            _tabActive = new GUIStyle(_tabStyle);
            _tabActive.normal.background = _tabActive.hover.background = buttonActive;
            _tabActive.normal.textColor = _tabActive.hover.textColor = Color.white;

            _small = new GUIStyle(_tabStyle) { fontSize = 14, padding = new RectOffset(6, 6, 6, 6) };

            _bigButton = new GUIStyle(_tabStyle) { fontSize = 18, fontStyle = FontStyle.Bold };
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }
    }
}
