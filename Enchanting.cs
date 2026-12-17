// GordianQoL - Enchantress modes and socket crafting (1.5.0).
//
//   Vanilla          the game's own Enchantress, untouched.
//   Pick 1 of 3      Enchant shows 3 random affixes (rolled the way the game rolls them) and
//                    you choose one. Rerolling the 3 costs resources and never repeats an
//                    affix until the item's whole list has been shown. Refine Legendary only
//                    raises values: each one keeps the better of its old and new roll.
//   Crafter          choose any affix from the item's list (up to 2 prefixes + 2 suffixes); it
//                    starts at the base value for the item's tier. Forge any value up to the
//                    best roll for the tier, remove single affixes, and choose the augment
//                    (cheap with a downside you pick, expensive with none). Costs are the
//                    game's prices x 2 (up to x 4).
//   Socket crafter   choose which socket a recolour hits, and add sockets (up to 3).
//
// Nothing is spent until Confirm. Every choice goes into a plan; the Preview card shows the
// item as it will be with the whole plan, plus the total price. The plan is worked out on a
// copy of the item, and Confirm applies the same steps to the real item and pays once.
//
// The item's tier never changes. Everything this makes is something the game itself can
// make (real affixes, values inside the game's ranges, at most 6 lines, at most 3 sockets),
// so the items keep working if the mod is removed.
//
// The panels are drawn by ModMenu from plain data (EnchantPanel). Only this class touches game
// objects, so a game version without something it needs switches just this feature off.

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using GordianQuest;
using GordianQuest.Crafting;

namespace GordianQoL
{
    internal enum EnchantMode { Vanilla, PickOneOfThree, Crafter }

    internal enum LineState { Normal, New, Changed, Removed, Selected, Available, Unavailable }

    /// <summary>What the crafting panels show. Plain text, pictures and actions; no game objects.</summary>
    internal sealed class EnchantPanel
    {
        public string Title, Subtitle, ModeName;

        // Tooltip look: the game's frame and name colour for the item's rarity (after the plan),
        // its tier shield and the "Rare Ring (Two-handed)" line, and the sockets summary.
        public ItemRarity Rarity;
        public string RarityHex = "#C8C8C8";
        public string TypeLine;
        public Texture2D TierIcon;
        public string SocketSummary;

        // Preview card: the item as it will be.
        public string LinesHeader, LinesNote;
        public readonly List<PanelLine> Lines = new List<PanelLine>();
        public readonly List<PanelLine> Plan = new List<PanelLine>();
        public string PlanEmpty;
        public string Total, Have;
        public readonly List<CostChip> TotalCost = new List<CostChip>();
        public bool CanAfford = true;
        public EnchantAction Confirm, Clear;
        public string Note;
        public bool NoteIsWarning;

        // Options window: what can be added, in tabs.
        public readonly List<OptionTab> Tabs = new List<OptionTab>();
        public string Help;
    }

    internal sealed class OptionTab
    {
        public string Title, Header, Hint;
        public readonly List<OptionGroup> Groups = new List<OptionGroup>();
        public EnchantAction Footer;
        public string FooterNote;
    }

    internal sealed class OptionGroup
    {
        public string Title, Hint;
        public readonly List<PanelLine> Rows = new List<PanelLine>();
    }

    /// <summary>One part of a price: the item's picture, what it takes and what you have.</summary>
    internal sealed class CostChip
    {
        public Texture2D Icon;
        public string Name;
        public int Need, Have;
    }

    internal sealed class PanelLine
    {
        public string Key;                    // stays the same between rebuilds (for the selected line)
        public List<CostChip> Cost;           // shown as small item pictures with amounts
        public string Text, Detail, Tag;
        public LineState State;
        public Texture2D Icon;
        public readonly List<EnchantAction> Buttons = new List<EnchantAction>();
    }

    internal sealed class EnchantAction
    {
        public string Label;
        public bool Enabled = true;
        public bool On;              // shown pressed (the current choice)
        public bool Quiet;           // a small text-like button (×, Keep, Reset)
        public Texture2D Icon;
        public Action Run;
    }

    /// <summary>Art borrowed from the game's own crafting screen, if found.</summary>
    internal sealed class PanelTheme
    {
        public Texture2D Panel;
        public RectOffset PanelBorder;
        public Font Font;
        public bool Light;   // the borrowed background is light, so text must be dark
        public Color? Enough, Short;   // the game's green and red for "have / need"
        // The item tooltip's frame for each rarity, and its tier shields (1-5).
        public readonly Dictionary<ItemRarity, Texture2D> Frames = new Dictionary<ItemRarity, Texture2D>();
        public readonly Dictionary<ItemRarity, RectOffset> FrameBorders = new Dictionary<ItemRarity, RectOffset>();
        public readonly Texture2D[] Tiers = new Texture2D[6];
        public readonly Dictionary<string, Texture2D> Icons = new Dictionary<string, Texture2D>();
    }

    internal static class EnchantPatch
    {
        private const int MaxPerSide = 2;      // Crafter: prefixes and suffixes each
        private const int MaxModLines = 6;     // the game's own limit (CraftFactory.AddAffix)
        private const int MaxSockets = 3;      // the item card shows 3
        private const int Choices = 3;
        private const int MaxPlanSteps = 60;
        private const string BrightRed = "#E8874A";   // the game's #963200 is unreadable on a dark panel

        private static bool LightPanel { get { PanelTheme t = Theme; return t != null && t.Panel != null && t.Light; } }
        private static string Accent => LightPanel ? "#8A5A00" : "#F2D57A";
        private static string Red => LightPanel ? "#963200" : BrightRed;

        private static CraftView _view;
        private static FieldInfo _itemField, _serviceField, _craftField, _selectorField;
        private static MethodInfo _updateItem, _refreshSubView;

        private static EnchantPanel _panel;
        private static Guid _panelItem;
        private static VendorServiceId _panelService;
        private static float _rebuildAt;
        private static string _note;
        private static bool _noteWarn;

        public static void Apply(Harmony harmony)
        {
            _itemField = AccessTools.Field(typeof(CraftView), "_itemToCraft");
            _serviceField = AccessTools.Field(typeof(CraftView), "_service");
            _craftField = AccessTools.Field(typeof(CraftView), "_selectedCraft");
            _selectorField = AccessTools.Field(typeof(CraftView), "_inventorySelector");
            _updateItem = AccessTools.Method(typeof(CraftView), "UpdateItem");
            _refreshSubView = AccessTools.Method(typeof(CraftView), "RefreshSubView");
            if (_itemField == null || _serviceField == null || _craftField == null || _selectorField == null ||
                _updateItem == null || _refreshSubView == null)
                throw new MissingMemberException("CraftView internals");
            Plugin.PatchOrThrow(harmony, typeof(CraftView), "Init", typeof(EnchantPatch), postfix: nameof(InitPostfix));
            Plugin.PatchOrThrow(harmony, typeof(CraftView), "ButtonEvent_Enchant", typeof(EnchantPatch), prefix: nameof(EnchantPrefix));
        }

        internal static EnchantMode Mode
        {
            get
            {
                if (Features.Enchanting.Off) return EnchantMode.Vanilla;
                EnchantMode m = Plugin.EnchantingMode.Value;
                return m == EnchantMode.PickOneOfThree || m == EnchantMode.Crafter ? m : EnchantMode.Vanilla;
            }
        }

        private static bool SocketsOn => !Features.Enchanting.Off && Plugin.SocketCrafterChoose.Value;
        private static int SocketMultiplier => Mathf.Clamp(Plugin.SocketCost.Value, 1, 4);
        private static int RerollMultiplier => Mathf.Clamp(Plugin.EnchantRerollCost.Value, 1, 4);
        private static int CrafterMultiplier => Mathf.Clamp(Plugin.CrafterCost.Value, 2, 4);

        /// <summary>The panels to draw this frame, or null when there are none.</summary>
        internal static EnchantPanel Panel => _panel;

        private static void InitPostfix(CraftView __instance)
        {
            _view = __instance;
            _note = null;
            _panel = null;
            _cart = null;
        }

        // ================================================================== the plan

        // One planned change. Apply works on the copy (to preview) and on the real item (on
        // Confirm); real = false must not touch anything outside the item. Changes find what
        // they change by id, not by position, so any one of them can be taken back.
        private abstract class Op
        {
            public string Text;
            public Dictionary<ItemId, int> Cost;
            public virtual bool First => false;   // applied before the rest (socket recolours)
            public abstract void Apply(ItemEntity item, bool real);
        }

        private sealed class Cart
        {
            public Guid Item;
            public VendorServiceId Service;
            public EnchantMode Mode;
            public string Print;
            public readonly List<Op> Ops = new List<Op>();
        }

        private static Cart _cart;

        private static Cart CartFor(ItemEntity item, VendorServiceId service)
        {
            string print = Fingerprint(item);
            EnchantMode mode = Mode;
            if (_cart != null && _cart.Mode != mode && _cart.Ops.Count > 0 && _cart.Item == item.guid && _cart.Service == service)
            {
                // A plan only makes sense in the mode it was made in (prices and steps differ).
                SetNote("The Enchantress mode changed, so the plan was cleared. Nothing was spent.", true);
                ClearAugmentPicks(item.guid);
                _cart = null;
            }
            if (_cart == null || _cart.Item != item.guid || _cart.Service != service || _cart.Mode != mode)
                _cart = new Cart { Item = item.guid, Service = service, Mode = mode, Print = print };
            else if (_cart.Print != print)
            {
                // The item changed outside the plan (a game craft, a rune socketed...): start over.
                if (_cart.Ops.Count > 0) SetNote("The item changed, so the plan was cleared. Nothing was spent.", true);
                _cart.Ops.Clear();
                _cart.Print = print;
                ClearAugmentPicks(item.guid);
            }
            return _cart;
        }

        private static void Queue(Op op)
        {
            if (_cart == null) return;
            if (_cart.Ops.Count >= MaxPlanSteps)
            {
                SetNote("That's a lot of changes at once; confirm these first.", true);
                return;
            }
            _cart.Ops.Add(op);
            _note = null;
            Sound("hover");
        }

        private static void Cancel(Predicate<Op> which)
        {
            if (_cart == null) return;
            _cart.Ops.RemoveAll(which);
            _note = null;
            Sound("hover");
        }

        // Applies the plan to an item: recolours first (they refer to the item's own sockets),
        // then everything else in the order it was chosen. On the copy, a change that no longer
        // fits is dropped from the plan instead of stopping the preview.
        private static void ApplyPlan(ItemEntity item, List<Op> ops, bool real)
        {
            var dropped = new List<Op>();
            for (int pass = 0; pass < 2; pass++)
                foreach (Op op in ops)
                {
                    if (op.First != (pass == 0)) continue;
                    if (real)
                    {
                        op.Apply(item, true);
                        continue;
                    }
                    try { op.Apply(item, false); }
                    catch (Exception) { dropped.Add(op); }
                }
            if (dropped.Count > 0)
            {
                foreach (Op op in dropped) ops.Remove(op);
                SetNote(dropped.Count == 1 ? "A planned change no longer fit and was dropped." : dropped.Count + " planned changes no longer fit and were dropped.", true);
            }
        }

