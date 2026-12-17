// The Enchantress and socket crafter panels (Unity IMGUI), part of the mod menu class.
//
// Two windows:
//   Preview   the item as it will be with everything planned: new lines, changed values and
//             removed lines are marked, and existing lines can be forged or removed right there.
//             The planned changes, the total and Confirm sit at the bottom.
//   Options   what can be added, in tabs (Prefixes / Suffixes / Augment, the 3 choices, or
//             sockets). The current choice is highlighted; once a slot is full the rest are
//             greyed out until a choice is taken back.
//
// Everything shown comes from EnchantPatch.Panel (plain data). Clicks are queued and run in
// Update, so nothing changes between the GUI's layout and paint passes. Errors here count
// against the crafting feature, not against the menu.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GordianQoL
{
    internal sealed partial class ModMenu
    {
        private const int PreviewWindowId = 0x6753, OptionsWindowId = 0x6752;
        private const float PreviewWidth = 470f, OptionsWidth = 460f, Edge = 18f, Gap = 14f, TopSpace = 70f;
        private const float RowButtonHeight = 26f, IconSize = 22f;

        private EnchantPanel _craftShown;         // the panels as laid out this frame
        private EnchantAction _craftClicked;      // run in Update, outside the GUI passes
        private readonly List<EventSystem> _craftPausedEventSystems = new List<EventSystem>();

        private Rect _previewRect, _optionsRect;
        private bool _previewMoved, _optionsMoved;
        private Vector2 _previewScroll, _optionsScroll;
        private float _previewBodyH = 200f, _previewChromeH = 200f, _optionsBodyH = 300f, _optionsChromeH = 160f;
        private string _optionsTab;               // title of the open tab (titles carry counts, so match by first word)

        // ------------------------------------------------------------------ input

        private void UpdateCraftPanels()
        {
            try
            {
                EnchantAction clicked = _craftClicked;
                _craftClicked = null;
                if (clicked != null && !Features.Enchanting.Off) EnchantPatch.Perform(clicked);

                // While the mouse is over a panel, the game's own UI underneath ignores it.
                bool over = false;
                if (!_open && _craftShown != null)
                {
                    Vector3 m = Input.mousePosition;
                    var p = new Vector2(m.x / _guiScale, (Screen.height - m.y) / _guiScale);
                    over = (_previewRect.width > 0f && _previewRect.Contains(p)) || (_optionsRect.width > 0f && _optionsRect.Contains(p));
                }
                if (over)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        EventSystem current = EventSystem.current;
                        if (current == null || !current.enabled) break;
                        current.enabled = false;
                        _craftPausedEventSystems.Add(current);
                    }
                }
                else if (_craftPausedEventSystems.Count > 0)
                    ResumeCraftEventSystems();
            }
            catch (Exception e)
            {
                ResumeCraftEventSystems();
                Features.Enchanting.Fail("handling the crafting panels", e);
            }
        }

        private void ResumeCraftEventSystems()
        {
            foreach (EventSystem paused in _craftPausedEventSystems)
            {
                try { if (paused != null) paused.enabled = true; }
                catch (Exception) { }
            }
            _craftPausedEventSystems.Clear();
        }

        // ------------------------------------------------------------------ windows

        private void DrawCraftPanels(float screenW, float screenH)
        {
            if (Event.current.type == EventType.Layout)
            {
                _craftShown = Features.Enchanting.Off ? null : EnchantPatch.Panel;
                if (_craftShown != null) EnsureCraftStyles(EnchantPatch.Theme);
            }
            EnchantPanel p = _craftShown;
            if (p == null || _cWindow == null) return;
            try
            {
                // Options: along the right edge.
                float oh = Mathf.Min(_optionsChromeH + _optionsBodyH, screenH - TopSpace - Edge);
                if (!_optionsMoved) _optionsRect = new Rect(screenW - OptionsWidth - Edge, TopSpace, OptionsWidth, oh);
                _optionsRect.width = OptionsWidth;
                _optionsRect.height = oh;
                _optionsRect.x = Mathf.Clamp(_optionsRect.x, 0f, Mathf.Max(0f, screenW - OptionsWidth));
                _optionsRect.y = Mathf.Clamp(_optionsRect.y, 0f, Mathf.Max(0f, screenH - oh));

                // Preview: right next to Options, to its left with the tops lined up (it follows
                // Options when that is dragged, until the Preview itself is dragged).
                float ph = 0f;
                if (!_previewMoved)
                {
                    _previewRect.x = Mathf.Max(Edge, _optionsRect.x - Gap - PreviewWidth);
                    _previewRect.y = _optionsRect.y;
                }
                ph = Mathf.Min(_previewChromeH + _previewBodyH, screenH - _previewRect.y - Edge);
                if (ph < 240f) { _previewRect.y = Mathf.Max(Edge, screenH - Edge - 240f); ph = Mathf.Min(_previewChromeH + _previewBodyH, screenH - _previewRect.y - Edge); }
                _previewRect.width = PreviewWidth;
                _previewRect.height = ph;
                _previewRect.x = Mathf.Clamp(_previewRect.x, 0f, Mathf.Max(0f, screenW - PreviewWidth));
                _previewRect.y = Mathf.Clamp(_previewRect.y, 0f, Mathf.Max(0f, screenH - ph));

                Rect before = _previewRect;
                _previewRect = GUI.Window(PreviewWindowId, _previewRect, DrawPreviewWindow, "", PreviewStyle(p.Rarity));
                if (_previewRect.position != before.position) _previewMoved = true;

                before = _optionsRect;
                _optionsRect = GUI.Window(OptionsWindowId, _optionsRect, DrawOptionsWindow, "", _cWindow);
                if (_optionsRect.position != before.position) _optionsMoved = true;
            }
            catch (Exception e) when (!(e is ExitGUIException))
            {
                Features.Enchanting.Fail("drawing the crafting panels", e);
                _craftShown = null;
            }
        }

        // ------------------------------------------------------------------ Preview

        private void DrawPreviewWindow(int id)
        {
            EnchantPanel p = _craftShown;
            if (p == null) return;
            Texture2D[] skin = PushScrollbar();
            try
            {
                GUIStyle frame = PreviewStyle(p.Rarity);
                float inner = PreviewWidth - frame.padding.horizontal;
                if (Event.current.type == EventType.Layout) _selectedLineShown = _selectedLineKey;

                // Like the game's item tooltip: the name in its rarity colour, the tier shield beside
                // the "Rare Ring" line, then the affix lines centred.
                GUILayout.Label("<color=" + p.RarityHex + ">" + (p.Title ?? "") + "</color>", _cItemName, GUILayout.Width(inner));
                GUILayout.BeginHorizontal(GUILayout.Width(inner));
                if (p.TierIcon != null) GUILayout.Label(p.TierIcon, _cChipIcon, GUILayout.Width(ShieldSize), GUILayout.Height(ShieldSize));
                else GUILayout.Space(ShieldSize);
                GUILayout.Label(p.TypeLine ?? "", _cTypeLine, GUILayout.Width(inner - 2f * ShieldSize - 8f), GUILayout.Height(ShieldSize));
                GUILayout.Space(ShieldSize);
                GUILayout.EndHorizontal();
                GUILayout.Label(p.ModeName + "   ·   " + p.Subtitle, _cCardFaint, GUILayout.Width(inner));
                if (!string.IsNullOrEmpty(p.Note)) GUILayout.Label(p.Note, p.NoteIsWarning ? _cWarnCentered : _cGoodCentered, GUILayout.Width(inner));
                Divider();

                float view = Mathf.Max(60f, _previewRect.height - _previewChromeH);
                _previewScroll = GUILayout.BeginScrollView(_previewScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(view));
                float rowWidth = inner - 12f;
                GUILayout.BeginVertical();
                if (p.Lines.Count == 0) GUILayout.Label("No affixes", _cCardFaint, GUILayout.Width(rowWidth));
                bool anyClickable = false;
                foreach (PanelLine line in p.Lines)
                {
                    DrawCardLine(line, rowWidth);
                    if (line.Buttons.Count > 0) anyClickable = true;
                }
                if (!string.IsNullOrEmpty(p.SocketSummary))
                {
                    GUILayout.Space(4f);
                    GUILayout.Label(p.SocketSummary, _cSocketLine, GUILayout.Width(rowWidth));
                }
                if (anyClickable && _selectedLineShown == null)
                    GUILayout.Label("Click a line to " + (p.LinesNote != null && p.LinesNote.StartsWith("Recolour") ? "recolour or undo it." : "forge, remove or undo it."), _cCardFaint, GUILayout.Width(rowWidth));
                if (!string.IsNullOrEmpty(p.LinesNote)) GUILayout.Label(p.LinesNote, _cCardFaint, GUILayout.Width(rowWidth));

                GUILayout.Space(10f);
                GUILayout.Label(p.Plan.Count > 0 ? "Planned changes  (" + p.Plan.Count + ")" : "Planned changes", _cHeading);
                if (p.Plan.Count == 0) GUILayout.Label(p.PlanEmpty, _cMuted, GUILayout.Width(rowWidth));
                foreach (PanelLine line in p.Plan) DrawPlanLine(line, rowWidth);
                GUILayout.EndVertical();
                if (Event.current.type == EventType.Repaint) _previewBodyH = GUILayoutUtility.GetLastRect().height + 6f;
                GUILayout.EndScrollView();

                // Footer: the total and Confirm, always in view.
                Divider();
                if (p.Plan.Count > 0)
                {
                    GUILayout.Label("Total cost", _cHeading);
                    DrawCostChips(p.TotalCost, inner);
                    GUILayout.Space(8f);
                    GUILayout.BeginHorizontal();
                    Button(p.Clear, _cQuiet, GUILayout.Width(80f), GUILayout.Height(40f));
                    GUILayout.Space(8f);
                    Button(p.Confirm, _cPrimary, GUILayout.Height(40f), GUILayout.ExpandWidth(true));
                    GUILayout.EndHorizontal();
                    if (!p.CanAfford) GUILayout.Label("Not enough resources for the whole plan. Take something back (×) or gather more.", _cWarn, GUILayout.Width(inner));
                }
                else
                    GUILayout.Label("Nothing is spent until you confirm.", _cMuted, GUILayout.Width(inner));

                FitWindow(ref _previewChromeH, _previewRect.height, frame);
                GUI.DragWindow(new Rect(0, 0, 10000f, 70f));
            }
            catch (Exception e) when (!(e is ExitGUIException))
            {
                Features.Enchanting.Fail("drawing the Preview", e);
                throw;   // let Unity finish this frame's GUI; the panels are skipped from the next frame
            }
            finally
            {
                PopScrollbar(skin);
            }
        }

        // ------------------------------------------------------------------ Options

        private void DrawOptionsWindow(int id)
        {
            EnchantPanel p = _craftShown;
            if (p == null) return;
            Texture2D[] skin = PushScrollbar();
            try
            {
                float inner = OptionsWidth - _cWindow.padding.horizontal;
                GUILayout.Label("OPTIONS", _cCaption);

                // The open tab is kept by its first word (titles carry counts like "Prefixes 1/2").
                int tabIndex = 0;
                if (Event.current.type == EventType.Layout || _shownOptionsTab < 0 || _shownOptionsTab >= p.Tabs.Count)
                {
                    for (int i = 0; i < p.Tabs.Count; i++)
                        if (_optionsTab != null && FirstWord(p.Tabs[i].Title) == _optionsTab) tabIndex = i;
                    _shownOptionsTab = tabIndex;
                }
                tabIndex = _shownOptionsTab;

                if (p.Tabs.Count > 1)
                {
                    GUILayout.BeginHorizontal();
                    float w = (inner - (p.Tabs.Count - 1) * 4f) / p.Tabs.Count;
                    for (int i = 0; i < p.Tabs.Count; i++)
                    {
                        if (GUILayout.Button(p.Tabs[i].Title, i == tabIndex ? _cTabOn : _cTab, GUILayout.Width(w), GUILayout.Height(32f)))
                        {
                            _optionsTab = FirstWord(p.Tabs[i].Title);
                            _optionsScroll = Vector2.zero;
                        }
                        if (i < p.Tabs.Count - 1) GUILayout.Space(4f);
                    }
                    GUILayout.EndHorizontal();
                }
                else if (p.Tabs.Count == 1)
                    GUILayout.Label(p.Tabs[0].Title, _cTitle, GUILayout.Width(inner));

                OptionTab tab = p.Tabs.Count > 0 ? p.Tabs[Mathf.Clamp(tabIndex, 0, p.Tabs.Count - 1)] : null;
                if (tab != null)
                {
                    if (!string.IsNullOrEmpty(tab.Header)) GUILayout.Label(tab.Header, _cMuted, GUILayout.Width(inner));
                    if (!string.IsNullOrEmpty(tab.Hint)) GUILayout.Label(tab.Hint, _cHint, GUILayout.Width(inner));
                }
                Divider();

                float view = Mathf.Max(60f, _optionsRect.height - _optionsChromeH);
                _optionsScroll = GUILayout.BeginScrollView(_optionsScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Height(view));
                float rowWidth = inner - 12f;
                GUILayout.BeginVertical();
                if (tab == null) GUILayout.Label("Nothing to choose for this item.", _cMuted);
                else
                    foreach (OptionGroup group in tab.Groups)
                    {
                        if (!string.IsNullOrEmpty(group.Title))
                        {
                            GUILayout.Space(6f);
                            GUILayout.Label(group.Title, _cHeading);
                        }
                        if (!string.IsNullOrEmpty(group.Hint)) GUILayout.Label(group.Hint, _cHint, GUILayout.Width(rowWidth));
                        foreach (PanelLine row in group.Rows) DrawLine(row, rowWidth);
                    }
                GUILayout.EndVertical();
                if (Event.current.type == EventType.Repaint) _optionsBodyH = GUILayoutUtility.GetLastRect().height + 6f;
                GUILayout.EndScrollView();

                Divider();
                if (tab != null && tab.Footer != null)
                {
                    Button(tab.Footer, _cButton, GUILayout.Height(32f), GUILayout.ExpandWidth(true));
                    if (!string.IsNullOrEmpty(tab.FooterNote)) GUILayout.Label(tab.FooterNote, _cMuted, GUILayout.Width(inner));
                }
                if (!string.IsNullOrEmpty(p.Help)) GUILayout.Label(p.Help, _cMuted, GUILayout.Width(inner));
                GUILayout.Label("Drag a window by its top to move it.  " + Plugin.MenuHotkey.Value + " has the settings.", _cFaint, GUILayout.Width(inner));

                FitWindow(ref _optionsChromeH, _optionsRect.height, _cWindow);
                GUI.DragWindow(new Rect(0, 0, 10000f, 40f));
            }
            catch (Exception e) when (!(e is ExitGUIException))
            {
                Features.Enchanting.Fail("drawing the Options", e);
                throw;
            }
            finally
            {
                PopScrollbar(skin);
            }
        }

        private int _shownOptionsTab = -1;
        private string _selectedLineKey, _selectedLineShown;   // the clicked line (its buttons show under it)
        private const float ShieldSize = 30f;

        // A line of the item card: centred like the tooltip. Clicking a line that has actions
        // opens its buttons underneath; clicking it again closes them.
        private void DrawCardLine(PanelLine line, float width)
        {
            bool clickable = line.Buttons.Count > 0;
            bool selected = clickable && line.Key != null && _selectedLineShown == line.Key;
            GUIStyle style = CardLineStyle(line.State, selected, clickable, line.Icon != null);
            var content = line.Icon != null ? new GUIContent(" " + line.Text, line.Icon) : new GUIContent(line.Text);
            if (clickable)
            {
                if (GUILayout.Button(content, style, GUILayout.Width(width)))
                    _selectedLineKey = selected ? null : line.Key;
            }
            else GUILayout.Label(content, style, GUILayout.Width(width));

            string tag = TagText(line);
            if (selected)
            {
                string detail = string.IsNullOrEmpty(tag) ? line.Detail : tag + "    " + line.Detail;
                if (!string.IsNullOrEmpty(detail)) GUILayout.Label(detail, _cCardTag, GUILayout.Width(width));
                GUILayout.BeginHorizontal(GUILayout.Width(width));
                GUILayout.FlexibleSpace();
                DrawLineButtons(line);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }
            else if (!string.IsNullOrEmpty(tag))
                GUILayout.Label(tag, _cCardTag, GUILayout.Width(width));
            GUILayout.Space(2f);
        }

        private string TagText(PanelLine line)
        {
            if (string.IsNullOrEmpty(line.Tag)) return null;
            string color = line.State == LineState.New ? _hexGood : line.State == LineState.Removed ? _hexRemoved : _hexGold;
            return "<b><color=" + color + ">" + line.Tag + "</color></b>";
        }

        // Card line styles, by state: a tint and a side bar for new and changed lines, a gold
        // frame for the open line, grey for removed ones; a soft highlight on hover when clickable.
        private readonly Dictionary<string, GUIStyle> _cardStyles = new Dictionary<string, GUIStyle>();

        private GUIStyle CardLineStyle(LineState state, bool selected, bool clickable, bool icon)
        {
            string key = state + "|" + selected + "|" + clickable + "|" + icon;
            GUIStyle s;
            if (_cardStyles.TryGetValue(key, out s)) return s;
            s = new GUIStyle(GUI.skin.label)
            {
                fontSize = 15, wordWrap = true, richText = true, alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(12, 12, 5, 5), margin = new RectOffset(0, 0, 1, 1), border = new RectOffset(6, 6, 6, 6),
                imagePosition = ImagePosition.ImageLeft
            };
            if (icon) s.fixedHeight = 34f;
            bool grey = state == LineState.Removed || state == LineState.Unavailable;
            Color text = grey ? Hex(_hexRemoved) : Hex("#F2EDE2");
            s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = text;
            Texture2D normal = null, hover = null;
            switch (state)
            {
                case LineState.New: normal = Rounded(Hex(_hexGood, 0.10f), Hex(_hexGood, 0.55f), 4); hover = Rounded(Hex(_hexGood, 0.16f), Hex(_hexGood, 0.8f), 4); break;
                case LineState.Changed: normal = Rounded(Hex(_hexGold, 0.08f), Hex(_hexGold, 0.45f), 4); hover = Rounded(Hex(_hexGold, 0.14f), Hex(_hexGold, 0.8f), 4); break;
                default: hover = Rounded(Hex("#FFFFFF", 0.05f), Hex("#8C7D60", 0.6f), 4); break;
            }
            if (selected) normal = hover = Rounded(Hex(_hexGold, 0.12f), Hex(_hexGold), 4);
            s.normal.background = normal;
            if (clickable)
            {
                s.hover.background = hover;
                s.active.background = Rounded(Hex(_hexGold, 0.18f), Hex(_hexGold), 4);
            }
            else s.hover.background = normal;
            _cardStyles[key] = s;
            return s;
        }

        // The Preview's window: the game's tooltip frame for the item's rarity when it could be
        // borrowed, otherwise a dark frame in the rarity's colour.
        private readonly Dictionary<ItemRarityKey, GUIStyle> _frameStyles = new Dictionary<ItemRarityKey, GUIStyle>();

        private GUIStyle PreviewStyle(GordianQuest.ItemRarity rarity)
        {
            var key = new ItemRarityKey((int)rarity);
            GUIStyle s;
            if (_frameStyles.TryGetValue(key, out s)) return s;
            s = new GUIStyle(_cWindow);
            PanelTheme theme = _cStylesFor as PanelTheme;
            Texture2D frame;
            if (theme != null && theme.Frames.TryGetValue(rarity, out frame) && frame != null)
            {
                s.normal.background = s.onNormal.background = frame;
                RectOffset b;
                s.border = theme.FrameBorders.TryGetValue(rarity, out b) && b != null ? b : new RectOffset();
                s.padding = new RectOffset(Math.Max(22, s.border.left / 2 + 14), Math.Max(22, s.border.right / 2 + 14),
                                           Math.Max(18, s.border.top / 2 + 10), Math.Max(18, s.border.bottom / 2 + 12));
            }
            else
            {
                string hex = rarity == GordianQuest.ItemRarity.Magic ? "#8888FF" : rarity == GordianQuest.ItemRarity.Rare ? "#FFFF77"
                           : rarity == GordianQuest.ItemRarity.Legendary ? "#AF6025" : "#8C8A86";
                s.normal.background = s.onNormal.background = Rounded(Hex("#141210", 0.97f), Hex(hex, 0.85f), 6);
                s.border = new RectOffset(8, 8, 8, 8);
                s.padding = new RectOffset(22, 22, 18, 18);
            }
            _frameStyles[key] = s;
            return s;
        }

        private struct ItemRarityKey : IEquatable<ItemRarityKey>
        {
            private readonly int _v;
            public ItemRarityKey(int v) { _v = v; }
            public bool Equals(ItemRarityKey o) => o._v == _v;
            public override int GetHashCode() => _v;
        }

        private static string FirstWord(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            int i = s.IndexOf(' ');
            return i < 0 ? s : s.Substring(0, i);
        }

        // Grows or shrinks the non-scrolling part of a window until its footer just fits.
        private void FitWindow(ref float chrome, float windowHeight, GUIStyle window)
        {
            if (Event.current.type != EventType.Repaint) return;
            float needed = GUILayoutUtility.GetLastRect().yMax + window.padding.bottom + 6f;
            if (Mathf.Abs(needed - windowHeight) > 0.5f) chrome += needed - windowHeight;
            chrome = Mathf.Clamp(chrome, 80f, 700f);
        }

        // ------------------------------------------------------------------ rows

        // One line: an optional icon, the text with its detail line (and tag) below, and the
        // line's buttons on the right. Widths are fixed so text wraps instead of pushing the
        // buttons out of the window.
        private void DrawLine(PanelLine line, float width)
        {
            float buttons = 0f;
            foreach (EnchantAction a in line.Buttons) buttons += ButtonWidth(a) + 4f;
            float icon = line.Icon != null ? IconSize + 8f : 0f;
            // Many buttons go on their own row under the text, so the text keeps its room.
            bool stacked = buttons > width * 0.42f;
            float textWidth = Mathf.Max(120f, width - (stacked ? 0f : buttons) - icon - 20f);

            bool grey = line.State == LineState.Unavailable || line.State == LineState.Removed;
            GUILayout.BeginHorizontal(RowStyle(line.State), GUILayout.Width(width));
            if (line.Icon != null)
            {
                GUILayout.BeginVertical(GUILayout.Width(IconSize + 4f));
                GUILayout.Space(2f);
                Color old = GUI.color;
                if (grey) GUI.color = new Color(1f, 1f, 1f, 0.35f);
                GUILayout.Label(line.Icon, GUIStyle.none, GUILayout.Width(IconSize), GUILayout.Height(IconSize));
                GUI.color = old;
                GUILayout.EndVertical();
                GUILayout.Space(4f);
            }
            GUILayout.BeginVertical(GUILayout.Width(textWidth));
            GUILayout.Label(line.Text ?? "", grey ? _cGreyText : _cText, GUILayout.Width(textWidth));
            string detail = DetailWithTag(line);
            if (!string.IsNullOrEmpty(detail)) GUILayout.Label(detail, grey ? _cFaint : _cMuted, GUILayout.Width(textWidth));
            if (stacked && line.Buttons.Count > 0)
            {
                GUILayout.Space(3f);
                GUILayout.BeginHorizontal();
                DrawLineButtons(line);
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
            }
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            if (!stacked && line.Buttons.Count > 0)
            {
                GUILayout.BeginVertical();
                GUILayout.Space(2f);
                GUILayout.BeginHorizontal();
                DrawLineButtons(line);
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(3f);
        }

        private void DrawLineButtons(PanelLine line)
        {
            foreach (EnchantAction a in line.Buttons)
            {
                GUIStyle style = a.Quiet ? _cQuiet : a.On ? _cButtonOn : _cButton;
                Button(a, style, GUILayout.Width(ButtonWidth(a)), GUILayout.Height(RowButtonHeight));
                GUILayout.Space(4f);
            }
        }

        private void DrawPlanLine(PanelLine line, float width)
        {
            float buttons = 0f;
            foreach (EnchantAction a in line.Buttons) buttons += ButtonWidth(a) + 4f;
            float textWidth = Mathf.Max(120f, width - buttons - 14f);
            GUILayout.BeginHorizontal(_cRowPlan, GUILayout.Width(width));
            GUILayout.BeginVertical(GUILayout.Width(textWidth));
            GUILayout.Label(line.Text ?? "", _cText, GUILayout.Width(textWidth));
            if (line.Cost != null && line.Cost.Count > 0) DrawSmallCost(line.Cost);
            else if (!string.IsNullOrEmpty(line.Detail)) GUILayout.Label(line.Detail, _cCost, GUILayout.Width(textWidth));
            GUILayout.EndVertical();
            GUILayout.FlexibleSpace();
            foreach (EnchantAction a in line.Buttons)
                Button(a, _cQuiet, GUILayout.Width(ButtonWidth(a)), GUILayout.Height(RowButtonHeight));
            GUILayout.EndHorizontal();
            GUILayout.Space(2f);
        }

        // The total as the game shows a craft's price: each item's picture in a small frame, with
        // "have / need" in green (enough) or red (short) and the item's name underneath.
        private const float ChipWidth = 136f, ChipBox = 46f;

        private void DrawCostChips(List<CostChip> chips, float width)
        {
            int perRow = Mathf.Max(1, Mathf.FloorToInt((width + 6f) / (ChipWidth + 6f)));
            for (int start = 0; start < chips.Count; start += perRow)
            {
                GUILayout.BeginHorizontal();
                for (int i = start; i < Math.Min(chips.Count, start + perRow); i++)
                {
                    CostChip c = chips[i];
                    bool enough = c.Have >= c.Need;
                    GUILayout.BeginHorizontal(GUILayout.Width(ChipWidth));
                    GUILayout.BeginVertical(_cChipBox, GUILayout.Width(ChipBox), GUILayout.Height(ChipBox));
                    if (c.Icon != null) GUILayout.Label(c.Icon, _cChipIcon, GUILayout.Width(ChipBox - 10f), GUILayout.Height(ChipBox - 10f));
                    else GUILayout.Label(Initials(c.Name), _cChipLetter, GUILayout.Width(ChipBox - 10f), GUILayout.Height(ChipBox - 10f));
                    GUILayout.EndVertical();
                    GUILayout.Space(6f);
                    GUILayout.BeginVertical();
                    GUILayout.Space(3f);
                    GUILayout.Label(c.Have + "/" + c.Need, enough ? _cChipEnough : _cChipShort);
                    GUILayout.Label(c.Name, _cChipName, GUILayout.Width(ChipWidth - ChipBox - 8f));
                    GUILayout.EndVertical();
                    GUILayout.EndHorizontal();
                    GUILayout.Space(6f);
                }
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                GUILayout.Space(4f);
            }
        }

        // A plan line's price in small: each item's picture followed by the amount.
        private void DrawSmallCost(List<CostChip> chips)
        {
            GUILayout.BeginHorizontal();
            foreach (CostChip c in chips)
            {
                if (c.Icon != null)
                {
                    GUILayout.Label(c.Icon, _cChipIcon, GUILayout.Width(18f), GUILayout.Height(18f));
                    GUILayout.Label(c.Need.ToString(), _cCost);
                }
                else GUILayout.Label(c.Need + " " + c.Name, _cCost);
                GUILayout.Space(10f);
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
        }

        private static string Initials(string name)
        {
            if (string.IsNullOrEmpty(name)) return "?";
            string s = "";
            foreach (string w in name.Split(' ')) if (w.Length > 0 && s.Length < 2) s += char.ToUpperInvariant(w[0]);
            return s;
        }

        private string DetailWithTag(PanelLine line)
        {
            if (string.IsNullOrEmpty(line.Tag)) return line.Detail;
            string color;
            switch (line.State)
            {
                case LineState.New: color = _hexGood; break;
                case LineState.Removed: color = _hexRemoved; break;
                default: color = _hexGold; break;
            }
            string tag = "<b><color=" + color + ">" + line.Tag + "</color></b>";
            return string.IsNullOrEmpty(line.Detail) ? tag : tag + "    " + line.Detail;
        }

        private GUIStyle RowStyle(LineState state)
        {
            switch (state)
            {
                case LineState.New: return _cRowNew;
                case LineState.Changed: return _cRowChanged;
                case LineState.Selected: return _cRowSelected;
                default: return _cRow;
            }
        }

        private float ButtonWidth(EnchantAction a)
        {
            GUIStyle style = a.Quiet ? _cQuiet : a.On ? _cButtonOn : _cButton;
            float w = style.CalcSize(new GUIContent(a.Label)).x + (a.Icon != null ? 18f : 0f);
            return Mathf.Max(a.Quiet ? 30f : 44f, Mathf.Ceil(w));
        }

        private void Button(EnchantAction action, GUIStyle style, params GUILayoutOption[] options)
        {
            if (action == null) return;
            bool old = GUI.enabled;
            GUI.enabled = action.Enabled;
            var content = action.Icon != null ? new GUIContent(action.Label, action.Icon) : new GUIContent(action.Label);
            if (GUILayout.Button(content, style, options) && action.Enabled) _craftClicked = action;
            GUI.enabled = old;
        }

        private void Divider()
        {
            GUILayout.Space(6f);
            GUILayout.Box(GUIContent.none, _cDivider, GUILayout.ExpandWidth(true), GUILayout.Height(1f));
            GUILayout.Space(6f);
        }

        // Slim scroll bars while the panels draw; the game's skin is put back afterwards.
        private Texture2D[] PushScrollbar()
        {
            GUIStyle bar = GUI.skin.verticalScrollbar, thumb = GUI.skin.verticalScrollbarThumb;
            var saved = new[] { bar.normal.background, thumb.normal.background };
            _savedBarWidth = bar.fixedWidth;
            _savedThumbWidth = thumb.fixedWidth;
            bar.normal.background = _texTrack;
            thumb.normal.background = _texThumb;
            bar.fixedWidth = 6f;
            thumb.fixedWidth = 6f;
            return saved;
        }

        private float _savedBarWidth, _savedThumbWidth;

        private void PopScrollbar(Texture2D[] saved)
        {
            GUIStyle bar = GUI.skin.verticalScrollbar, thumb = GUI.skin.verticalScrollbarThumb;
            bar.normal.background = saved[0];
            thumb.normal.background = saved[1];
            bar.fixedWidth = _savedBarWidth;
            thumb.fixedWidth = _savedThumbWidth;
        }

        // ------------------------------------------------------------------ look
        // Dark, warm panels with thin gold-grey frames and gold accents, like the game's own UI.
        // The window background is the game's own frame when it could be borrowed.

        private GUIStyle _cWindow, _cCaption, _cTitle, _cHeading, _cText, _cGreyText, _cMuted, _cFaint, _cHint, _cGood, _cWarn,
                         _cTotal, _cTotalShort, _cCost, _cButton, _cButtonOn, _cQuiet, _cPrimary, _cTab, _cTabOn,
                         _cRow, _cRowNew, _cRowChanged, _cRowSelected, _cRowPlan, _cDivider,
                         _cChipBox, _cChipIcon, _cChipLetter, _cChipEnough, _cChipShort, _cChipName,
                         _cItemName, _cTypeLine, _cCardFaint, _cCardTag, _cSocketLine, _cGoodCentered, _cWarnCentered;
        private Texture2D _texTrack, _texThumb;
        private string _hexGood = "#8ED377", _hexGold = "#E6C26E", _hexRemoved = "#8A847A";
        private object _cStylesFor = "none";
        private static Font _serif;
        private static bool _serifTried;

        private void EnsureCraftStyles(PanelTheme theme)
        {
            if (ReferenceEquals(_cStylesFor, theme) && _cWindow != null) return;
            _cStylesFor = theme;

            bool light = theme != null && theme.Panel != null && theme.Light;
            Color text = light ? Hex("#2A2119") : Hex("#ECE3CF");
            Color muted = light ? Hex("#5E5244") : Hex("#A59C88");
            Color faint = light ? Hex("#8C8274") : Hex("#6F695F");
            Color gold = light ? Hex("#7A4F0E") : Hex("#E6C26E");
            Color good = light ? Hex("#2E7D32") : Hex("#8ED377");
            Color warn = light ? Hex("#A3471A") : Hex("#EBA35E");
            Color red = light ? Hex("#A3301A") : Hex("#E57B5F");
            _hexGood = light ? "#2E7D32" : "#8ED377";
            _hexGold = light ? "#7A4F0E" : "#E6C26E";
            _hexRemoved = light ? "#8C8274" : "#8A847A";

            Font serif = theme != null && theme.Font != null ? theme.Font : Serif();

            _cWindow = new GUIStyle(GUI.skin.window) { padding = new RectOffset(20, 20, 16, 16), border = new RectOffset(8, 8, 8, 8) };
            _cWindow.normal.background = _cWindow.onNormal.background = Rounded(Hex("#1B1917", 0.97f), Hex("#6A604E"), 6);
            if (theme != null && theme.Panel != null)
            {
                _cWindow.normal.background = _cWindow.onNormal.background = theme.Panel;
                _cWindow.border = theme.PanelBorder ?? new RectOffset();
                RectOffset b = _cWindow.border;
                _cWindow.padding = new RectOffset(Math.Max(20, b.left / 2 + 12), Math.Max(20, b.right / 2 + 12),
                                                  Math.Max(16, b.top / 2 + 10), Math.Max(16, b.bottom / 2 + 10));
            }

            _cCaption = Label(11, gold, FontStyle.Bold);
            _cCaption.margin = new RectOffset(0, 0, 0, 2);
            _cTitle = Label(21, Hex(light ? "#3A2A14" : "#F3E7C9"), FontStyle.Normal);
            _cTitle.font = serif;
            _cHeading = Label(15, gold, FontStyle.Bold);
            _cHeading.font = serif;
            _cHeading.margin = new RectOffset(0, 0, 4, 2);
            _cText = Label(14, text, FontStyle.Normal);
            _cGreyText = Label(14, faint, FontStyle.Normal);
            _cMuted = Label(12, muted, FontStyle.Normal);
            _cFaint = Label(11, faint, FontStyle.Normal);
            _cHint = Label(12, warn, FontStyle.Italic);
            _cGood = Label(13, good, FontStyle.Normal);
            _cWarn = Label(13, warn, FontStyle.Normal);
            _cTotal = Label(15, gold, FontStyle.Bold);
            _cTotalShort = Label(15, red, FontStyle.Bold);
            _cCost = Label(12, muted, FontStyle.Normal);

            _cButton = ButtonStyle(13, text, Rounded(Hex("#2C2824"), Hex("#7C6E55"), 4), Rounded(Hex("#3A332B"), Hex("#E6C26E"), 4), Rounded(Hex("#4A3F2F"), Hex("#E6C26E"), 4));
            _cButtonOn = ButtonStyle(13, gold, Rounded(Hex("#45391F"), Hex("#E6C26E"), 4), Rounded(Hex("#45391F"), Hex("#F1D48A"), 4), Rounded(Hex("#45391F"), Hex("#F1D48A"), 4));
            _cButtonOn.fontStyle = FontStyle.Bold;
            _cQuiet = ButtonStyle(13, muted, null, Rounded(Hex("#FFFFFF", 0.06f), Hex("#7C6E55"), 4), Rounded(Hex("#FFFFFF", 0.10f), Hex("#E6C26E"), 4));
            _cQuiet.hover.textColor = text;
            _cPrimary = ButtonStyle(16, Hex("#1C160E"), Rounded(Hex("#C9A04A"), Hex("#F1D184"), 5), Rounded(Hex("#D8B05A"), Hex("#F7DE9C"), 5), Rounded(Hex("#B48C3C"), Hex("#F1D184"), 5));
            _cPrimary.fontStyle = FontStyle.Bold;
            _cPrimary.font = serif;
            _cTab = ButtonStyle(13, muted, Rounded(Hex("#24211D"), Hex("#5D5546"), 4), Rounded(Hex("#2E2A25"), Hex("#8C7D60"), 4), Rounded(Hex("#3A3226"), Hex("#E6C26E"), 4));
            _cTabOn = ButtonStyle(13, gold, Rounded(Hex("#3A3226"), Hex("#E6C26E"), 4), Rounded(Hex("#3A3226"), Hex("#E6C26E"), 4), Rounded(Hex("#3A3226"), Hex("#E6C26E"), 4));
            _cTabOn.fontStyle = FontStyle.Bold;

            _cRow = new GUIStyle { padding = new RectOffset(8, 6, 5, 5) };
            _cRowNew = RowWithBar(Hex("#8ED377"), Hex("#8ED377", 0.09f));
            _cRowChanged = RowWithBar(Hex("#E6C26E"), Hex("#E6C26E", 0.07f));
            _cRowSelected = RowWithBar(Hex("#E6C26E"), Hex("#E6C26E", 0.12f));
            _cRowPlan = new GUIStyle(_cRow);
            _cRowPlan.normal.background = Solid(Hex("#FFFFFF", light ? 0f : 0.035f));
            _cDivider = new GUIStyle { margin = new RectOffset(0, 0, 0, 0), padding = new RectOffset(0, 0, 0, 0) };
            _cDivider.normal.background = Solid(light ? Hex("#000000", 0.18f) : Hex("#8C7D60", 0.45f));

            _cardStyles.Clear();
            _frameStyles.Clear();
            _cItemName = Label(24, Hex("#F3EFE6"), FontStyle.Bold);
            _cItemName.font = serif;
            _cItemName.alignment = TextAnchor.MiddleCenter;
            _cTypeLine = Label(15, Hex("#B9B2A4"), FontStyle.Normal);
            _cTypeLine.alignment = TextAnchor.MiddleCenter;
            _cTypeLine.font = serif;
            _cCardFaint = Label(11, faint, FontStyle.Normal);
            _cCardFaint.alignment = TextAnchor.MiddleCenter;
            _cCardTag = Label(12, muted, FontStyle.Normal);
            _cCardTag.alignment = TextAnchor.MiddleCenter;
            _cSocketLine = Label(14, Hex("#8E8778"), FontStyle.Normal);
            _cSocketLine.alignment = TextAnchor.MiddleCenter;
            _cGoodCentered = new GUIStyle(_cGood) { alignment = TextAnchor.MiddleCenter };
            _cWarnCentered = new GUIStyle(_cWarn) { alignment = TextAnchor.MiddleCenter };

            // Cost chips, in the game's own green and red when they could be borrowed.
            Color enough = theme != null && theme.Enough.HasValue ? theme.Enough.Value : Hex("#7CD35F");
            Color shortOf = theme != null && theme.Short.HasValue ? theme.Short.Value : Hex("#E2553F");
            enough.a = 1f;
            shortOf.a = 1f;
            _cChipBox = new GUIStyle { padding = new RectOffset(5, 5, 5, 5), border = new RectOffset(7, 7, 7, 7) };
            _cChipBox.normal.background = Rounded(Hex("#141210"), Hex("#6A604E"), 4);
            _cChipIcon = new GUIStyle { alignment = TextAnchor.MiddleCenter, imagePosition = ImagePosition.ImageOnly };
            _cChipLetter = Label(14, muted, FontStyle.Bold);
            _cChipLetter.alignment = TextAnchor.MiddleCenter;
            _cChipEnough = Label(16, enough, FontStyle.Bold);
            _cChipEnough.wordWrap = false;
            _cChipShort = Label(16, shortOf, FontStyle.Bold);
            _cChipShort.wordWrap = false;
            _cChipName = Label(11, muted, FontStyle.Normal);

            _texTrack = Solid(light ? Hex("#000000", 0.08f) : Hex("#FFFFFF", 0.05f));
            _texThumb = Solid(light ? Hex("#7A4F0E", 0.55f) : Hex("#B89A5A", 0.65f));
        }

        private static GUIStyle Label(int size, Color color, FontStyle style)
        {
            var s = new GUIStyle(GUI.skin.label) { fontSize = size, wordWrap = true, richText = true, fontStyle = style };
            s.normal.textColor = color;
            s.padding = new RectOffset(0, 0, 1, 1);
            s.margin = new RectOffset(0, 0, 1, 1);
            return s;
        }

        private static GUIStyle ButtonStyle(int size, Color color, Texture2D normal, Texture2D hover, Texture2D active)
        {
            var s = new GUIStyle(GUI.skin.button)
            {
                fontSize = size, richText = true, wordWrap = false, alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 4, 4), margin = new RectOffset(0, 0, 0, 0), border = new RectOffset(6, 6, 6, 6),
                imagePosition = ImagePosition.ImageLeft
            };
            s.normal.background = normal;
            s.hover.background = hover;
            s.active.background = active;
            s.focused.background = normal;
            s.onNormal.background = active;
            s.onHover.background = active;
            s.normal.textColor = s.focused.textColor = color;
            s.hover.textColor = s.active.textColor = color;
            return s;
        }

        private static GUIStyle RowWithBar(Color bar, Color tint)
        {
            var s = new GUIStyle { padding = new RectOffset(10, 6, 5, 5), border = new RectOffset(4, 1, 1, 1) };
            var t = new Texture2D(8, 4, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 4; y++)
                for (int x = 0; x < 8; x++)
                    t.SetPixel(x, y, x < 3 ? bar : tint);
            t.Apply();
            s.normal.background = t;
            return s;
        }

        // A small rounded rectangle with a 1-pixel frame, stretched by its borders (9-slice).
        // Drawn with a signed distance to the rounded edge, so the corners are smooth.
        private static Texture2D Rounded(Color fill, Color frame, int radius)
        {
            int size = radius * 2 + 6;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            float half = size / 2f, r = radius;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - half) - (half - r);
                    float qy = Mathf.Abs(y + 0.5f - half) - (half - r);
                    float mx = Mathf.Max(qx, 0f), my = Mathf.Max(qy, 0f);
                    float sd = Mathf.Sqrt(mx * mx + my * my) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;   // < 0 inside
                    float coverage = Mathf.Clamp01(0.5f - sd);
                    float ring = Mathf.Clamp01(1f - Mathf.Abs(sd + 0.5f));
                    Color c = Color.Lerp(fill, frame, ring);
                    c.a = Mathf.Lerp(fill.a, frame.a, ring) * coverage;
                    t.SetPixel(x, y, c);
                }
            t.Apply();
            return t;
        }

        private static Font Serif()
        {
            if (_serifTried) return _serif;
            _serifTried = true;
            try
            {
                _serif = Font.CreateDynamicFontFromOSFont(new[]
                {
                    "Palatino Linotype", "Book Antiqua", "Georgia", "Cambria", "Constantia",
                    "Liberation Serif", "DejaVu Serif", "Times New Roman"
                }, 18);
            }
            catch (Exception) { _serif = null; }
            return _serif;
        }

        private static Color Hex(string hex, float alpha = 1f)
        {
            Color c;
            if (!ColorUtility.TryParseHtmlString(hex, out c)) c = Color.magenta;
            c.a = alpha;
            return c;
        }
    }
}
