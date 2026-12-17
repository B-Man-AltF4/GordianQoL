// Mass salvage at the blacksmith (Unity IMGUI window beside the game's Salvage screen).
//
// The player picks any mix of rarities (Common, Magic, Rare) and tiers (T1-T5); an item is
// taken when its rarity AND its tier are among those picked (picking only rarities means every
// tier, and only tiers means every rarity). "All junk" takes everything marked as junk. A
// confirmation window then shows how many items, their names and what they turn into. Items with
// a rune or a skill in a socket are kept unless the player unticks "Keep items with filled
// sockets": salvaging an item destroys whatever is socketed in it.
//
// The salvage itself is the game's own: the chosen items are handed to the Salvage screen,
// already selected, and its Salvage button code runs. So the materials, artifact bonuses,
// effects, sound and achievement are exactly the game's. Never touched: equipped items, the
// stash, Legendary items and loose runes (unless marked as junk), and anything the game itself
// won't salvage (materials, keys, artifacts...).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EnhancedUI;
using GordianQuest;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GordianQoL
{
    /// <summary>Which items to salvage: the rarities and tiers picked, or all junk.</summary>
    internal sealed class SalvageFilter
    {
        public const int Rarities = 3;   // Common, Magic, Rare (never Legendary)
        public const int Tiers = 5;      // T1..T5
        public readonly bool[] Rarity = new bool[Rarities];
        public readonly bool[] Tier = new bool[Tiers];
        public bool Junk;

        public bool AnyRarity => Rarity.Any(x => x);
        public bool AnyTier => Tier.Any(x => x);
        public bool Empty => !Junk && !AnyRarity && !AnyTier;

        public SalvageFilter Copy()
        {
            var c = new SalvageFilter { Junk = Junk };
            Array.Copy(Rarity, c.Rarity, Rarities);
            Array.Copy(Tier, c.Tier, Tiers);
            return c;
        }

        /// <summary>Rarity index (0-2) and tier index (0-4) are picked; an unpicked side means "any".</summary>
        public bool Takes(int rarity, int tier) =>
            (!AnyRarity || Rarity[rarity]) && (!AnyTier || (tier >= 0 && tier < Tiers && Tier[tier]));

        /// <summary>"Common T1 items", "Common and Magic items", "T2 and T3 items", "junk items".</summary>
        public string Describe()
        {
            if (Junk) return "junk items";
            var names = new List<string>();
            for (int r = 0; r < Rarities; r++) if (Rarity[r]) names.Add(((ItemRarity)r).ToString());
            var tiers = new List<string>();
            for (int t = 0; t < Tiers; t++) if (Tier[t]) tiers.Add("T" + (t + 1));
            string text = Join(names);
            if (tiers.Count > 0) text = (text.Length > 0 ? text + " " : "") + Join(tiers);
            return text + " items";
        }

        private static string Join(List<string> parts) =>
            parts.Count <= 1 ? string.Join("", parts.ToArray())
                             : string.Join(", ", parts.Take(parts.Count - 1).ToArray()) + " and " + parts[parts.Count - 1];
    }

    /// <summary>What the confirmation window shows, and exactly which items it will salvage.</summary>
    internal sealed class SalvagePlan
    {
        public SalvageFilter Filter;
        public string What;
        public readonly List<SalvageEntry> Items = new List<SalvageEntry>();
        public int Kept;

        /// <summary>The items still going (the player can click any of them to keep it).</summary>
        public IEnumerable<SalvageEntry> Going => Items.Where(e => !e.Keep);
        public int Count => Items.Count(e => !e.Keep);
        public int WithFilledSockets => Items.Count(e => !e.Keep && e.Socketed);

        /// <summary>The materials the items still going turn into, in the game's order.</summary>
        public List<KeyValuePair<ItemId, int>> Materials()
        {
            var order = new[] { ItemId.CommonParts, ItemId.MagicDust, ItemId.RareCrystals, ItemId.SoulSpark, ItemId.ChromaticShard };
            var total = new Dictionary<ItemId, int>();
            foreach (SalvageEntry e in Going)
            {
                if (e.MaterialAmount > 0)
                {
                    int n;
                    total.TryGetValue(e.Material, out n);
                    total[e.Material] = n + e.MaterialAmount;
                }
                if (e.Shards > 0)
                {
                    int n;
                    total.TryGetValue(ItemId.ChromaticShard, out n);
                    total[ItemId.ChromaticShard] = n + e.Shards;
                }
            }
            var list = new List<KeyValuePair<ItemId, int>>();
            foreach (ItemId id in order)
            {
                int n;
                if (total.TryGetValue(id, out n)) list.Add(new KeyValuePair<ItemId, int>(id, n));
            }
            foreach (KeyValuePair<ItemId, int> kv in total)
                if (Array.IndexOf(order, kv.Key) < 0) list.Add(kv);
            return list;
        }
    }

    /// <summary>One item in the confirmation: its picture, its description and what it turns into.</summary>
    internal sealed class SalvageEntry
    {
        public Guid Guid;
        public string Name, ArtId, DefaultArt, Kind;
        public ItemRarity Rarity;
        public int Tier;
        public bool Socketed;
        public bool Keep;                                          // clicked: left out of the salvage
        public ItemId Material;
        public int MaterialAmount, Shards;
        public readonly List<string> Lines = new List<string>();   // affixes, sockets, description (rich text)
    }

    internal static class MassSalvagePatch
    {
        private static SalvageView _view;
        private static VendorView _vendor;
        private static FieldInfo _data, _guidsToSell, _isSalvagingJunk;
        private static MethodInfo _refreshDecision, _refreshList;

        /// <summary>What the player has picked in the window (kept while the game runs).</summary>
        internal static readonly SalvageFilter Picked = new SalvageFilter();
        /// <summary>Items per rarity and tier (index 5 = any other tier): salvageable, and kept for filled sockets.</summary>
        internal static readonly int[,] Ready = new int[SalvageFilter.Rarities, SalvageFilter.Tiers + 1];
        internal static readonly int[,] Kept = new int[SalvageFilter.Rarities, SalvageFilter.Tiers + 1];
        internal static int JunkReady, JunkKept;
        /// <summary>The salvage waiting for the player's OK, or null.</summary>
        internal static SalvagePlan Pending;
        private static float _next;

        public static void Apply(Harmony harmony)
        {
            _data = AccessTools.Field(typeof(SalvageView), "_data");
            _guidsToSell = AccessTools.Field(typeof(SalvageView), "_guidsToSell");
            _isSalvagingJunk = AccessTools.Field(typeof(SalvageView), "_isSalvagingJunk");
            _refreshDecision = AccessTools.Method(typeof(SalvageView), "RefreshNPCDecision");
            _refreshList = AccessTools.Method(typeof(SalvageView), "RefreshScrollView");
            if (_data == null || _guidsToSell == null || _isSalvagingJunk == null || _refreshDecision == null || _refreshList == null)
                throw new MissingMemberException("SalvageView internals");
            Plugin.PatchOrThrow(harmony, typeof(SalvageView), "Init", typeof(MassSalvagePatch), postfix: nameof(InitPostfix));
        }

        private static void InitPostfix(SalvageView __instance, VendorView view)
        {
            _view = __instance;
            _vendor = view;
            Pending = null;
            _next = 0f;
        }

        /// <summary>True while the blacksmith's Salvage screen is on screen and the feature is on.</summary>
        internal static bool Showing
        {
            get
            {
                if (Features.Salvage.Off || !Plugin.MassSalvage.Value) return false;
                try
                {
                    return _view != null && _view.IsOpen && _view.isActiveAndEnabled && GameData.inventory != null;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Bottom-left corner of the blacksmith's service tabs (Chat, Buy, Salvage...) under the
        /// portrait, in screen pixels from the top-left; null when it can't be found.
        /// </summary>
        internal static Vector2? TabsBottomLeft()
        {
            try
            {
                if (_vendor == null || _vendor.serviceTabGrid == null) return null;
                ServiceTabGrid grid = _vendor.serviceTabGrid;
                float left = float.MaxValue, bottom = float.MinValue;
                if (grid.tabs != null)
                    foreach (ServiceTab tab in grid.tabs)
                    {
                        if (tab == null || !tab.gameObject.activeInHierarchy) continue;
                        var rt = tab.transform as RectTransform;
                        if (rt == null) continue;
                        Rect r = CombatOverlayPatch.ScreenRect(rt);
                        if (r.width <= 0f || r.height <= 0f) continue;
                        left = Mathf.Min(left, r.xMin);
                        bottom = Mathf.Max(bottom, r.yMax);
                    }
                if (left == float.MaxValue)
                {
                    var rt = grid.transform as RectTransform;
                    if (rt == null) return null;
                    Rect r = CombatOverlayPatch.ScreenRect(rt);
                    left = r.xMin;
                    bottom = r.yMax;
                }
                if (bottom <= 0f || bottom >= Screen.height || left < 0f || left >= Screen.width) return null;
                return new Vector2(left, bottom);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Rich-text colour for a rarity, matching the item frames (grey, green, blue, orange). The
        /// game's own text colour for Rare is yellow, which doesn't match its blue frame.
        /// </summary>
        internal static string RarityColor(ItemRarity rarity)
        {
            switch (rarity)
            {
                case ItemRarity.Common: return "<color=#C8C8C8>";
                case ItemRarity.Magic: return "<color=#7BD36B>";
                case ItemRarity.Rare: return "<color=#6FA8FF>";
                case ItemRarity.Legendary: return "<color=#E8913A>";
                default: return "<color=#FFFFFF>";
            }
        }

        /// <summary>The rarity colour as a Color, for the picture frames.</summary>
        internal static Color RarityTint(ItemRarity rarity)
        {
            Color c;
            string tag = RarityColor(rarity);
            return ColorUtility.TryParseHtmlString(tag.Substring(7, 7), out c) ? c : Color.white;
        }

        // ------------------------------------------------------------------ item pictures
        // The game's own item art (GQAssets.LoadItemArt, as its item slots use), drawn straight
        // from the game's sprite. Items without art of their own get the game's category placeholder.

        private static readonly Dictionary<string, System.Threading.Tasks.Task<Sprite>> ArtLoads =
            new Dictionary<string, System.Threading.Tasks.Task<Sprite>>();
        private static readonly Dictionary<string, Sprite> ArtLoaded = new Dictionary<string, Sprite>();

        /// <summary>The item's picture, or null while it loads (or if the game has none).</summary>
        internal static Sprite ItemArt(SalvageEntry e)
        {
            bool done;
            Sprite s = Art(e.ArtId, out done);
            if (s != null || !done || string.IsNullOrEmpty(e.DefaultArt)) return s;
            return Art(e.DefaultArt, out done);
        }

        private static Sprite Art(string id, out bool done)
        {
            done = true;
            if (string.IsNullOrEmpty(id)) return null;
            Sprite sprite;
            if (ArtLoaded.TryGetValue(id, out sprite))
            {
                if (sprite != null || ReferenceEquals(sprite, null)) return sprite;
                ArtLoaded.Remove(id);   // its asset bundle was unloaded: load it again
            }
            System.Threading.Tasks.Task<Sprite> load;
            if (!ArtLoads.TryGetValue(id, out load))
            {
                try { ArtLoads[id] = load = GQAssets.LoadItemArt(id); }
                catch (Exception) { ArtLoaded[id] = null; return null; }
            }
            if (!load.IsCompleted)
            {
                done = false;
                return null;
            }
            ArtLoads.Remove(id);
            sprite = null;
            try
            {
                if (load.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) sprite = load.Result;
            }
            catch (Exception) { }
            ArtLoaded[id] = sprite;
            return sprite;
        }

        /// <summary>Asks for fresh counts on the next frame (after the picks or the socket box change).</summary>
        internal static void Recount() => _next = 0f;

        /// <summary>Called every frame: keeps the counts current, a few times a second.</summary>
        public static void Tick()
        {
            if (!Showing)
            {
                Pending = null;
                return;
            }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.3f;

            bool keepFilled = !Plugin.MassSalvageFilledSockets.Value;
            Array.Clear(Ready, 0, Ready.Length);
            Array.Clear(Kept, 0, Kept.Length);
            JunkReady = JunkKept = 0;
            foreach (ItemEntity item in GameData.inventory)
            {
                if (!Salvageable(item)) continue;
                bool keep = keepFilled && HasFilledSocket(item);
                if (item.isJunk)
                {
                    if (keep) JunkKept++; else JunkReady++;
                }
                if (!Sortable(item)) continue;
                int t = item.tier >= 1 && item.tier <= SalvageFilter.Tiers ? item.tier - 1 : SalvageFilter.Tiers;
                if (keep) Kept[(int)item.rarity, t]++; else Ready[(int)item.rarity, t]++;
            }
        }

        /// <summary>Items the game itself would salvage (not equipped, not materials, keys, artifacts...).</summary>
        internal static bool Salvageable(ItemEntity item) => item != null && item.stackSize > 0 && item.CanSalvage();

        /// <summary>Items the rarity and tier picks can take: never Legendary items or loose runes.</summary>
        internal static bool Sortable(ItemEntity item) =>
            item.rarity != ItemRarity.Legendary && (int)item.rarity < SalvageFilter.Rarities && item.equipType != EquipmentType.Rune;

        /// <summary>Whether the item belongs to the filter, before the socket rule.</summary>
        internal static bool Matches(ItemEntity item, SalvageFilter filter)
        {
            if (filter == null || filter.Empty || !Salvageable(item)) return false;
            if (filter.Junk) return item.isJunk;   // junk goes whatever its rarity or type
            return Sortable(item) && filter.Takes((int)item.rarity, item.tier - 1);
        }

        /// <summary>A rune or a skill sits in one of the item's sockets.</summary>
        internal static bool HasFilledSocket(ItemEntity item)
        {
            if (item == null || item.sockets == null) return false;
            foreach (ItemSocketEntity s in item.sockets)
            {
                if (s == null) continue;
                if (s.insertedRune != null) return true;
                if (s.IsSkillSocket() && s.attachedSkillGuid != Guid.Empty) return true;
            }
            return false;
        }

        /// <summary>Items the filter would salvage right now, and how many it keeps for filled sockets.</summary>
        internal static int Count(SalvageFilter filter, out int kept)
        {
            kept = 0;
            if (filter.Empty) return 0;
            if (filter.Junk)
            {
                kept = JunkKept;
                return JunkReady;
            }
            int ready = 0;
            for (int r = 0; r < SalvageFilter.Rarities; r++)
                for (int t = 0; t <= SalvageFilter.Tiers; t++)
                    if (filter.Takes(r, t))
                    {
                        ready += Ready[r, t];
                        kept += Kept[r, t];
                    }
            return ready;
        }

        /// <summary>Works out what the filter would salvage and opens the confirmation for it.</summary>
        internal static void Prepare(SalvageFilter filter)
        {
            if (!Showing || filter == null || filter.Empty) return;
            bool keepFilled = !Plugin.MassSalvageFilledSockets.Value;
            var plan = new SalvagePlan { Filter = filter.Copy(), What = filter.Describe() };
            // The game's own artifact bonuses, as in its Salvage screen.
            bool hammer = GameData.GetInventoryArtifactRank(ItemId.CraftsmansHammer) > 0;
            bool tinkerer = GameData.GetInventoryArtifactRank(ItemId.TinkerersInstruments) > 0;
            bool anvil = GameData.GetInventoryArtifactRank(ItemId.AnvilOfAwakening) > 0;

            IEnumerable<ItemEntity> items = GameData.inventory
                .Where(i => Matches(i, plan.Filter))
                .OrderBy(i => (int)i.rarity).ThenBy(i => i.tier).ThenBy(i => i.GetItemName());
            foreach (ItemEntity item in items)
            {
                bool filled = HasFilledSocket(item);
                if (filled && keepFilled)
                {
                    plan.Kept++;
                    continue;
                }
                var entry = new SalvageEntry
                {
                    Guid = item.guid, Name = item.GetItemName(), ArtId = item.id.ToString(), DefaultArt = item.GetDefaultImagePath(),
                    Rarity = item.rarity, Tier = item.tier, Socketed = filled,
                    Material = VendorManager.PriceItemSalvage(item), Shards = item.GetSocketCount()
                };
                switch (entry.Material)
                {
                    case ItemId.CommonParts:
                    case ItemId.MagicDust: entry.MaterialAmount = hammer ? 2 : 1; break;
                    case ItemId.RareCrystals: entry.MaterialAmount = tinkerer ? 2 : 1; break;
                    case ItemId.SoulSpark: entry.MaterialAmount = anvil ? 2 : 1; break;
                }
                Describe(item, entry);
                plan.Items.Add(entry);
            }
            Pending = plan;
        }

        /// <summary>The item's card text for the confirmation: type line, affixes, sockets, description.</summary>
        private static void Describe(ItemEntity item, SalvageEntry e)
        {
            try
            {
                e.Kind = item.rarity + "  ·  T" + item.tier + "  ·  " + Words(item.equipType.ToString()) +
                         (item.itemLevel > 0 ? "  ·  item level " + item.itemLevel : "") + (item.isJunk ? "  ·  junk" : "");
                if (item.mods != null)
                    foreach (ItemModEntity mod in item.mods)
                    {
                        string text = EnchantPatch.AffixText(mod);
                        if (!string.IsNullOrEmpty(text)) e.Lines.Add(text);
                    }
                if (item.sockets != null)
                    foreach (ItemSocketEntity s in item.sockets)
                    {
                        if (s == null) continue;
                        if (s.insertedRune != null)
                            e.Lines.Add("<color=#E0A060>Socketed rune: " + s.insertedRune.GetItemName() + " (destroyed with the item)</color>");
                        else if (s.IsSkillSocket() && s.attachedSkillGuid != Guid.Empty)
                            e.Lines.Add("<color=#E0A060>Socketed skill (destroyed with the item)</color>");
                        else
                            e.Lines.Add("<color=#8A8A8A>Empty " + Words(s.type.ToString()).ToLowerInvariant() + " socket</color>");
                    }
                string desc = item.GetDescription();
                if (!string.IsNullOrEmpty(desc) && desc.IndexOf("Items/", StringComparison.Ordinal) < 0 && desc.IndexOf("_desc", StringComparison.Ordinal) < 0)
                    e.Lines.Add("<i>" + desc + "</i>");
            }
            catch (Exception ex)
            {
                Plugin.Log.LogDebug("Mass salvage: no description for " + e.Name + ": " + ex.Message);
            }
        }

        /// <summary>"AnySkill" → "Any Skill".</summary>
        internal static string Words(string id)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < id.Length; i++)
            {
                if (i > 0 && char.IsUpper(id[i]) && !char.IsUpper(id[i - 1])) sb.Append(' ');
                sb.Append(id[i]);
            }
            return sb.ToString();
        }

        /// <summary>A material's name as the game shows it.</summary>
        internal static string MaterialName(ItemId id)
        {
            string name = null;
            try { name = GameResources.TranslateTerm("Items/" + id); }
            catch (Exception) { }
            return string.IsNullOrEmpty(name) || name.StartsWith("Items/", StringComparison.Ordinal) ? Words(id.ToString()) : name;
        }

        /// <summary>A material's picture (the same art as the game's Salvage screen).</summary>
        internal static Sprite MaterialArt(ItemId id)
        {
            bool done;
            return Art(id.ToString(), out done);
        }

        /// <summary>Salvages exactly the items the player confirmed, through the game's own Salvage button.</summary>
        internal static void Perform(SalvagePlan plan)
        {
            Pending = null;
            if (plan == null || !Showing) return;
            SalvageView view = _view;
            bool keepFilled = !Plugin.MassSalvageFilledSockets.Value;

            // Each item must still be in the inventory and still qualify (nothing equipped or
            // socketed since the confirmation opened).
            var byGuid = new Dictionary<Guid, ItemEntity>();
            foreach (ItemEntity item in GameData.inventory)
                if (item != null) byGuid[item.guid] = item;
            var data = new SmallList<VendorProductEntity>();
            var guids = new List<Guid>();
            foreach (Guid guid in plan.Going.Select(e => e.Guid).ToList())
            {
                ItemEntity item;
                if (!byGuid.TryGetValue(guid, out item) || !Matches(item, plan.Filter)) continue;
                if (keepFilled && HasFilledSocket(item)) continue;
                data.Add(new VendorProductEntity
                {
                    productType = VendorProductType.Item,
                    itemEntity = item,
                    guid = item.guid,
                    stackSize = item.stackSize,
                    currency = ItemId.Gold,
                    state = VendorItemState.Selected
                });
                guids.Add(item.guid);
            }
            if (guids.Count == 0) return;

            try
            {
                _data.SetValue(view, data);
                _guidsToSell.SetValue(view, guids);
                _isSalvagingJunk.SetValue(view, false);
                _refreshDecision.Invoke(view, null);   // the game counts the materials
                view.ButtonEvent_Salvage();            // and salvages: items out, materials in, effects, sound
                Plugin.Log.LogInfo("Mass salvage: " + guids.Count + " " + plan.What + ".");
            }
            catch (Exception)
            {
                // Put the game's own list back as it was, then let the caller record the error.
                try { _refreshList.Invoke(view, null); }
                catch (Exception) { }
                throw;
            }
            finally
            {
                Recount();
            }
        }
    }

    internal sealed partial class ModMenu
    {
        private const int SalvageWindowId = 0x6754, SalvageConfirmId = 0x6755;
        private const float SalvageWidth = 440f, SalvageConfirmWidth = 880f, SalvageDetailWidth = 320f;
        private const float SalvageTile = 56f, SalvageTileGap = 6f;
        private static readonly string[] SalvageRarityNames = { "Common (grey)", "Magic (green)", "Rare (blue)" };

        private bool _salvageShowing;              // decided at Layout, like the other panels
        private SalvagePlan _salvagePlanShown;
        private Action _salvageAction;             // a click, run in Update outside the GUI passes
        private Rect _salvageRect, _salvageConfirmRect;
        private bool _salvageMoved;
        private Vector2 _salvageListScroll;
        private SalvageEntry _salvageFocus;        // the item last hovered (its description shows)
        private SalvageEntry _salvageFocusShown;   // the same, fixed at Layout so both passes agree
        private Vector2 _salvageDetailScroll;
        private float _salvageConfirmW = SalvageConfirmWidth;
        private static GUIStyle _salvageBadge;
        private readonly List<EventSystem> _salvagePausedEventSystems = new List<EventSystem>();

        // ------------------------------------------------------------------ input

        private void UpdateSalvagePanel()
        {
            try
            {
                Action action = _salvageAction;
                _salvageAction = null;
                if (action != null && !Features.Salvage.Off) action();

                // The game underneath ignores the mouse over the window, and entirely while the
                // confirmation is up.
                bool block = false;
                if (!_open && _salvageShowing)
                {
                    if (MassSalvagePatch.Pending != null) block = true;
                    else
                    {
                        Vector3 m = Input.mousePosition;
                        var p = new Vector2(m.x / _guiScale, (Screen.height - m.y) / _guiScale);
                        block = _salvageRect.width > 0f && _salvageRect.Contains(p);
                    }
                }
                if (block)
                {
                    for (int i = 0; i < 8; i++)
                    {
                        EventSystem current = EventSystem.current;
                        if (current == null || !current.enabled) break;
                        current.enabled = false;
                        _salvagePausedEventSystems.Add(current);
                    }
                }
                else if (_salvagePausedEventSystems.Count > 0)
                    ResumeSalvageEventSystems();
            }
            catch (Exception e)
            {
                MassSalvagePatch.Pending = null;
                ResumeSalvageEventSystems();
                Features.Salvage.Fail("mass salvaging", e);
            }
        }

        private void ResumeSalvageEventSystems()
        {
            foreach (EventSystem paused in _salvagePausedEventSystems)
            {
                try { if (paused != null) paused.enabled = true; }
                catch (Exception) { }
            }
            _salvagePausedEventSystems.Clear();
        }

        // ------------------------------------------------------------------ drawing

        private void DrawSalvagePanel(float screenW, float screenH)
        {
            if (Event.current.type == EventType.Layout)
            {
                _salvageShowing = MassSalvagePatch.Showing;
                SalvagePlan plan = _salvageShowing ? MassSalvagePatch.Pending : null;
                if (!ReferenceEquals(plan, _salvagePlanShown))
                {
                    _salvageListScroll = _salvageDetailScroll = Vector2.zero;
                    _salvageFocus = plan != null && plan.Items.Count > 0 ? plan.Items[0] : null;
                }
                _salvagePlanShown = plan;
                if (!ReferenceEquals(_salvageFocusShown, _salvageFocus)) _salvageDetailScroll = Vector2.zero;
                _salvageFocusShown = _salvageFocus;
                _salvageConfirmW = Mathf.Min(SalvageConfirmWidth, screenW - 2f * Edge);
                if (_salvageShowing) EnsureCraftStyles(EnchantPatch.Theme);
            }
            if (!_salvageShowing || _cWindow == null) return;
            try
            {
                // Until dragged: under the blacksmith's portrait and service tabs, on the left.
                if (!_salvageMoved && Event.current.type == EventType.Layout)
                {
                    Vector2? tabs = MassSalvagePatch.TabsBottomLeft();
                    _salvageRect = tabs.HasValue
                        ? new Rect(tabs.Value.x / _guiScale, tabs.Value.y / _guiScale + 10f, SalvageWidth, 0f)
                        : new Rect(Edge, 190f, SalvageWidth, 0f);
                }
                _salvageRect.width = SalvageWidth;
                _salvageRect.x = Mathf.Clamp(_salvageRect.x, 0f, Mathf.Max(0f, screenW - SalvageWidth));
                _salvageRect.y = Mathf.Clamp(_salvageRect.y, 0f, Mathf.Max(0f, screenH - 120f));
                Rect before = _salvageRect;
                _salvageRect = GUILayout.Window(SalvageWindowId, _salvageRect, DrawSalvageWindow, "", _cWindow, GUILayout.Width(SalvageWidth));
                if (_salvageRect.position != before.position) _salvageMoved = true;

                if (_salvagePlanShown != null)
                {
                    Color old = GUI.color;
                    GUI.color = new Color(0f, 0f, 0f, 0.5f);
                    GUI.DrawTexture(new Rect(0, 0, screenW, screenH), Texture2D.whiteTexture);
                    GUI.color = old;
                    _salvageConfirmRect = new Rect((screenW - _salvageConfirmW) / 2f, screenH * 0.14f, _salvageConfirmW, 0f);
                    GUILayout.Window(SalvageConfirmId, _salvageConfirmRect, DrawSalvageConfirm, "", _cWindow, GUILayout.Width(_salvageConfirmW));
                    GUI.BringWindowToFront(SalvageConfirmId);
                    GUI.FocusWindow(SalvageConfirmId);
                }
            }
            catch (Exception e) when (!(e is ExitGUIException))
            {
                Features.Salvage.Fail("drawing the mass salvage window", e);
                _salvageShowing = false;
            }
        }

        private void DrawSalvageWindow(int id)
        {
            float inner = SalvageWidth - _cWindow.padding.horizontal;
            SalvageFilter picked = MassSalvagePatch.Picked;
            bool wasEnabled = GUI.enabled;
            GUI.enabled = _salvagePlanShown == null;   // waiting for the confirmation

            GUILayout.Label("MASS SALVAGE", _cCaption);
            GUILayout.Label("Pick any rarities and tiers; an item goes when both match. You see the list and confirm first.",
                _cMuted, GUILayout.Width(inner));

            // Each toggle's number: the items it would add with the other row's picks as they are.
            GUILayout.Label("Rarity", _cHeading);
            GUILayout.BeginHorizontal();
            for (int r = 0; r < SalvageFilter.Rarities; r++)
            {
                if (r > 0) GUILayout.Space(6f);
                int n = 0;
                for (int t = 0; t <= SalvageFilter.Tiers; t++)
                    if (!picked.AnyTier || (t < SalvageFilter.Tiers && picked.Tier[t])) n += MassSalvagePatch.Ready[r, t];
                int index = r;
                PickToggle(MassSalvagePatch.RarityColor((ItemRarity)r) + SalvageRarityNames[r] + "</color>", n, picked.Rarity[r], (inner - 12f) / 3f,
                    () => { MassSalvagePatch.Picked.Rarity[index] = !MassSalvagePatch.Picked.Rarity[index]; MassSalvagePatch.Recount(); });
            }
            GUILayout.EndHorizontal();

            GUILayout.Label("Tier", _cHeading);
            GUILayout.BeginHorizontal();
            for (int t = 0; t < SalvageFilter.Tiers; t++)
            {
                if (t > 0) GUILayout.Space(4f);
                int n = 0;
                for (int r = 0; r < SalvageFilter.Rarities; r++)
                    if (!picked.AnyRarity || picked.Rarity[r]) n += MassSalvagePatch.Ready[r, t];
                int index = t;
                PickToggle("T" + (t + 1), n, picked.Tier[t], (inner - 16f) / 5f,
                    () => { MassSalvagePatch.Picked.Tier[index] = !MassSalvagePatch.Picked.Tier[index]; MassSalvagePatch.Recount(); });
            }
            GUILayout.EndHorizontal();

            // The total for the picks, and the button that opens the confirmation.
            GUILayout.Space(8f);
            int kept;
            int total = MassSalvagePatch.Count(picked, out kept);
            bool nothingPicked = !picked.AnyRarity && !picked.AnyTier;
            GUILayout.BeginHorizontal();
            bool old = GUI.enabled;
            GUI.enabled = old && !nothingPicked;
            if (GUILayout.Button("Clear", _cQuiet, GUILayout.Width(80f), GUILayout.Height(42f)))
                _salvageAction = () =>
                {
                    Array.Clear(MassSalvagePatch.Picked.Rarity, 0, SalvageFilter.Rarities);
                    Array.Clear(MassSalvagePatch.Picked.Tier, 0, SalvageFilter.Tiers);
                };
            GUILayout.Space(8f);
            GUI.enabled = old && total > 0;
            string label = nothingPicked ? "Pick a rarity and/or a tier"
                         : total == 0 ? "No items match"
                         : "Salvage " + total + " " + picked.Describe().Replace(" items", "") + " item" + (total == 1 ? "" : "s");
            if (GUILayout.Button(label, _cPrimary, GUILayout.Height(42f), GUILayout.ExpandWidth(true)) && total > 0)
            {
                SalvageFilter filter = picked.Copy();
                _salvageAction = () => MassSalvagePatch.Prepare(filter);
            }
            GUI.enabled = old;
            GUILayout.EndHorizontal();
            if (kept > 0 && !nothingPicked)
                GUILayout.Label(kept + " more matching item" + (kept == 1 ? " has" : "s have") + " a filled socket and will be kept.",
                    _cMuted, GUILayout.Width(inner));

            Divider();
            GUILayout.Label("Junk", _cHeading);
            GUI.enabled = old && MassSalvagePatch.JunkReady > 0;
            if (GUILayout.Button("Salvage all junk  (" + MassSalvagePatch.JunkReady + ")", _cButton, GUILayout.Height(36f), GUILayout.Width(inner))
                && MassSalvagePatch.JunkReady > 0)
                _salvageAction = () => MassSalvagePatch.Prepare(new SalvageFilter { Junk = true });
            GUI.enabled = old;
            if (MassSalvagePatch.JunkKept > 0)
                GUILayout.Label(MassSalvagePatch.JunkKept + " junk item" + (MassSalvagePatch.JunkKept == 1 ? " has" : "s have") +
                                " a filled socket and will be kept.", _cMuted, GUILayout.Width(inner));

            Divider();
            // Shown as "keep", the safe way round; the setting stores "include".
            bool keep = !Plugin.MassSalvageFilledSockets.Value;
            bool now = GUILayout.Toggle(keep, " Keep items with filled sockets (a rune or skill inside)", _cText);
            if (now != keep)
                _salvageAction = () => { Plugin.MassSalvageFilledSockets.Value = !now; MassSalvagePatch.Recount(); };
            GUILayout.Label(keep ? "Recommended: salvaging an item destroys whatever is socketed in it."
                                 : "Off: items with filled sockets are salvaged too, and what's socketed in them is destroyed.",
                keep ? _cMuted : _cWarn, GUILayout.Width(inner));
            GUILayout.Label("Never salvaged here: equipped items, the stash, Legendary items and loose runes (unless marked as junk).",
                _cFaint, GUILayout.Width(inner));

            GUI.enabled = wasEnabled;
            GUI.DragWindow(new Rect(0, 0, 10000f, 40f));
        }

        // A rarity or tier toggle: highlighted while picked, with the number of items it adds.
        private void PickToggle(string label, int count, bool on, float width, Action toggle)
        {
            if (GUILayout.Button(label + "\n<b>" + count + "</b>", on ? _cButtonOn : _cButton, GUILayout.Width(width), GUILayout.Height(46f)))
                _salvageAction = toggle;
        }

        // The items as pictures: frame in the rarity colour, tier in the corner, an orange mark on
        // items with something socketed. Hovering one shows its description beside the grid;
        // clicking one keeps it (leaves it out of the salvage), clicking again puts it back.
        private void DrawSalvageGrid(SalvagePlan p, Rect grid, int cols, Rect visible)
        {
            if (_salvageBadge == null)
            {
                _salvageBadge = new GUIStyle(_cFaint) { fontSize = 11, fontStyle = FontStyle.Bold, wordWrap = false, alignment = TextAnchor.LowerLeft };
                _salvageBadge.normal.textColor = Color.white;
            }
            Event ev = Event.current;
            if (ev.type == EventType.MouseDown && ev.button == 0)
            {
                int hit = SalvageTileAt(p, grid, cols, visible, ev.mousePosition);
                if (hit >= 0)
                {
                    SalvageEntry clicked = p.Items[hit];
                    _salvageAction = () => { clicked.Keep = !clicked.Keep; _salvageFocus = clicked; };
                    ev.Use();
                }
                return;
            }
            if (ev.type != EventType.Repaint) return;

            int over = SalvageTileAt(p, grid, cols, visible, ev.mousePosition);
            if (over >= 0) _salvageFocus = p.Items[over];
            Color old = GUI.color;
            for (int i = 0; i < p.Items.Count; i++)
            {
                SalvageEntry e = p.Items[i];
                Rect tile = SalvageTileRect(grid, cols, i);
                if (tile.yMax < visible.y || tile.y > visible.yMax) continue;
                bool focus = ReferenceEquals(e, _salvageFocus);
                Color tint = MassSalvagePatch.RarityTint(e.Rarity);
                float fade = e.Keep ? 0.3f : 1f;

                GUI.color = new Color(0f, 0f, 0f, focus ? 0.15f : 0.4f);
                GUI.DrawTexture(tile, Texture2D.whiteTexture);
                GUI.color = new Color(tint.r, tint.g, tint.b, 0.14f * fade);
                GUI.DrawTexture(tile, Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, fade);
                DrawSprite(MassSalvagePatch.ItemArt(e), new Rect(tile.x + 4f, tile.y + 4f, tile.width - 8f, tile.height - 8f));

                float b = focus ? 3f : 2f;
                GUI.color = e.Keep ? new Color(0.45f, 0.45f, 0.45f) : tint;
                GUI.DrawTexture(new Rect(tile.x, tile.y, tile.width, b), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(tile.x, tile.yMax - b, tile.width, b), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(tile.x, tile.y, b, tile.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(tile.xMax - b, tile.y, b, tile.height), Texture2D.whiteTexture);

                var badge = new Rect(tile.x + 4f, tile.yMax - 18f, 40f, 15f);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(new Rect(badge.x - 1f, badge.y + 1f, e.Keep ? 36f : 20f, 14f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(badge, e.Keep ? "KEEP" : "T" + e.Tier, _salvageBadge);
                if (e.Socketed)
                {
                    GUI.color = new Color(0.88f, 0.63f, 0.38f, fade);
                    GUI.DrawTexture(new Rect(tile.xMax - 13f, tile.y + 5f, 8f, 8f), Texture2D.whiteTexture);
                }
            }
            GUI.color = old;
        }

        private static Rect SalvageTileRect(Rect grid, int cols, int i) =>
            new Rect(grid.x + (i % cols) * (SalvageTile + SalvageTileGap), grid.y + (i / cols) * (SalvageTile + SalvageTileGap), SalvageTile, SalvageTile);

        // The item under the mouse, or -1 (only the part of the grid scrolled into view counts).
        private static int SalvageTileAt(SalvagePlan p, Rect grid, int cols, Rect visible, Vector2 m)
        {
            if (!grid.Contains(m) || !visible.Contains(m)) return -1;
            float step = SalvageTile + SalvageTileGap;
            int c = Mathf.FloorToInt((m.x - grid.x) / step), r = Mathf.FloorToInt((m.y - grid.y) / step);
            if (c < 0 || r < 0 || c >= cols) return -1;
            if (m.x - grid.x - c * step > SalvageTile || m.y - grid.y - r * step > SalvageTile) return -1;
            int i = r * cols + c;
            return i < p.Items.Count ? i : -1;
        }

        // Draws a game sprite (often one picture in a shared atlas) fitted into the box, keeping its shape.
        private static void DrawSprite(Sprite sprite, Rect box)
        {
            if (sprite == null) return;
            Texture tex = sprite.texture;
            if (tex == null) return;
            Rect r;
            try { r = sprite.textureRect; }
            catch (Exception) { r = sprite.rect; }   // tightly packed: fall back to its outline box
            if (r.width <= 0f || r.height <= 0f) return;
            float scale = Mathf.Min(box.width / r.width, box.height / r.height);
            float w = r.width * scale, h = r.height * scale;
            var at = new Rect(box.x + (box.width - w) / 2f, box.y + (box.height - h) / 2f, w, h);
            GUI.DrawTextureWithTexCoords(at, tex, new Rect(r.x / tex.width, r.y / tex.height, r.width / tex.width, r.height / tex.height));
        }

        private void DrawSalvageConfirm(int id)
        {
            SalvagePlan p = _salvagePlanShown;
            if (p == null) return;
            float inner = _salvageConfirmW - _cWindow.padding.horizontal;
            int n = p.Count;
            int kept = p.Items.Count - n;

            GUILayout.Label("CONFIRM SALVAGE", _cCaption);
            GUILayout.Label("Salvage " + n + " " + (n == 1 ? p.What.Replace(" items", " item") : p.What) + "?", _cTitle, GUILayout.Width(inner));

            // What you get, as the game's material pictures.
            List<KeyValuePair<ItemId, int>> gets = p.Materials();
            GUILayout.BeginHorizontal(GUILayout.Height(34f));
            GUILayout.Label(gets.Count > 0 ? "You get" : "Nothing to salvage.", gets.Count > 0 ? _cGood : _cWarn, GUILayout.ExpandWidth(false));
            foreach (KeyValuePair<ItemId, int> kv in gets)
            {
                GUILayout.Space(14f);
                Rect icon = GUILayoutUtility.GetRect(30f, 30f, GUILayout.Width(30f), GUILayout.Height(30f));
                if (Event.current.type == EventType.Repaint) DrawSprite(MassSalvagePatch.MaterialArt(kv.Key), icon);
                GUILayout.Label("+" + kv.Value + " " + MassSalvagePatch.MaterialName(kv.Key), _cGood, GUILayout.ExpandWidth(false));
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            if (p.Kept > 0)
                GUILayout.Label(p.Kept + " more with a rune or skill socketed are kept.", _cMuted, GUILayout.Width(inner));
            if (p.WithFilledSockets > 0)
                GUILayout.Label(p.WithFilledSockets + " of these have something socketed. It is destroyed with the item.", _cWarn, GUILayout.Width(inner));

            Divider();
            float detailW = Mathf.Min(SalvageDetailWidth, inner * 0.4f);
            float gridW = inner - detailW - 16f - 18f;   // gap, scrollbar
            int cols = Mathf.Max(1, Mathf.FloorToInt((gridW + SalvageTileGap) / (SalvageTile + SalvageTileGap)));
            int rows = Mathf.Max(1, (p.Items.Count + cols - 1) / cols);
            float gridH = rows * (SalvageTile + SalvageTileGap);
            float viewH = Mathf.Clamp(gridH + 4f, 3f * (SalvageTile + SalvageTileGap), 340f);

            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(gridW + 18f));
            _salvageListScroll = GUILayout.BeginScrollView(_salvageListScroll, GUILayout.Height(viewH));
            Rect grid = GUILayoutUtility.GetRect(gridW, gridH, GUILayout.Width(gridW), GUILayout.Height(gridH));
            DrawSalvageGrid(p, grid, cols, new Rect(_salvageListScroll.x, _salvageListScroll.y, gridW + 18f, viewH));
            GUILayout.EndScrollView();
            GUILayout.Label("Hover over an item to read it. Click one to keep it" +
                            (kept > 0 ? " (" + kept + " kept; click again to salvage it after all)." : "."),
                _cFaint, GUILayout.Width(gridW + 18f));
            GUILayout.EndVertical();
            GUILayout.Space(16f);
            DrawSalvageDetail(_salvageFocusShown, detailW, viewH + 22f);
            GUILayout.EndHorizontal();
            Divider();

            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Cancel", _cQuiet, GUILayout.Width(110f), GUILayout.Height(42f)))
                _salvageAction = () => MassSalvagePatch.Pending = null;
            GUILayout.Space(8f);
            bool old = GUI.enabled;
            GUI.enabled = n > 0;
            if (GUILayout.Button("Salvage " + n + " item" + (n == 1 ? "" : "s"), _cPrimary, GUILayout.Height(42f), GUILayout.ExpandWidth(true)) && n > 0)
            {
                SalvagePlan plan = p;
                _salvageAction = () => MassSalvagePatch.Perform(plan);
            }
            GUI.enabled = old;
            GUILayout.EndHorizontal();
        }

        // The hovered item's card: name, rarity and tier, its affixes as the game words them, its
        // sockets, and what it salvages into. Fixed height, so the window doesn't jump.
        private void DrawSalvageDetail(SalvageEntry e, float width, float height)
        {
            GUILayout.BeginVertical(GUILayout.Width(width), GUILayout.Height(height));
            if (e == null)
            {
                GUILayout.Label("Hover over an item to see its description.", _cMuted, GUILayout.Width(width));
                GUILayout.EndVertical();
                return;
            }
            _salvageDetailScroll = GUILayout.BeginScrollView(_salvageDetailScroll, GUILayout.Width(width), GUILayout.Height(height));
            float w = width - 22f;
            GUILayout.Label("<b>" + MassSalvagePatch.RarityColor(e.Rarity) + e.Name + "</color></b>", _cHeading, GUILayout.Width(w));
            GUILayout.Label(e.Kind ?? "", _cMuted, GUILayout.Width(w));
            GUILayout.Label(e.Keep ? "Kept: this one won't be salvaged. Click it again to salvage it."
                                   : "Will be salvaged. Click it to keep it.", e.Keep ? _cGood : _cFaint, GUILayout.Width(w));
            GUILayout.Space(6f);
            foreach (string line in e.Lines) GUILayout.Label(line, _cText, GUILayout.Width(w));
            var into = new List<string>();
            if (e.MaterialAmount > 0) into.Add("+" + e.MaterialAmount + " " + MassSalvagePatch.MaterialName(e.Material));
            if (e.Shards > 0) into.Add("+" + e.Shards + " " + MassSalvagePatch.MaterialName(ItemId.ChromaticShard));
            if (into.Count > 0)
            {
                GUILayout.Space(6f);
                GUILayout.Label("Salvages into " + string.Join(", ", into.ToArray()), _cFaint, GUILayout.Width(w));
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
        }
    }
}