        private static Dictionary<ItemId, int> CartTotal(Cart cart, Predicate<Op> except = null)
        {
            var total = new Dictionary<ItemId, int>();
            if (cart == null) return total;
            foreach (Op op in cart.Ops)
            {
                if ((except != null && except(op)) || op.Cost == null) continue;
                total = Plus(total, op.Cost);
            }
            return total;
        }

        private static Dictionary<ItemId, int> Plus(Dictionary<ItemId, int> a, Dictionary<ItemId, int> b)
        {
            var sum = new Dictionary<ItemId, int>(a);
            foreach (KeyValuePair<ItemId, int> kv in b)
            {
                int v;
                sum.TryGetValue(kv.Key, out v);
                sum[kv.Key] = v + kv.Value;
            }
            return sum;
        }

        /// <summary>Can the plan so far plus this one more change be paid for?</summary>
        private static bool CanAdd(Dictionary<ItemId, int> cost, Predicate<Op> replacing = null) =>
            CanPay(Plus(CartTotal(_cart, replacing), cost));

        private static string Fingerprint(ItemEntity item)
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(item.rarity).Append('|').Append(item.isAugmented).Append('|');
            foreach (ItemModEntity m in item.mods) sb.Append(m.id).Append(':').Append(m.type).Append(':').Append(m.value).Append(',');
            sb.Append('|');
            if (item.sockets != null)
                foreach (ItemSocketEntity s in item.sockets)
                    sb.Append(s.type).Append(':').Append(s.color).Append(':').Append(s.insertedRune != null).Append(',');
            return sb.ToString();
        }

        // A copy of the item to try the plan on. origin maps each copied affix and socket back to
        // the real one, so the preview can show what is new, changed or gone.
        private static ItemEntity Copy(ItemEntity real, Dictionary<object, object> origin)
        {
            var copy = new ItemEntity
            {
                guid = real.guid, id = real.id, tier = real.tier, rarity = real.rarity,
                equipType = real.equipType, isTwoHanded = real.isTwoHanded, isAugmented = real.isAugmented,
                namePrefix = real.namePrefix, nameSuffix = real.nameSuffix, itemName = real.itemName,
                minSockets = real.minSockets, maxSockets = real.maxSockets,
                mods = new List<ItemModEntity>(), sockets = new List<ItemSocketEntity>()
            };
            foreach (ItemModEntity m in real.mods)
            {
                ItemModEntity c = NewMod(m.id, m.tier, m.type, m.value);
                c.customSkill = m.customSkill;
                copy.mods.Add(c);
                origin[c] = m;
            }
            if (real.sockets != null)
                foreach (ItemSocketEntity s in real.sockets)
                {
                    var c = new ItemSocketEntity
                    {
                        type = s.type, attachedHeroId = s.attachedHeroId,
                        attachedSkillGuid = s.attachedSkillGuid, insertedRune = s.insertedRune
                    };
                    c.SetColor(s.color);
                    copy.sockets.Add(c);
                    origin[c] = s;
                }
            return copy;
        }

        private static ItemModEntity NewMod(ItemModId id, int tier, PropertyType type, int value)
        {
            ItemModEntity mod = CraftFactory.Create(id, Math.Max(1, tier)) ?? new ItemModEntity { id = id };
            mod.id = id;
            mod.type = type;
            mod.value = value;
            return mod;
        }

        private static ItemModEntity Find(ItemEntity item, ItemModId id, PropertyType type)
        {
            foreach (ItemModEntity m in item.mods) if (m.id == id && m.type == type) return m;
            return null;
        }

        private static void ConfirmCart(ItemEntity item)
        {
            Cart cart = _cart;
            if (cart == null || cart.Ops.Count == 0 || cart.Item != item.guid) return;
            if (cart.Print != Fingerprint(item))
            {
                cart.Ops.Clear();
                SetNote("The item changed, so the plan was cleared. Nothing was spent.", true);
                return;
            }
            Dictionary<ItemId, int> total = CartTotal(cart);
            var ops = new List<Op>(cart.Ops);
            if (!Modify(item, total, () => ApplyPlan(item, ops, true))) return;

            bool augmented = false, chose = false;
            foreach (Op op in ops)
            {
                if (op is AugmentOp) augmented = true;
                if (op is ChooseOp) chose = true;
            }
            if (augmented)
            {
                try { GordianQuestAchievements.GQ_OnAugment(); }
                catch (Exception) { }
            }
            if (chose) Offers.Remove(item.guid);
            cart.Ops.Clear();
            cart.Print = Fingerprint(item);
            ClearAugmentPicks(item.guid);
            SetNote("Done. " + ops.Count + (ops.Count == 1 ? " change" : " changes") + " made for " + CostText(total) + ".", false);
        }

        // ------------------------------------------------------------------ the changes

        private sealed class AddAffixOp : Op
        {
            public ItemModId Id;
            public bool Prefix;
            public int Value;

            public override void Apply(ItemEntity item, bool real)
            {
                if (!item.CanRollAffixes() || item.mods.Count >= MaxModLines || !Pool(item, Prefix, true).ContainsKey(Id))
                    throw new InvalidOperationException(Id + " no longer fits this item");
                item.mods.Add(NewMod(Id, item.tier, PropertyType.Magic, Value));
                item.ShiftAugmentToEndOfAffixList();
                FixRarity(item);
            }
        }

        private sealed class ForgeOp : Op
        {
            public ItemModId Id;
            public PropertyType Type;
            public int Value, Dir, Steps;
            public Dictionary<ItemId, int> StepCost;
            public string Label;

            public void Step(int n)
            {
                Steps += n;
                Value += n * Dir;
                Cost = Scale(StepCost, Steps);
                Text = "Forge  " + Label + "   +" + Steps + " → " + Number(Id, Value);
            }

            public override void Apply(ItemEntity item, bool real)
            {
                ItemModEntity mod = Find(item, Id, Type);
                if (mod == null) throw new InvalidOperationException("affix gone");
                mod.value = Value;
            }
        }

        private sealed class RemoveOp : Op
        {
            public ItemModId Id;

            public override void Apply(ItemEntity item, bool real)
            {
                ItemModEntity mod = Find(item, Id, PropertyType.Magic);
                if (mod == null) throw new InvalidOperationException("affix gone");
                item.mods.Remove(mod);
                FixRarity(item);
            }
        }

        // Pick 1 of 3: the same steps as the game's enchant, with the chosen affix.
        private sealed class ChooseOp : Op
        {
            public int Choice;
            public ItemModId Id;
            public int Value;

            public override void Apply(ItemEntity item, bool real)
            {
                item.SetRarity(item.rarity == ItemRarity.Common ? ItemRarity.Magic : ItemRarity.Rare);
                item.mods.Add(NewMod(Id, item.tier, PropertyType.Magic, Value));
                item.ShiftAugmentToEndOfAffixList();
            }
        }

        // The game's Augment steps (ItemEntity.Augment) with the chosen bonus and downside. The
        // downside's size was rolled when it was chosen, so the preview is exactly the result.
        private sealed class AugmentOp : Op
        {
            public ItemModId Bonus, Down;
            public bool BonusIsPrefix;
            public int BonusValue, DownValue;

            public override void Apply(ItemEntity item, bool real)
            {
                if (!item.CanAugment()) throw new InvalidOperationException("can't augment");
                item.mods.RemoveAll(m => m.type == PropertyType.Augment);
                item.isAugmented = false;
                if (Down != ItemModId.None) item.mods.Add(NewMod(Down, item.tier, PropertyType.Augment, DownValue));
                if (BonusIsPrefix && item.rarity == ItemRarity.Magic)
                {
                    item.rarity = ItemRarity.Rare;
                    item.RollRareName();
                }
                item.mods.Add(NewMod(Bonus, item.tier, PropertyType.Augment, BonusValue));
                item.isAugmented = true;
            }
        }

        // Recolours one of the item's own sockets (by its place on the item before the plan).
        private sealed class RecolourOp : Op
        {
            public int Index;
            public SocketColor Color;
            public override bool First => true;

            public override void Apply(ItemEntity item, bool real)
            {
                if (Index >= item.sockets.Count || item.sockets[Index].type != SocketType.Rune)
                    throw new InvalidOperationException("socket moved");
                ItemSocketEntity socket = item.sockets[Index];
                if (socket.color == Color) return;
                socket.SetColor(Color);
                if (real) socket.RemoveRune();      // as the game does: the rune goes back to the inventory
                else socket.insertedRune = null;    // preview only
            }
        }

        private sealed class AddSocketOp : Op
        {
            public SocketType Type;
            public SocketColor Color;

            public override void Apply(ItemEntity item, bool real)
            {
                if (item.sockets.Count >= MaxSockets) throw new InvalidOperationException("no room for a socket");
                if (Type != SocketType.Rune && item.NumSkillSockets() >= MaxSkillSockets(item))
                    throw new InvalidOperationException("no room for a skill socket");
                var socket = new ItemSocketEntity { type = Type };
                socket.SetColor(Color);
                // The game keeps skill sockets in front of rune sockets.
                int at = Type == SocketType.Rune ? item.sockets.Count : item.NumSkillSockets();
                item.sockets.Insert(at, socket);
                if (item.maxSockets < item.sockets.Count) item.maxSockets = item.sockets.Count;
            }
        }

        // ================================================================== the Craft button

        // Runs before the game's Craft button. In the mod's modes the enchant, refine and augment
        // crafts are handled here; Disenchant and the socket rolls stay the game's.
        private static bool EnchantPrefix(CraftView __instance)
        {
            EnchantMode mode = Mode;
            if (mode == EnchantMode.Vanilla && !SocketsOn) return true;
            try
            {
                ItemEntity item;
                CraftEntity craft;
                VendorServiceId service;
                if (!ReferenceEquals(__instance, _view) || !TryContext(out item, out craft, out service) || craft == null) return true;
                if (!craft.CanUseOnItem(item)) return true;
                if (service == VendorServiceId.CraftSocket) return SocketCraftPrefix(item, craft);
                if (mode == EnchantMode.Vanilla) return true;

                if (craft.id == CraftId.EnchantCommonToMagic || craft.id == CraftId.EnchantMagicToRare)
                {
                    if (mode == EnchantMode.Crafter)
                    {
                        SetNote("Choose the affix in the Options window.", false);
                        return false;
                    }
                    Offer offer;
                    if (!Offers.TryGetValue(item.guid, out offer) || !offer.StillFits(item))
                    {
                        offer = new Offer { Craft = craft.id, Rarity = item.rarity, ModCount = item.mods.Count };
                        if (!Roll(item, offer))
                        {
                            SetNote("This item has no affixes left that it can get.", true);
                            return false;
                        }
                        Offers[item.guid] = offer;   // rolled once; closing the screen doesn't reroll
                    }
                    SetNote("Choose one of the 3 affixes in the Options window, then Confirm.", false);
                    Sound("hover");
                    return false;
                }

                if (craft.id == CraftId.Augment && mode == EnchantMode.Crafter)
                {
                    SetNote("Choose the augment in the Options window (Augment tab).", false);
                    return false;
                }

                if (craft.id == CraftId.RefineLegendary)
                {
                    if (mode == EnchantMode.Crafter)
                    {
                        SetNote("Forge values in the Preview card.", false);
                        return false;
                    }
                    RefineKeepBetter(item, craft.GetCost());
                    return false;
                }
                return true;
            }
            catch (Exception e)
            {
                Features.Enchanting.Fail("handling the Craft button", e);
                return true;   // the game's own craft runs instead
            }
        }

        // ================================================================== panel data

        /// <summary>Called once per frame from Plugin.Update: keeps the panel data current.</summary>
        internal static void Tick()
        {
            if (Mode == EnchantMode.Vanilla && !SocketsOn) { _panel = null; return; }
            try
            {
                ItemEntity item;
                CraftEntity craft;
                VendorServiceId service;
                if (!TryContext(out item, out craft, out service) || !item.IsCraftable() ||
                    (service == VendorServiceId.CraftEnchant && Mode == EnchantMode.Vanilla) ||
                    (service == VendorServiceId.CraftSocket && (!SocketsOn || item.sockets == null || item.maxSockets == 0)))
                {
                    _panel = null;
                    return;
                }
                if (_theme == null || _themeView != _view) BuildTheme();
                if (_panel != null && item.guid == _panelItem && service == _panelService && Time.unscaledTime < _rebuildAt) return;
                if (item.guid != _panelItem || service != _panelService) _note = null;
                if (item.guid != _augItem) ClearAugmentPicks(item.guid);
                _panelItem = item.guid;
                _panelService = service;
                _rebuildAt = Time.unscaledTime + 0.25f;
                _panel = Build(item, service);
            }
            catch (Exception e)
            {
                _panel = null;
                Features.Enchanting.Fail("updating the crafting panels", e);
            }
        }

        /// <summary>Runs a panel button. Called from Update, outside the GUI passes.</summary>
        internal static void Perform(EnchantAction action)
        {
            if (action == null || !action.Enabled || action.Run == null || Features.Enchanting.Off) return;
            try
            {
                action.Run();
            }
            catch (Exception e)
            {
                SetNote("That didn't work; nothing was changed or spent.", true);
                Features.Enchanting.Fail("crafting", e);
            }
            _rebuildAt = 0f;
        }

        private static bool TryContext(out ItemEntity item, out CraftEntity craft, out VendorServiceId serviceId)
        {
            item = null;
            craft = null;
            serviceId = VendorServiceId.None;
            CraftView view = _view;
            if (view == null || !view.isActiveAndEnabled || !view.IsOpen) return false;
            var service = (VendorService)_serviceField.GetValue(view);
            if (service == null || (service.id != VendorServiceId.CraftEnchant && service.id != VendorServiceId.CraftSocket)) return false;
            serviceId = service.id;
            var selector = (InventorySelectorModal)_selectorField.GetValue(view);
            if (selector != null && selector.IsOpen && selector.isActiveAndEnabled) return false;   // picking an item
            item = (ItemEntity)_itemField.GetValue(view);
            craft = (CraftEntity)_craftField.GetValue(view);
            return item != null && item.mods != null;
        }

        private static EnchantPanel Build(ItemEntity item, VendorServiceId service)
        {
            Cart cart = CartFor(item, service);
            var origin = new Dictionary<object, object>();
            ItemEntity plan = Copy(item, origin);
            ApplyPlan(plan, cart.Ops, false);

            var p = new EnchantPanel
            {
                Title = item.GetItemName(),
                Subtitle = plan.rarity + "  ·  Tier " + item.tier
            };
            p.Rarity = plan.rarity;
            p.RarityHex = RarityHex(plan.rarity);
            p.TypeLine = TypeLine(plan);
            if (_theme != null && Plugin.PanelGameArt.Value && item.tier >= 1 && item.tier <= 5) p.TierIcon = _theme.Tiers[item.tier];
            if (service != VendorServiceId.CraftSocket) p.SocketSummary = SocketSummary(plan);
            if (service == VendorServiceId.CraftSocket) BuildSockets(p, item, plan, origin);
            else if (Mode == EnchantMode.Crafter) BuildCrafter(p, item, plan, origin);
            else BuildPickOne(p, item, plan, origin);
            FillPlan(p, item, cart);
            p.Note = _note;
            p.NoteIsWarning = _noteWarn;
            return p;
        }

        private static void FillPlan(EnchantPanel p, ItemEntity item, Cart cart)
        {
            if (cart.Ops.Count == 0)
            {
                p.PlanEmpty = "Nothing planned yet. Choose changes here or in the Options window; nothing is spent until you confirm.";
                return;
            }
            foreach (Op op in cart.Ops)
            {
                Op target = op;
                var line = new PanelLine { Text = op.Text, Detail = CostText(op.Cost), Cost = Chips(op.Cost) };
                line.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => CancelWithDependents(target) });
                p.Plan.Add(line);
            }
            Dictionary<ItemId, int> total = CartTotal(cart);
            p.CanAfford = CanPay(total);
            p.Total = CostText(total);
            p.Have = HaveText(total);
            p.TotalCost.AddRange(Chips(total));
            p.Confirm = new EnchantAction { Label = "Confirm", Enabled = p.CanAfford, Run = () => ConfirmCart(item) };
            p.Clear = new EnchantAction { Label = "Clear", Quiet = true, Run = () => { if (_cart != null) _cart.Ops.Clear(); ClearAugmentPicks(item.guid); } };
        }

        // Takes a change back, with anything that depends on it (forging an affix it added).
        private static void CancelWithDependents(Op op)
        {
            var add = op as AddAffixOp;
            var choose = op as ChooseOp;
            var aug = op as AugmentOp;
            if (aug != null) ClearAugmentPicks(_augItem);
            Cancel(o => o == op ||
                        (add != null && o is ForgeOp && ((ForgeOp)o).Id == add.Id && ((ForgeOp)o).Type == PropertyType.Magic) ||
                        (choose != null && o is ForgeOp && ((ForgeOp)o).Id == choose.Id && ((ForgeOp)o).Type == PropertyType.Magic) ||
                        (aug != null && o is ForgeOp && ((ForgeOp)o).Type == PropertyType.Augment));
        }

        // ------------------------------------------------------------------ preview lines

        // The item's affixes as they will be: new and changed lines are marked, and lines the plan
        // removes are listed greyed out with a way to keep them.
        private static PanelLine AffixLine(ItemEntity plan, ItemModEntity mod, Dictionary<object, object> origin)
        {
            object o;
            var line = new PanelLine
            {
                Key = "mod:" + mod.id + ":" + mod.type,
                Text = "<color=" + BaseHex(mod) + ">" + Describe(mod) + "</color>",
                Detail = Kind(plan, mod),
                State = LineState.Normal
            };
            if (!origin.TryGetValue(mod, out o))
            {
                line.State = LineState.New;
                line.Tag = "NEW";
            }
            else
            {
                var was = (ItemModEntity)o;
                if (was.value != mod.value)
                {
                    line.State = LineState.Changed;
                    line.Tag = Number(mod.id, was.value) + " → " + Number(mod.id, mod.value);
                }
            }
            return line;
        }

        private static void AddRemovedLines(EnchantPanel p, ItemEntity item, ItemEntity plan, Dictionary<object, object> origin)
        {
            var kept = new HashSet<object>();
            foreach (ItemModEntity m in plan.mods)
            {
                object o;
                if (origin.TryGetValue(m, out o)) kept.Add(o);
            }
            foreach (ItemModEntity m in item.mods)
            {
                if (kept.Contains(m)) continue;
                var line = new PanelLine { Key = "gone:" + m.id + ":" + m.type, Text = Plain(Describe(m)), Detail = Kind(item, m), State = LineState.Removed, Tag = "REMOVED" };
                ItemModId id = m.id;
                if (m.type == PropertyType.Augment)
                    line.Buttons.Add(new EnchantAction { Label = "Keep", Quiet = true, Run = () => { ClearAugmentPicks(_augItem); Cancel(op => op is AugmentOp || (op is ForgeOp && ((ForgeOp)op).Type == PropertyType.Augment)); } });
                else
                    line.Buttons.Add(new EnchantAction { Label = "Keep", Quiet = true, Run = () => Cancel(op => op is RemoveOp && ((RemoveOp)op).Id == id) });
                p.Lines.Add(line);
            }
        }


        // ------------------------------------------------------------------ Pick 1 of 3

        private sealed class Choice
        {
            public ItemModEntity Mod;
            public bool Prefix;
        }

        private sealed class Offer
        {
            public CraftId Craft;
            public ItemRarity Rarity;
            public int ModCount;
            public readonly List<Choice> Choices = new List<Choice>();
            public readonly HashSet<ItemModId> Seen = new HashSet<ItemModId>();
            public bool StillFits(ItemEntity item) => item.rarity == Rarity && item.mods.Count == ModCount;
        }

        private static readonly Dictionary<Guid, Offer> Offers = new Dictionary<Guid, Offer>();

        private static void BuildPickOne(EnchantPanel p, ItemEntity item, ItemEntity plan, Dictionary<object, object> origin)
        {
            p.ModeName = "Pick 1 of 3";
            p.LinesHeader = "Affixes";
            ChooseOp chosen = null;
            foreach (Op op in _cart.Ops) if (op is ChooseOp) chosen = (ChooseOp)op;

            foreach (ItemModEntity m in plan.mods)
            {
                PanelLine line = AffixLine(plan, m, origin);
                if (line.State == LineState.New && chosen != null)
                {
                    ChooseOp target = chosen;
                    line.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => CancelWithDependents(target) });
                }
                p.Lines.Add(line);
            }

            var tab = new OptionTab { Title = "Choose 1 of 3" };
            p.Tabs.Add(tab);
            var group = new OptionGroup();
            tab.Groups.Add(group);

            Offer offer;
            if (Offers.TryGetValue(item.guid, out offer) && offer.StillFits(item) && offer.Choices.Count > 0)
            {
                Dictionary<ItemId, int> cost = VanillaCost(offer.Craft);
                tab.Header = "Adding one costs " + CostText(cost);
                group.Hint = chosen != null ? "Chosen. Press × on it to choose a different one." : null;
                for (int i = 0; i < offer.Choices.Count; i++)
                {
                    Choice c = offer.Choices[i];
                    int index = i;
                    bool isChosen = chosen != null && chosen.Choice == i;
                    string text = Plain(Describe(c.Mod));
                    var row = new PanelLine
                    {
                        Text = Describe(c.Mod),
                        Detail = (c.Prefix ? "Prefix" : "Suffix") + "  ·  " + Name(c.Mod) + "  ·  range " + RangeText(c.Mod.id, c.Mod.min, c.Mod.max),
                        State = isChosen ? LineState.Selected : chosen != null ? LineState.Unavailable : LineState.Available,
                        Tag = isChosen ? "CHOSEN" : null
                    };
                    if (isChosen)
                    {
                        ChooseOp target = chosen;
                        row.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => CancelWithDependents(target) });
                    }
                    else if (chosen == null)
                        row.Buttons.Add(new EnchantAction
                        {
                            Label = "Choose",
                            Enabled = CanAdd(cost),
                            Run = () => Queue(new ChooseOp { Choice = index, Id = c.Mod.id, Value = c.Mod.value, Cost = cost, Text = "Add  " + text })
                        });
                    group.Rows.Add(row);
                }
                Dictionary<ItemId, int> rerollCost = Scale(cost, RerollMultiplier);
                tab.Footer = new EnchantAction
                {
                    Label = "Reroll the 3",
                    Enabled = CanPay(rerollCost),
                    Run = () => RerollOffer(item, offer, rerollCost)
                };
                tab.FooterNote = "Paid right away: " + CostText(rerollCost) + ". Rerolls never repeat an affix until you've seen every one this item can get.";
            }
            else if (item.rarity == ItemRarity.Legendary)
                group.Hint = "Legendaries can't be enchanted. Refine Legendary (the game's Craft button) only raises values here: each affix keeps the better of its old and new roll.";
            else if (item.rarity == ItemRarity.Rare)
                group.Hint = "Rare items can't be enchanted again. Disenchant turns it back into a Common item.";
            else if (item.CanRollAffixes())
                group.Hint = "Select the Enchant craft and press Craft to roll 3 affixes to choose from.";
            else
                group.Hint = "This item can't be enchanted.";
        }

        // Rolls the choices the way the game rolls one enchant: Common -> Magic takes a suffix if
        // the item already has a prefix, otherwise a prefix; Magic -> Rare is a coin flip. Each
        // pick is weighted like the game's. Returns false when nothing is left to add.
        private static bool Roll(ItemEntity item, Offer offer)
        {
            Dictionary<ItemModId, float> pre = Pool(item, true, true), suf = Pool(item, false, true);
            bool? side = null;
            if (offer.Craft == CraftId.EnchantCommonToMagic) side = !HasPrefixLikeGame(item);

            int total = (side == null || side.Value ? pre.Count : 0) + (side == null || !side.Value ? suf.Count : 0);
            if (total == 0) return false;
            int unseen = 0;
            foreach (ItemModId id in pre.Keys) if ((side == null || side.Value) && !offer.Seen.Contains(id)) unseen++;
            foreach (ItemModId id in suf.Keys) if ((side == null || !side.Value) && !offer.Seen.Contains(id)) unseen++;
            if (unseen < Math.Min(Choices, total)) offer.Seen.Clear();   // every affix has been shown: start over

            var picked = new List<Choice>();
            var taken = new HashSet<ItemModId>();
            for (int k = 0; k < Choices; k++)
            {
                bool prefix = side ?? UnityEngine.Random.value <= 0.5f;
                ItemModId id = Pick(prefix ? pre : suf, taken, offer.Seen);
                if (id == ItemModId.None && side == null)
                {
                    prefix = !prefix;
                    id = Pick(prefix ? pre : suf, taken, offer.Seen);
                }
                if (id == ItemModId.None) break;
                taken.Add(id);
                ItemModEntity mod = CraftFactory.Create(id, Math.Max(1, item.tier));
                if (mod == null) { k--; continue; }
                mod.type = PropertyType.Magic;
                mod.RollValue();
                picked.Add(new Choice { Mod = mod, Prefix = prefix });
            }
            if (picked.Count == 0) return false;
            foreach (Choice c in picked) offer.Seen.Add(c.Mod.id);
            offer.Choices.Clear();
            offer.Choices.AddRange(picked);
            return true;
        }

        // Weighted pick among affixes not yet offered in this set, preferring ones not seen
        // since the last full cycle.
        private static ItemModId Pick(Dictionary<ItemModId, float> pool, HashSet<ItemModId> taken, HashSet<ItemModId> seen)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                float sum = 0f;
                foreach (KeyValuePair<ItemModId, float> kv in pool)
                    if (!taken.Contains(kv.Key) && (pass == 1 || !seen.Contains(kv.Key)) && kv.Value > 0f) sum += kv.Value;
                if (sum <= 0f) continue;
                float r = UnityEngine.Random.value * sum;
                ItemModId last = ItemModId.None;
                foreach (KeyValuePair<ItemModId, float> kv in pool)
                {
                    if (taken.Contains(kv.Key) || (pass == 0 && seen.Contains(kv.Key)) || kv.Value <= 0f) continue;
                    last = kv.Key;
                    r -= kv.Value;
                    if (r <= 0f) return kv.Key;
                }
                return last;
            }
            return ItemModId.None;
        }

        private static void RerollOffer(ItemEntity item, Offer offer, Dictionary<ItemId, int> cost)
        {
            if (!offer.StillFits(item) || !CanPay(cost)) return;
            var next = new Offer { Craft = offer.Craft, Rarity = offer.Rarity, ModCount = offer.ModCount };
            next.Seen.UnionWith(offer.Seen);
            if (!Roll(item, next)) return;
            GameData.RemoveItemStacks(cost);   // paid only once the new choices exist
            Offers[item.guid] = next;
            if (_cart != null) _cart.Ops.RemoveAll(o => o is ChooseOp || o is ForgeOp);
            Sound("enchant");
            SetNote("Rerolled for " + CostText(cost) + ".", false);
        }

        // Refine Legendary that never lowers a value: the item is rolled fresh as the game does,
        // and each affix keeps whichever of its old and new values is better. Runs from the
        // game's own Craft button.
        private static void RefineKeepBetter(ItemEntity item, Dictionary<ItemId, int> cost)
        {
            if (!CanPay(cost))
            {
                SetNote("Not enough resources.", true);
                return;
            }
            ItemEntity fresh = ItemFactory.Create(item.id, item.tier);
            if (fresh == null || fresh.mods == null) throw new InvalidOperationException("couldn't roll " + item.id);
            int raised = 0;
            var newValues = new int[item.mods.Count];
            for (int i = 0; i < item.mods.Count; i++)
            {
                newValues[i] = item.mods[i].value;
                if (i >= fresh.mods.Count || fresh.mods[i].id != item.mods[i].id) continue;
                ItemModEntity f = fresh.mods[i];
                int dir = Math.Sign(f.max - f.min);
                if (dir != 0 && (f.value - item.mods[i].value) * dir > 0)
                {
                    newValues[i] = f.value;
                    raised++;
                }
            }
            if (!Modify(item, cost, () =>
            {
                for (int i = 0; i < item.mods.Count; i++) item.mods[i].value = newValues[i];
            })) return;
            SetNote(raised == 0 ? "No value rolled higher this time." : raised + (raised == 1 ? " value went up." : " values went up."), raised == 0);
        }

        // ------------------------------------------------------------------ Crafter

        private static void BuildCrafter(EnchantPanel p, ItemEntity item, ItemEntity plan, Dictionary<object, object> origin)
        {
            p.ModeName = "Crafter";
            bool legendary = plan.rarity == ItemRarity.Legendary;
            bool canAffix = plan.CanRollAffixes();

            Dictionary<ItemModId, float> prefixPool = Pool(plan, prefix: true, removeOwned: false);
            int prefixes = 0, suffixes = 0;
            foreach (ItemModEntity m in plan.mods)
                if (m.type == PropertyType.Magic)
                {
                    if (IsPrefix(m.id, prefixPool)) prefixes++; else suffixes++;
                }

            Dictionary<ItemId, int> forge = Scale(legendary ? LegendaryForgeBase() : ForgeBase(), CrafterMultiplier);
            Dictionary<ItemId, int> remove = Scale(VanillaCost(CraftId.Disenchant), CrafterMultiplier);
            p.LinesHeader = "Affixes";
            p.LinesNote = "Forge +1: " + CostText(forge) + (canAffix ? "   ·   Remove: " + CostText(remove) : "");

            ItemEntity fresh = null;   // the item as the game would make it now, for built-in ranges
            for (int i = 0; i < plan.mods.Count; i++)
            {
                ItemModEntity mod = plan.mods[i];
                PanelLine line = AffixLine(plan, mod, origin);
                ItemModId id = mod.id;
                PropertyType type = mod.type;
                int min, best;
                bool forging = _cart.Ops.Exists(o => o is ForgeOp && ((ForgeOp)o).Id == id && ((ForgeOp)o).Type == type);
                if (Forgeable(plan, i, ref fresh, out min, out best))
                {
                    int dir = Math.Sign(best - min);
                    int start = mod.value;
                    if ((start - min) * dir < 0) start = min - dir;   // an odd old roll below the range jumps into it
                    int stepsToBest = Math.Max(0, (best - start) * dir);
                    line.Detail += "  ·  " + (stepsToBest == 0 ? "best roll" : "best " + Number(id, best));
                    if (stepsToBest > 0)
                    {
                        string label = Plain(Describe(mod));
                        line.Buttons.Add(new EnchantAction { Label = "+1", Enabled = CanAdd(forge), Run = () => QueueForge(id, type, start, dir, 1, forge, label) });
                        if (stepsToBest > 1)
                            line.Buttons.Add(new EnchantAction
                            {
                                Label = "Max",
                                Enabled = CanAdd(Scale(forge, stepsToBest)),
                                Run = () => QueueForge(id, type, start, dir, stepsToBest, forge, label)
                            });
                    }
                }
                if (forging && line.State != LineState.New)
                    line.Buttons.Add(new EnchantAction { Label = "Reset", Quiet = true, Run = () => Cancel(o => o is ForgeOp && ((ForgeOp)o).Id == id && ((ForgeOp)o).Type == type) });

                if (line.State == LineState.New)
                {
                    Op source = SourceOf(mod);
                    if (source != null) line.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => CancelWithDependents(source) });
                }
                else if (canAffix && type == PropertyType.Magic)
                {
                    string text = Plain(Describe(mod));
                    line.Buttons.Add(new EnchantAction
                    {
                        Label = "Remove",
                        Enabled = CanAdd(remove),
                        Run = () => Queue(new RemoveOp { Id = id, Cost = remove, Text = "Remove  " + text })
                    });
                }
                p.Lines.Add(line);
            }
            AddRemovedLines(p, item, plan, origin);

            if (canAffix)
            {
                int enchanted = prefixes + suffixes;
                Dictionary<ItemId, int> add = Scale(VanillaCost(enchanted == 0 ? CraftId.EnchantCommonToMagic : CraftId.EnchantMagicToRare), CrafterMultiplier);
                bool room = plan.mods.Count < MaxModLines;
                p.Tabs.Add(AffixTab(plan, true, prefixes, room, add, remove));
                p.Tabs.Add(AffixTab(plan, false, suffixes, room, add, remove));
            }
            if (plan.CanAugment()) p.Tabs.Add(AugmentTab(plan));

            p.Subtitle += canAffix ? "  ·  Prefixes " + prefixes + "/" + MaxPerSide + "  ·  Suffixes " + suffixes + "/" + MaxPerSide : "";
            p.Help = legendary
                ? "Legendary affixes are fixed; forge their values up to the best roll for this tier, or choose an augment."
                : "New affixes start at the base value for the item's tier; forge them up in the Preview. The tier stays the same.";
        }

        // The planned change that added this affix to the preview.
        private static Op SourceOf(ItemModEntity mod)
        {
            foreach (Op op in _cart.Ops)
            {
                var add = op as AddAffixOp;
                if (add != null && add.Id == mod.id && mod.type == PropertyType.Magic) return op;
                var choose = op as ChooseOp;
                if (choose != null && choose.Id == mod.id && mod.type == PropertyType.Magic) return op;
                if (op is AugmentOp && mod.type == PropertyType.Augment) return op;
            }
            return null;
        }

        // A tab listing every prefix (or suffix) this kind of item can have. The ones on the item or
        // in the plan are shown selected; once the slots are full the rest are greyed out.
        private static OptionTab AffixTab(ItemEntity plan, bool prefix, int used, bool room, Dictionary<ItemId, int> cost, Dictionary<ItemId, int> remove)
        {
            var tab = new OptionTab
            {
                Title = (prefix ? "Prefixes " : "Suffixes ") + used + "/" + MaxPerSide,
                Header = "Each new " + (prefix ? "prefix" : "suffix") + " costs " + CostText(cost)
            };
            bool full = used >= MaxPerSide;
            if (full) tab.Hint = "Both " + (prefix ? "prefix" : "suffix") + " slots are used. Take one back (× or Remove) to choose another.";
            else if (!room) tab.Hint = "The item has the most lines an item can have (" + MaxModLines + "). Remove one to add another.";
            var group = new OptionGroup();
            tab.Groups.Add(group);

            var selected = new List<PanelLine>();
            var open = new List<PanelLine>();
            var closed = new List<PanelLine>();
            foreach (KeyValuePair<ItemModId, float> kv in Pool(plan, prefix, false))
            {
                ItemModId id = kv.Key;
                ItemModEntity template = CraftFactory.Create(id, Math.Max(1, plan.tier));
                if (template == null) continue;
                ItemModEntity onItem = Find(plan, id, PropertyType.Magic);
                ItemModEntity builtIn = Find(plan, id, PropertyType.Innate);
                string range = template.min == template.max ? "fixed value" : "starts at " + Number(id, template.min) + ", forge up to " + Number(id, template.max);
                var row = new PanelLine { Detail = Name(template) + "  ·  " + range };
                if (onItem != null)
                {
                    row.Text = Describe(onItem);
                    row.State = LineState.Selected;
                    Op source = SourceOf(onItem);
                    if (source != null)
                    {
                        row.Tag = "SELECTED";
                        row.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => CancelWithDependents(source) });
                    }
                    else
                    {
                        row.Tag = "ON ITEM";
                        string onText = Plain(Describe(onItem));
                        row.Buttons.Add(new EnchantAction
                        {
                            Label = "Remove",
                            Enabled = CanAdd(remove),
                            Run = () => Queue(new RemoveOp { Id = id, Cost = remove, Text = "Remove  " + onText })
                        });
                    }
                    selected.Add(row);
                    continue;
                }
                row.Text = Describe(template, Number(id, template.min));
                if (builtIn != null)
                {
                    row.State = LineState.Unavailable;
                    row.Tag = "BUILT-IN";
                    closed.Add(row);
                    continue;
                }
                if (full || !room)
                {
                    row.State = LineState.Unavailable;
                    row.Text = Plain(row.Text);
                    closed.Add(row);
                    continue;
                }
                row.State = LineState.Available;
                int value = template.min;
                string text = Plain(Describe(template, Number(id, value)));
                row.Buttons.Add(new EnchantAction
                {
                    Label = "Add",
                    Enabled = CanAdd(cost),
                    Run = () => Queue(new AddAffixOp { Id = id, Prefix = prefix, Value = value, Cost = cost, Text = "Add  " + text })
                });
                open.Add(row);
            }
            Comparison<PanelLine> byName = (x, y) => string.CompareOrdinal(x.Detail, y.Detail);
            open.Sort(byName);
            closed.Sort(byName);
            group.Rows.AddRange(selected);
            group.Rows.AddRange(open);
            group.Rows.AddRange(closed);
            return tab;
        }

        // Forging the same affix again adds to its planned step instead of a new line.
        private static void QueueForge(ItemModId id, PropertyType type, int start, int dir, int steps, Dictionary<ItemId, int> stepCost, string label)
        {
            if (_cart == null) return;
            foreach (Op op in _cart.Ops)
            {
                var f = op as ForgeOp;
                if (f != null && f.Id == id && f.Type == type)
                {
                    f.Step(steps);
                    Sound("hover");
                    return;
                }
            }
            var forge = new ForgeOp { Id = id, Type = type, Value = start, Dir = dir, Steps = 0, StepCost = stepCost, Label = label };
            forge.Step(steps);
            Queue(forge);
        }

        // Common with no enchanted affixes, Magic with one, Rare with two or more: as the game has it.
        private static void FixRarity(ItemEntity item)
        {
            int magic = 0;
            foreach (ItemModEntity m in item.mods) if (m.type == PropertyType.Magic) magic++;
            ItemRarity want = magic == 0 ? ItemRarity.Common : magic == 1 ? ItemRarity.Magic : ItemRarity.Rare;
            if (item.rarity != want) item.SetRarity(want);
        }

        // Range of a value on this item: built-in affixes use the item as the game makes it at
        // this tier, the rest use the affix's own range for its tier.
        private static bool Forgeable(ItemEntity item, int index, ref ItemEntity fresh, out int min, out int best)
        {
            min = best = 0;
            ItemModEntity mod = item.mods[index];
            if (mod.type == PropertyType.Recipe || (mod.type == PropertyType.Augment && IsDownside(mod.id))) return false;
            string raw = mod.GetLocalizedDescriptionOnly();
            if (raw == null || !raw.Contains("{0}")) return false;

            ItemModEntity range = null;
            if (mod.type == PropertyType.Innate)
            {
                if (fresh == null) fresh = ItemFactory.Create(item.id, item.tier);
                if (fresh != null && fresh.mods != null)
                {
                    ItemModEntity f = Find(fresh, mod.id, PropertyType.Innate);
                    if (f != null) range = f;
                }
            }
            if (range == null) range = CraftFactory.Create(mod.id, Math.Max(1, mod.tier));
            if (range == null || range.min == range.max) return false;
            min = range.min;
            best = range.max;
            return true;
        }

        // ------------------------------------------------------------------ Crafter augment
        // The game's Augment removes the old augment, adds a random downside half the time, and
        // a random bonus (70% from the slot's augment list, 30% an extra prefix). Here the player
        // picks the bonus and the downside (cheap: the game's price) or none (the game's price x
        // Crafter multiplier x 2). As soon as both are picked, the augment is in the plan.

        private static Guid _augItem;
        private static ItemModId _augBonus = ItemModId.None;
        private static bool _augBonusIsPrefix;
        private static ItemModId _augDown = ItemModId.None;
        private static bool _augDownPicked;
        // Each downside's size is rolled once per item, so switching back and forth can't reroll it.
        private static readonly Dictionary<string, int> DownRolls = new Dictionary<string, int>();

        private static void ClearAugmentPicks(Guid item)
        {
            _augItem = item;
            _augBonus = ItemModId.None;
            _augBonusIsPrefix = false;
            _augDown = ItemModId.None;
            _augDownPicked = false;
        }

        private static bool IsDownside(ItemModId id) =>
            CraftFactory.NegativeAugmentMods != null && CraftFactory.NegativeAugmentMods.ContainsKey(id);

        private static OptionTab AugmentTab(ItemEntity plan)
        {
            Dictionary<ItemId, int> baseCost = new GordianQuest.Crafting.Augment().GetCost() ?? new Dictionary<ItemId, int>();
            Dictionary<ItemId, int> withDown = Scale(baseCost, 1);
            Dictionary<ItemId, int> noDown = Scale(baseCost, CrafterMultiplier * 2);
            var tab = new OptionTab
            {
                Title = "Augment",
                Header = "With a downside " + CostText(withDown) + "   ·   no downside " + CostText(noDown),
                Hint = "A new augment replaces the current one. Pick a bonus and a downside (or none); it goes straight into the plan."
            };

            bool bonusPicked = _augItem == plan.guid && _augBonus != ItemModId.None;
            bool downPicked = _augItem == plan.guid && _augDownPicked;

            var owned = new HashSet<ItemModId>();
            foreach (ItemModEntity m in plan.mods)
                if (m.type == PropertyType.Magic || m.type == PropertyType.Innate) owned.Add(m.id);

            // 1. Bonus: the slot's augment list first, then the item's prefixes (as the game's 30% roll).
            var bonuses = new OptionGroup { Title = "1.  Bonus", Hint = bonusPicked ? "Press × to choose a different bonus." : null };
            tab.Groups.Add(bonuses);
            var slot = new Dictionary<ItemModId, float>(CraftFactory.GetPositiveAugmentAffixes(plan) ?? new Dictionary<ItemModId, float>());
            var list = new List<KeyValuePair<ItemModId, bool>>();
            foreach (ItemModId id in slot.Keys) if (id != ItemModId.None && !owned.Contains(id)) list.Add(new KeyValuePair<ItemModId, bool>(id, false));
            foreach (ItemModId id in Pool(plan, true, true).Keys) if (!slot.ContainsKey(id)) list.Add(new KeyValuePair<ItemModId, bool>(id, true));
            var rest = new List<PanelLine>();
            foreach (KeyValuePair<ItemModId, bool> b in list)
            {
                ItemModEntity t = CraftFactory.Create(b.Key, Math.Max(1, plan.tier));
                if (t == null) continue;
                ItemModId id = b.Key;
                bool isPrefix = b.Value;
                bool picked = bonusPicked && _augBonus == id;
                string kind = isPrefix ? "Extra prefix" + (plan.rarity == ItemRarity.Magic ? " (makes the item Rare)" : "") : "Augment bonus";
                string range = t.min == t.max ? "" : "  ·  starts at " + Number(id, t.min) + ", forge up to " + Number(id, t.max);
                var row = new PanelLine
                {
                    Text = Describe(t, Number(id, t.min)),
                    Detail = kind + range,
                    State = picked ? LineState.Selected : bonusPicked ? LineState.Unavailable : LineState.Available,
                    Tag = picked ? "SELECTED" : null
                };
                if (row.State == LineState.Unavailable) row.Text = Plain(row.Text);
                if (picked)
                {
                    row.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => { _augBonus = ItemModId.None; UpdateAugment(plan, withDown, noDown); } });
                    bonuses.Rows.Add(row);
                }
                else
                {
                    if (!bonusPicked)
                        row.Buttons.Add(new EnchantAction
                        {
                            Label = "Pick",
                            Run = () => { _augItem = plan.guid; _augBonus = id; _augBonusIsPrefix = isPrefix; UpdateAugment(plan, withDown, noDown); }
                        });
                    rest.Add(row);
                }
            }
            bonuses.Rows.AddRange(rest);

            // 2. Downside, or none.
            var downs = new OptionGroup { Title = "2.  Downside", Hint = downPicked ? "Press × to choose a different downside." : null };
            tab.Groups.Add(downs);
            var downRows = new List<PanelLine>();
            PanelLine chosenDown = null;
            Action<ItemModId, PanelLine> addDown = (id, row) =>
            {
                bool picked = downPicked && _augDown == id;
                row.State = picked ? LineState.Selected : downPicked ? LineState.Unavailable : LineState.Available;
                row.Tag = picked ? "SELECTED" : null;
                if (row.State == LineState.Unavailable) row.Text = Plain(row.Text);
                if (picked)
                {
                    row.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => { _augDownPicked = false; _augDown = ItemModId.None; UpdateAugment(plan, withDown, noDown); } });
                    chosenDown = row;
                }
                else
                {
                    if (!downPicked)
                        row.Buttons.Add(new EnchantAction
                        {
                            Label = "Pick",
                            Run = () => { _augItem = plan.guid; _augDown = id; _augDownPicked = true; UpdateAugment(plan, withDown, noDown); }
                        });
                    downRows.Add(row);
                }
            };
            addDown(ItemModId.None, new PanelLine { Text = "No downside", Detail = "Costs " + CostText(noDown) });
            if (CraftFactory.NegativeAugmentMods != null)
                foreach (ItemModId nid in CraftFactory.NegativeAugmentMods.Keys)
                {
                    if (nid == ItemModId.None) continue;
                    ItemModEntity t = CraftFactory.Create(nid, Math.Max(1, plan.tier));
                    if (t == null) continue;
                    t.value = DownsideRoll(plan.guid, nid, t);
                    addDown(nid, new PanelLine { Text = Describe(t), Detail = "Costs " + CostText(withDown) + "  ·  can be " + RangeText(nid, t.min, t.max) + " at this tier" });
                }
            if (chosenDown != null) downs.Rows.Add(chosenDown);
            downs.Rows.AddRange(downRows);
            return tab;
        }

        private static int DownsideRoll(Guid item, ItemModId id, ItemModEntity template)
        {
            string key = item + ":" + id;
            int v;
            if (!DownRolls.TryGetValue(key, out v))
            {
                template.RollValue();
                v = template.value;
                DownRolls[key] = v;
            }
            return v;
        }

        // Keeps the planned augment in step with the picks: both picked = in the plan, else not.
        private static void UpdateAugment(ItemEntity plan, Dictionary<ItemId, int> withDown, Dictionary<ItemId, int> noDown)
        {
            if (_cart == null) return;
            _cart.Ops.RemoveAll(o => o is AugmentOp || (o is ForgeOp && ((ForgeOp)o).Type == PropertyType.Augment));
            if (_augBonus == ItemModId.None || !_augDownPicked) { Sound("hover"); return; }
            ItemModEntity pos = CraftFactory.Create(_augBonus, Math.Max(1, plan.tier));
            if (pos == null) return;
            pos.value = pos.min;
            ItemModEntity neg = null;
            if (_augDown != ItemModId.None)
            {
                neg = CraftFactory.Create(_augDown, Math.Max(1, plan.tier));
                if (neg == null) return;
                neg.value = DownsideRoll(plan.guid, _augDown, neg);
            }
            Dictionary<ItemId, int> cost = neg == null ? noDown : withDown;
            Queue(new AugmentOp
            {
                Bonus = _augBonus, BonusIsPrefix = _augBonusIsPrefix, BonusValue = pos.value,
                Down = _augDown, DownValue = neg != null ? neg.value : 0, Cost = cost,
                Text = "Augment  " + Plain(Describe(pos)) + (neg != null ? "   with   " + Plain(Describe(neg)) : "   (no downside)")
            });
        }

        // ------------------------------------------------------------------ socket crafter
        // "Make 1 socket Red/Green/Blue/White" recolours a random rune socket in the game. Here the
        // player picks the socket and the colour, and can add sockets one at a time, up to 3, as
        // rune sockets of a chosen colour or skill sockets of a chosen type. The game's own Roll
        // buttons keep working as before.

        private static readonly SocketColor[] Colors = { SocketColor.Red, SocketColor.Green, SocketColor.Blue, SocketColor.White };

        private static bool SocketCraftPrefix(ItemEntity item, CraftEntity craft)
        {
            if (!SocketsOn) return true;
            bool recolour = craft.id == CraftId.Roll1RedSocket || craft.id == CraftId.Roll1GreenSocket ||
                            craft.id == CraftId.Roll1BlueSocket || craft.id == CraftId.Roll1WhiteSocket;
            if (!recolour || RuneSockets(item) <= 1) return true;   // one rune socket: the game's craft is exact already
            SetNote("Choose the socket and its colour in the Preview card.", false);
            return false;
        }

        private static int RuneSockets(ItemEntity item)
        {
            int n = 0;
            foreach (ItemSocketEntity s in item.sockets) if (s != null && s.type == SocketType.Rune) n++;
            return n;
        }

        private static void BuildSockets(EnchantPanel p, ItemEntity item, ItemEntity plan, Dictionary<object, object> origin)
        {
            p.ModeName = "Socket crafter";
            int count = plan.sockets.Count;
            p.Subtitle += "  ·  Sockets " + count + "/" + MaxSockets;

            int m = SocketMultiplier;
            Dictionary<ItemId, int> colour = Scale(new GordianQuest.Crafting.Roll1RedSocket().GetCost(), m);
            Dictionary<ItemId, int> white = Scale(new GordianQuest.Crafting.Roll1WhiteSocket().GetCost(), m);
            p.LinesHeader = "Sockets";
            p.LinesNote = "Recolour: " + CostText(colour) + "   ·   White: " + CostText(white);

            for (int i = 0; i < count; i++)
            {
                ItemSocketEntity socket = plan.sockets[i];
                if (socket == null) continue;
                object o;
                bool isNew = !origin.TryGetValue(socket, out o);
                var was = o as ItemSocketEntity;
                int realIndex = was != null ? item.sockets.IndexOf(was) : -1;
                RecolourOp planned = null;
                foreach (Op op in _cart.Ops)
                    if (op is RecolourOp && ((RecolourOp)op).Index == realIndex) planned = (RecolourOp)op;

                var line = new PanelLine
                {
                    Key = "socket:" + i,
                    Text = SocketText(socket),
                    Icon = SocketIcon(socket),
                    State = isNew ? LineState.New : planned != null ? LineState.Changed : LineState.Normal,
                    Tag = isNew ? "NEW" : planned != null ? was.color + " → " + socket.color : null
                };
                if (planned != null && was.insertedRune != null) line.Detail = "Its rune goes back to your inventory.";
                else if (socket.type != SocketType.Rune) line.Detail = socket.HasAttachedSkill() ? "A skill card is attached." : "No skill card attached.";

                if (isNew)
                {
                    Op source = null;
                    // The last planned socket of this kind is the one to take back.
                    foreach (Op op in _cart.Ops)
                    {
                        var addOp = op as AddSocketOp;
                        if (addOp != null && addOp.Type == socket.type && (socket.type != SocketType.Rune || addOp.Color == socket.color)) source = op;
                    }
                    if (source != null) line.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => Cancel(x => x == source) });
                }
                else if (socket.type == SocketType.Rune && realIndex >= 0)
                {
                    // Colour swatches: the current choice pressed; once a new colour is planned the
                    // others are greyed until it's taken back.
                    foreach (SocketColor c in Colors)
                    {
                        SocketColor to = c;
                        Dictionary<ItemId, int> cost = c == SocketColor.White ? white : colour;
                        bool current = socket.color == c;
                        int index = realIndex;
                        line.Buttons.Add(new EnchantAction
                        {
                            Label = c.ToString(),
                            Icon = ColorIcon(c),
                            On = current,
                            Enabled = !current && planned == null && c != was.color && CanAdd(cost),
                            Run = () => Queue(new RecolourOp { Index = index, Color = to, Cost = cost, Text = "Make socket " + (index + 1) + " " + to })
                        });
                    }
                    if (planned != null)
                    {
                        RecolourOp target = planned;
                        line.Buttons.Add(new EnchantAction { Label = "×", Quiet = true, Run = () => Cancel(x => x == target) });
                    }
                }
                p.Lines.Add(line);
            }

            var tab = new OptionTab { Title = "Add a socket  " + count + "/" + MaxSockets };
            p.Tabs.Add(tab);
            bool full = count >= MaxSockets;
            Dictionary<ItemId, int> add = Scale(new GordianQuest.Crafting.RollSockets().GetCost(), m * (count + 1));
            tab.Header = full ? "This item has " + MaxSockets + " sockets, the most an item can show." : "Socket " + (count + 1) + " costs " + CostText(add) + "  (each one costs more than the last)";
            if (full) tab.Hint = "Take a planned socket back (×) to choose a different one.";

            var runes = new OptionGroup { Title = "Rune socket" };
            tab.Groups.Add(runes);
            foreach (SocketColor c in new[] { SocketColor.Red, SocketColor.Green, SocketColor.Blue })
            {
                SocketColor to = c;
                var row = new PanelLine
                {
                    Text = c + " rune socket",
                    Icon = ColorIcon(c),
                    State = full ? LineState.Unavailable : LineState.Available
                };
                if (!full)
                    row.Buttons.Add(new EnchantAction
                    {
                        Label = "Add",
                        Enabled = CanAdd(add),
                        Run = () => Queue(new AddSocketOp { Type = SocketType.Rune, Color = to, Cost = add, Text = "Add a " + to + " rune socket" })
                    });
                runes.Rows.Add(row);
            }

            var skills = new OptionGroup { Title = "Skill socket" };
            tab.Groups.Add(skills);
            int skill = plan.NumSkillSockets(), maxSkill = MaxSkillSockets(plan);
            Dictionary<SocketType, float> types = ItemEntity.GetSkillSocketChances(plan.equipType);
            if (types == null || types.Count == 0) skills.Hint = "This kind of item can't have skill sockets.";
            else
            {
                bool skillFull = skill >= maxSkill;
                if (skillFull && !full) skills.Hint = "This item has the most skill sockets it can have (" + maxSkill + ").";
                foreach (SocketType t in types.Keys)
                {
                    SocketType type = t;
                    var row = new PanelLine
                    {
                        Text = SocketTypeName(t) + " skill socket",
                        Icon = TypeIcon(t),
                        State = full || skillFull ? LineState.Unavailable : LineState.Available
                    };
                    if (row.State == LineState.Available)
                        row.Buttons.Add(new EnchantAction
                        {
                            Label = "Add",
                            Enabled = CanAdd(add),
                            Run = () => Queue(new AddSocketOp { Type = type, Color = SocketColor.Red, Cost = add, Text = "Add a " + SocketTypeName(type).ToLowerInvariant() + " skill socket" })
                        });
                    skills.Rows.Add(row);
                }
            }
            p.Help = "The game's own Roll buttons still work as before.";
        }

        // As the game rolls them: two-handed items and body armour can have 2 skill sockets,
        // everything else 1, and only item types that roll skill sockets at all.
        private static int MaxSkillSockets(ItemEntity item) => item.isTwoHanded || item.IsBodyArmor() ? 2 : 1;

        private static string SocketText(ItemSocketEntity socket)
        {
            if (socket.type != SocketType.Rune) return SocketTypeName(socket.type) + " skill socket";
            string rune = "empty";
            if (socket.insertedRune != null)
            {
                try { rune = socket.insertedRune.GetItemName(); }
                catch (Exception) { rune = socket.insertedRune.id.ToString(); }
            }
            return socket.color + " rune socket  ·  " + rune;
        }

        private static Texture2D SocketIcon(ItemSocketEntity socket) =>
            socket.type == SocketType.Rune ? ColorIcon(socket.color) : TypeIcon(socket.type);

        private static Texture2D ColorIcon(SocketColor c)
        {
            Texture2D t;
            return _theme != null && Plugin.PanelGameArt.Value && _theme.Icons.TryGetValue(c.ToString(), out t) ? t : null;
        }

        private static Texture2D TypeIcon(SocketType type)
        {
            Texture2D t;
            return _theme != null && Plugin.PanelGameArt.Value && _theme.Icons.TryGetValue(type.ToString(), out t) ? t : null;
        }

        private static string SocketTypeName(SocketType t)
        {
            switch (t)
            {
                case SocketType.MeleeAttackSkill: return "Melee attack";
                case SocketType.RangedAttackSkill: return "Ranged attack";
                case SocketType.DefenseSkill: return "Defense";
                case SocketType.MoveSkill: return "Move";
                case SocketType.SpellSkill: return "Spell";
                case SocketType.AnySkill: return "Any skill";
                default: return t.ToString();
            }
        }

        // ================================================================== applying a change

        // Pays and applies a change the way the game's Craft button does: the item comes off the
        // hero first and goes back on afterwards so the hero's stats are recalculated. If the
        // change fails, the item is put back as it was and nothing is paid.
        private static bool Modify(ItemEntity item, Dictionary<ItemId, int> cost, Action change)
        {
            if (!CanPay(cost))
            {
                SetNote("Not enough resources.", true);
                return false;
            }
            ItemRarity rarity = item.rarity;
            bool augmented = item.isAugmented;
            string namePrefix = item.namePrefix, nameSuffix = item.nameSuffix;
            var mods = new List<ItemModEntity>(item.mods);
            var values = new int[mods.Count];
            for (int i = 0; i < mods.Count; i++) values[i] = mods[i].value;
            var sockets = item.sockets == null ? null : new List<ItemSocketEntity>(item.sockets);
            var colors = new SocketColor[sockets == null ? 0 : sockets.Count];
            for (int i = 0; i < colors.Length; i++) colors[i] = sockets[i].color;
            int maxSockets = item.maxSockets;

            UnitEntity hero = null;
            EquipmentSlot slot = EquipmentSlot.Headgear;
            if (item.IsEquipped())
            {
                hero = GameData.GetHero(item.equippedBy);
                if (hero != null)
                {
                    slot = hero.items.GetSlotItemIsEquippedIn(item);
                    hero.items.UnequipItem(item);
                }
            }
            bool ok = false;
            try
            {
                change();
                ok = true;
            }
            finally
            {
                if (!ok)
                {
                    item.rarity = rarity;
                    item.namePrefix = namePrefix;
                    item.nameSuffix = nameSuffix;
                    item.mods.Clear();
                    item.mods.AddRange(mods);
                    for (int i = 0; i < mods.Count; i++) mods[i].value = values[i];
                    if (sockets != null)
                    {
                        item.sockets.Clear();
                        item.sockets.AddRange(sockets);
                        for (int i = 0; i < colors.Length; i++) sockets[i].SetColor(colors[i]);
                    }
                    item.maxSockets = maxSockets;
                    item.isAugmented = augmented;
                }
                if (hero != null)
                {
                    hero.items.Equip(slot, item);
                    Messenger.Broadcast("Game/TriggerStatRecalculation", GameData.GetHero(item.equippedBy));
                    Messenger.Broadcast("UI/UpdateCirclePortrait");
                }
            }
            GameData.RemoveItemStacks(cost);
            RefreshView();
            Sound("enchant");
            return true;
        }

        private static void RefreshView()
        {
            CraftView view = _view;
            if (view == null) return;
            try
            {
                _updateItem.Invoke(view, null);
                _refreshSubView.Invoke(view, null);
            }
            catch (Exception e)
            {
                Features.Enchanting.Fail("refreshing the crafting screen", e);   // cosmetic only
            }
        }

        private static void Sound(string id)
        {
            try { AudioController.Play(id); }
            catch (Exception) { }
        }

        private static void SetNote(string text, bool warn)
        {
            _note = text;
            _noteWarn = warn;
            _rebuildAt = 0f;
        }

        // ================================================================== borrowed art
        // The panels borrow the crafting screen's framed background, its socket icons and (if the
        // build still has it) its font. Nothing is copied into the mod: the pictures are read from
        // the running game. If anything is missing the panels keep their own look.

        private static PanelTheme _theme;
        private static CraftView _themeView;
        private static bool _themeLogged;

        internal static PanelTheme Theme => Plugin.PanelGameArt.Value ? _theme : null;

        private static void BuildTheme()
        {
            _themeView = _view;
            var theme = new PanelTheme();
            _theme = theme;
            try
            {
                CraftButton button = _view.confirmedCraft;
                if (button != null && button.titleText != null && button.titleText.font != null)
                    theme.Font = button.titleText.font.sourceFontFile;
                if (button != null && button.craftComponentBoxes != null && button.craftComponentBoxes.Length > 0 && button.craftComponentBoxes[0] != null)
                {
                    theme.Enough = button.craftComponentBoxes[0].greenColor;
                    theme.Short = button.craftComponentBoxes[0].redColor;
                }

                // The item tooltip (ItemPreview) has a frame per rarity and the tier shields.
                ItemPreview tooltip = null;
                foreach (ItemPreview candidate in Resources.FindObjectsOfTypeAll<ItemPreview>())
                    if (candidate != null && candidate.commonFrame != null) { tooltip = candidate; break; }
                if (tooltip != null)
                {
                    Frame(theme, ItemRarity.Common, tooltip.commonFrame);
                    Frame(theme, ItemRarity.Magic, tooltip.magicFrame);
                    Frame(theme, ItemRarity.Rare, tooltip.rareFrame);
                    Frame(theme, ItemRarity.Legendary, tooltip.legendaryFrame);
                    TierIcon tiers = tooltip.tierIcon;
                    if (tiers != null)
                    {
                        theme.Tiers[1] = Picture(tiers.t1);
                        theme.Tiers[2] = Picture(tiers.t2);
                        theme.Tiers[3] = Picture(tiers.t3);
                        theme.Tiers[4] = Picture(tiers.t4);
                        theme.Tiers[5] = Picture(tiers.t5);
                    }
                }

                CraftOutcomeView outcome = _view.craftOutcomeView;
                if (outcome != null)
                {
                    Icon(theme, "Red", outcome.redSocket);
                    Icon(theme, "Green", outcome.greenSocket);
                    Icon(theme, "Blue", outcome.blueSocket);
                    Icon(theme, "White", outcome.whiteSocket);
                    Icon(theme, SocketType.MeleeAttackSkill.ToString(), outcome.meleeAttackSkillSocket);
                    Icon(theme, SocketType.RangedAttackSkill.ToString(), outcome.rangeAttackSkillSocket);
                    Icon(theme, SocketType.DefenseSkill.ToString(), outcome.defenseSkillSocket);
                    Icon(theme, SocketType.MoveSkill.ToString(), outcome.moveSkillSocket);
                    Icon(theme, SocketType.SpellSkill.ToString(), outcome.spellSkillSocket);
                    Icon(theme, SocketType.AnySkill.ToString(), outcome.anySkillSocket);
                }

                // The background: the biggest framed (9-sliced) picture on the crafting screen.
                Image best = null;
                float bestArea = 0f;
                var seen = new List<string>();
                foreach (Image image in _view.GetComponentsInChildren<Image>(true))
                {
                    Sprite s = image.sprite;
                    if (s == null) continue;
                    Rect r = image.rectTransform.rect;
                    float area = Mathf.Abs(r.width * r.height);
                    if (seen.Count < 40)
                        seen.Add(image.gameObject.name + " = " + s.name + " " + (int)r.width + "x" + (int)r.height + " border " + s.border);
                    if (s.border == Vector4.zero || image.type != Image.Type.Sliced) continue;
                    if (button != null && (s == button.defaultSprite || s == button.hoverSprite || s == button.disabledSprite || s == button.selectedSprite)) continue;
                    if (area > bestArea) { bestArea = area; best = image; }
                }
                if (best != null)
                {
                    theme.Panel = Picture(best.sprite);
                    theme.PanelBorder = Border(best.sprite);
                    if (theme.Panel != null) theme.Light = Brightness(theme.Panel) > 0.55f;
                }

                if (!_themeLogged)
                {
                    _themeLogged = true;
                    Plugin.Log.LogInfo("Crafting panel art: tooltip frames " + theme.Frames.Count + ", tier shields " + (theme.Tiers[1] != null ? "yes" : "no") +
                                       ", background " + (best != null ? best.sprite.name : "none") +
                                       ", " + theme.Icons.Count + " socket icons, font " + (theme.Font != null ? theme.Font.name : "none (the game's font is TextMeshPro-only)") +
                                       ". Pictures on this screen: " + string.Join("; ", seen.ToArray()));
                }
            }
            catch (Exception e)
            {
                _theme = new PanelTheme();   // the panels' own look
                Plugin.Log.LogWarning("Couldn't borrow the crafting screen's art (" + Plugin.Describe(e) + "); the panels keep their own look.");
            }
        }

        private static void Frame(PanelTheme theme, ItemRarity rarity, Sprite sprite)
        {
            Texture2D t = Picture(sprite);
            if (t == null) return;
            theme.Frames[rarity] = t;
            theme.FrameBorders[rarity] = Border(sprite);
        }

        private static void Icon(PanelTheme theme, string key, Sprite sprite)
        {
            Texture2D t = Picture(sprite);
            if (t != null) theme.Icons[key] = t;
        }

        // Copies a sprite's picture into a texture the panels can draw. Game textures can't be read
        // directly, so the picture is drawn into a temporary render texture and read back.
        private static Texture2D Picture(Sprite sprite)
        {
            if (sprite == null || sprite.texture == null) return null;
            Texture source = sprite.texture;
            Rect r = sprite.textureRect;
            int w = Mathf.Max(1, Mathf.RoundToInt(r.width)), h = Mathf.Max(1, Mathf.RoundToInt(r.height));
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            RenderTexture previous = RenderTexture.active;
            try
            {
                Graphics.Blit(source, rt, new Vector2(r.width / source.width, r.height / source.height),
                    new Vector2(r.x / source.width, r.y / source.height));
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                return tex;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        // Average brightness of the middle of a picture (the frame's edges don't count).
        private static float Brightness(Texture2D tex)
        {
            Color32[] px = tex.GetPixels32();
            int w = tex.width, h = tex.height;
            double sum = 0;
            int n = 0;
            for (int y = h / 4; y < h * 3 / 4; y += Math.Max(1, h / 32))
                for (int x = w / 4; x < w * 3 / 4; x += Math.Max(1, w / 32))
                {
                    Color32 c = px[y * w + x];
                    if (c.a < 128) continue;
                    sum += (0.299 * c.r + 0.587 * c.g + 0.114 * c.b) / 255.0;
                    n++;
                }
            return n == 0 ? 0f : (float)(sum / n);
        }

        private static RectOffset Border(Sprite sprite)
        {
            if (sprite == null) return new RectOffset();
            Vector4 b = sprite.border;   // left, bottom, right, top
            return new RectOffset(Mathf.RoundToInt(b.x), Mathf.RoundToInt(b.z), Mathf.RoundToInt(b.w), Mathf.RoundToInt(b.y));
        }

        // ------------------------------------------------------------------ tooltip text
        // As the game's item tooltip (ItemPreview) writes it.

        private static string RarityHex(ItemRarity rarity)
        {
            string code = null;
            try { code = GameResources.GetRarityColorCode(rarity); }   // "<color=#8888FF>"
            catch (Exception) { }
            int at = code == null ? -1 : code.IndexOf('#');
            return at < 0 ? "#C8C8C8" : code.Substring(at, 7);
        }

        // Built-in lines grey, augment lines warm, enchanted lines plain: the tooltip's colours.
        private static string BaseHex(ItemModEntity mod)
        {
            if (LightPanel) return mod.type == PropertyType.Innate ? "#4A4038" : "#2A2119";
            switch (mod.type)
            {
                case PropertyType.Innate: return "#C8C8C8";
                case PropertyType.Augment: return "#FFE2BB";
                default: return "#F2EDE2";
            }
        }

        private static string TypeLine(ItemEntity item)
        {
            string rarity = Term("Items/" + item.rarity, item.rarity.ToString());
            string type = Term("Items/" + item.equipType, item.equipType.ToString());
            string text = rarity + " " + type;
            if (item.isTwoHanded) text += " (" + Term("Items/Two-handed", "Two-handed") + ")";
            if (item.isAugmented) text += " (" + Term("UI/Augmented", "Augmented") + ")";
            return text;
        }

        private static string SocketSummary(ItemEntity item)
        {
            int count = item.sockets == null ? 0 : item.sockets.Count;
            if (count == 0) return null;
            string text = string.Format(Term(count == 1 ? "UI/Has {0} socket" : "UI/Has {0} sockets", count == 1 ? "Has {0} socket" : "Has {0} sockets"), count);
            var runes = new List<string>();
            foreach (ItemSocketEntity s in item.sockets)
                if (s != null && s.insertedRune != null)
                {
                    try { runes.Add(s.insertedRune.GetItemName()); }
                    catch (Exception) { }
                }
            return runes.Count == 0 ? text : text + "  ·  " + string.Join(", ", runes.ToArray());
        }

        private static string Term(string term, string fallback)
        {
            string t = null;
            try { t = GameResources.TranslateTerm(term); }
            catch (Exception) { }
            return string.IsNullOrEmpty(t) ? fallback : t;
        }

        // ------------------------------------------------------------------ item pictures
        // The same item art the game's cost boxes show (GQAssets.LoadItemArt). It loads in the
        // background; until it arrives the price is shown as text.

        private static readonly Dictionary<ItemId, Texture2D> ItemIcons = new Dictionary<ItemId, Texture2D>();
        private static readonly Dictionary<ItemId, System.Threading.Tasks.Task<Sprite>> IconLoads =
            new Dictionary<ItemId, System.Threading.Tasks.Task<Sprite>>();

        private static Texture2D ItemIcon(ItemId id)
        {
            if (!Plugin.PanelGameArt.Value) return null;
            Texture2D tex;
            if (ItemIcons.TryGetValue(id, out tex)) return tex;
            System.Threading.Tasks.Task<Sprite> load;
            if (!IconLoads.TryGetValue(id, out load))
            {
                try { IconLoads[id] = GQAssets.LoadItemArt(id.ToString()); }
                catch (Exception) { ItemIcons[id] = null; }
                return null;
            }
            if (!load.IsCompleted) return null;
            IconLoads.Remove(id);
            tex = null;
            try
            {
                if (load.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && load.Result != null) tex = Picture(load.Result);
            }
            catch (Exception) { tex = null; }
            ItemIcons[id] = tex;
            return tex;
        }

        private static List<CostChip> Chips(Dictionary<ItemId, int> cost)
        {
            var chips = new List<CostChip>();
            if (cost == null) return chips;
            foreach (KeyValuePair<ItemId, int> kv in cost)
            {
                int have = 0;
                try { have = GameData.GetItemStackSize(kv.Key); }
                catch (Exception) { }
                chips.Add(new CostChip { Icon = ItemIcon(kv.Key), Name = ItemName(kv.Key), Need = kv.Value, Have = have });
            }
            return chips;
        }

        // What the player has of each part of a price, for the Preview's total.
        private static string HaveText(Dictionary<ItemId, int> cost)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<ItemId, int> kv in cost)
            {
                int have = 0;
                try { have = GameData.GetItemStackSize(kv.Key); }
                catch (Exception) { }
                string part = have + " " + ItemName(kv.Key);
                parts.Add(have < kv.Value ? "<color=#E0745A>" + part + "</color>" : part);
            }
            return parts.Count == 0 ? null : "You have " + string.Join(",  ", parts.ToArray());
        }

        private static string ItemName(ItemId id)
        {
            string name = null;
            try { name = GameResources.TranslateTerm("Items/" + id); }
            catch (Exception) { }
            return string.IsNullOrEmpty(name) || name.StartsWith("Items/", StringComparison.Ordinal) ? id.ToString() : name;
        }

        // ================================================================== pools and costs

        // The item's affix list, as the game's Enchantress uses it, minus (optionally) what the
        // item already has. Greatswords get the two-handed melee list (the game's prefix lookup
        // misses their type and hands them belt prefixes).
        private static Dictionary<ItemModId, float> Pool(ItemEntity item, bool prefix, bool removeOwned)
        {
            var source = new ItemEntity { equipType = item.equipType, isTwoHanded = item.isTwoHanded, mods = new List<ItemModEntity>() };
            if (item.equipType == EquipmentType.TwoHandedSword)
            {
                source.equipType = EquipmentType.Sword;
                source.isTwoHanded = true;
            }
            Dictionary<ItemModId, float> pool;
            try
            {
                pool = prefix ? CraftFactory.GetAddablePrefixes(source) : CraftFactory.GetAddableSuffixes(source);
            }
            catch (ArgumentNullException)
            {
                pool = null;   // a type the game has no list for
            }
            pool = pool == null ? new Dictionary<ItemModId, float>() : new Dictionary<ItemModId, float>(pool);
            pool.Remove(ItemModId.None);
            if (removeOwned)
                foreach (ItemModEntity m in item.mods)
                    if (m.type == PropertyType.Magic || m.type == PropertyType.Innate) pool.Remove(m.id);
            return pool;
        }

        private static bool IsPrefix(ItemModId id, Dictionary<ItemModId, float> prefixPool)
        {
            if (prefixPool.ContainsKey(id)) return true;
            ItemModEntity m = CraftFactory.Create(id);
            return m != null && m.affixType == PropertyAffix.Prefix && !id.ToString().StartsWith("Suffix_", StringComparison.Ordinal);
        }

        // The game's own rule for Common -> Magic (CraftFactory.Enchant).
        private static bool HasPrefixLikeGame(ItemEntity item)
        {
            foreach (ItemModEntity mod in item.mods)
            {
                ItemModEntity m = CraftFactory.Create(mod.id);
                if (m != null && m.type == PropertyType.Innate && m.affixType == PropertyAffix.Prefix) return true;
            }
            return false;
        }

        private static Dictionary<ItemId, int> VanillaCost(CraftId craft)
        {
            CraftEntity entity;
            switch (craft)
            {
                case CraftId.EnchantCommonToMagic: entity = new GordianQuest.Crafting.EnchantCommonToMagic(); break;
                case CraftId.EnchantMagicToRare: entity = new GordianQuest.Crafting.EnchantMagicToRare(); break;
                case CraftId.RefineLegendary: entity = new GordianQuest.Crafting.RefineLegendary(); break;
                case CraftId.Disenchant: entity = new GordianQuest.Crafting.Disenchant(); break;
                default: throw new ArgumentException("no price for " + craft);
            }
            return entity.GetCost() ?? new Dictionary<ItemId, int>();
        }

        // Forging has no game price to copy, so it has a base price of its own (before the
        // Crafter multiplier): small for normal items, Soul Sparks for legendaries.
        private static Dictionary<ItemId, int> ForgeBase() =>
            new Dictionary<ItemId, int> { { ItemId.Gold, 10 }, { ItemId.RareCrystals, 1 } };

        private static Dictionary<ItemId, int> LegendaryForgeBase() =>
            new Dictionary<ItemId, int> { { ItemId.Gold, 50 }, { ItemId.SoulSpark, 1 } };

        private static Dictionary<ItemId, int> Scale(Dictionary<ItemId, int> cost, int times)
        {
            var scaled = new Dictionary<ItemId, int>();
            foreach (KeyValuePair<ItemId, int> kv in cost)
                if (kv.Key != ItemId.None && kv.Value > 0) scaled[kv.Key] = kv.Value * times;
            return scaled;
        }

        private static bool CanPay(Dictionary<ItemId, int> cost)
        {
            foreach (KeyValuePair<ItemId, int> kv in cost)
                if (kv.Key == ItemId.None || GameData.GetItemStackSize(kv.Key) < kv.Value) return false;
            return true;
        }

        private static string CostText(Dictionary<ItemId, int> cost)
        {
            if (cost == null) return "free";
            var parts = new List<string>();
            foreach (KeyValuePair<ItemId, int> kv in cost)
            {
                string name = null;
                try { name = GameResources.TranslateTerm("Items/" + kv.Key); }
                catch (Exception) { }
                if (string.IsNullOrEmpty(name) || name.StartsWith("Items/", StringComparison.Ordinal)) name = kv.Key.ToString();
                parts.Add(kv.Value + " " + name);
            }
            return parts.Count == 0 ? "free" : string.Join(", ", parts.ToArray());
        }

        // ================================================================== text

        /// <summary>An affix as the item card shows it, in its colour (used by mass salvage).</summary>
        internal static string AffixText(ItemModEntity mod)
        {
            if (mod == null) return null;
            return "<color=" + BaseHex(mod) + ">" + Describe(mod) + "</color>";
        }

        private static string Describe(ItemModEntity mod)
        {
            string text = mod.GetDescription() ?? mod.id.ToString();
            return text.Replace("#963200", Red).Replace("#FFEB67", Accent);
        }

        // A not-yet-rolled affix: its text with the given number in place of the value.
        private static string Describe(ItemModEntity mod, string valueText)
        {
            string text = mod.GetLocalizedDescriptionOnly();
            if (string.IsNullOrEmpty(text)) return mod.id.ToString();
            text = text.Replace("{0}", "<color=" + Accent + ">" + valueText + "</color>");
            var sb = new System.Text.StringBuilder();
            string[] parts = text.Split('*');
            for (int i = 0; i < parts.Length; i++)
            {
                sb.Append(parts[i]);
                if (i != parts.Length - 1) sb.Append(i % 2 == 0 ? "<color=" + Red + ">" : "</color>");
            }
            return sb.ToString();
        }

        private static string Name(ItemModEntity mod)
        {
            string name = null;
            try { name = mod.Affix; }
            catch (Exception) { }
            return string.IsNullOrEmpty(name) || name.StartsWith("ItemMods/", StringComparison.Ordinal) ? mod.id.ToString() : name;
        }

        private static string Kind(ItemEntity item, ItemModEntity mod)
        {
            switch (mod.type)
            {
                case PropertyType.Innate: return "Built-in";
                case PropertyType.Augment: return IsDownside(mod.id) ? "Augment downside" : "Augment bonus";
                case PropertyType.Magic:
                    return (IsPrefix(mod.id, Pool(item, true, false)) ? "Prefix" : "Suffix") + "  ·  " + Name(mod);
                default: return mod.type.ToString();
            }
        }

        // Two of the game's affixes store tenths (SP): show them the way the item card does.
        private static string Number(ItemModId id, int v) =>
            id == ItemModId.Prefix_IncreasedMaxSP || id == ItemModId.Prefix_GainSPOnBattleStart
                ? (v / 10f).ToString("0.0") : v.ToString();

        private static string RangeText(ItemModId id, int min, int max) =>
            min == max ? Number(id, min) : Number(id, Math.Min(min, max)) + "–" + Number(id, Math.Max(min, max));

        private static string Plain(string rich)
        {
            var sb = new System.Text.StringBuilder();
            bool tag = false;
            foreach (char c in rich)
            {
                if (c == '<') tag = true;
                else if (c == '>') tag = false;
                else if (!tag) sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
