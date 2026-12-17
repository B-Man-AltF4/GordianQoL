// GordianQoL - more quality-of-life features (1.5.0):
//   skill choices, pick-an-item choices, Take All, gamble reroll cost, Fate/Supplies caps,
//   quick camp hours and stash Select All.
// Same rules as the rest of the mod: every hook checks its feature first, catches its own
// errors, and leaves the game exactly as it was when something goes wrong.

using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using GordianQuest;
using GordianQuest.Camp;

namespace GordianQoL
{
    // ================================================================ More skill choices
    // The skill draw screen offers SelectorModal._lastNumCards cards (usually 3). Both ways a
    // draw is set up pass that number in, so raise it there. Redraws reuse the same number.
    internal static class SkillChoicesPatch
    {
        private const int MaxCards = 8;   // the draw screen shows up to 8 without scrolling

        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(SelectorModal), "SetLastDrawParameters", typeof(SkillChoicesPatch),
                prefix: nameof(Prefix), args: new[] { typeof(UnitEntity), typeof(CardSchool), typeof(int), typeof(int), typeof(bool) });
            Plugin.PatchOrThrow(harmony, typeof(SelectorModal), "DisplayReplacementSkillsFromSchool", typeof(SkillChoicesPatch),
                prefix: nameof(Prefix));
        }

        private static void Prefix(ref int numCards)
        {
            if (Features.SkillChoices.Off) return;
            try
            {
                int extra = Mathf.Clamp(Plugin.ExtraSkillChoices.Value, 0, 2);
                if (extra > 0 && numCards > 0) numCards = Math.Min(MaxCards, numCards + extra);
            }
            catch (Exception e)
            {
                Features.SkillChoices.Fail("adding skill choices", e);   // numCards is unchanged
            }
        }
    }

    // ================================================================ More pick-an-item choices
    // A "pick an item" reward shows LootCache.numItemsInCache items (3 when unset). Offer more,
    // but never more than its loot table has, so the choices stay different from each other.
    internal static class PickChoicesPatch
    {
        private const int Vanilla = 3;

        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(PickRewardView), "DisplayPickableList", typeof(PickChoicesPatch),
                prefix: nameof(Prefix));
        }

        private static void Prefix(ref LootCache cache)
        {
            if (Features.PickChoices.Off) return;
            try
            {
                int want = Mathf.Clamp(Plugin.PickChoices.Value, Vanilla, 5);
                int now = cache.numItemsInCache == 0 ? Vanilla : cache.numItemsInCache;
                if (want <= now) return;
                // Tables without a drop list hand out a fixed set; the game shows exactly that.
                var droplist = RewardFactory.Create(cache.id).GetDroplist();
                if (droplist == null) return;
                int n = Math.Min(want, droplist.Count);
                if (n > now) cache.numItemsInCache = n;
            }
            catch (Exception e)
            {
                Features.PickChoices.Fail("adding choices to a pick-an-item reward", e);
            }
        }
    }

    // ================================================================ Take All always available
    // The game hides Take All while any "pick an item" reward is unopened. With this on, the
    // button is always offered, and it takes one random item from each unopened pick reward.
    internal static class TakeAllPatch
    {
        private const int Slots = 8;

        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(PickRewardView), "EvaluateCanTakeAll", typeof(TakeAllPatch),
                postfix: nameof(EvaluatePostfix));
            Plugin.PatchOrThrow(harmony, typeof(PickRewardView), "ButtonEvent_TakeAll", typeof(TakeAllPatch),
                prefix: nameof(TakeAllPrefix));
        }

        private static bool Active => !Features.TakeAll.Off && Plugin.TakeAllAlways.Value;

        private static void EvaluatePostfix(PickRewardView __instance)
        {
            if (!Active) return;
            try
            {
                if (__instance.canTakeAll) return;   // the game already offers it
                __instance.canTakeAll = true;
                __instance.takeAllButton.gameObject.SetActive(true);
            }
            catch (Exception e)
            {
                try { __instance.canTakeAll = false; }
                catch (Exception) { }
                Features.TakeAll.Fail("showing Take All", e);
            }
        }

        // Runs before the game's Take All. The game's own Take All can't handle unopened pick
        // rewards, so roll one item for each of them first and mark them taken; the game then
        // takes everything else as usual.
        private static bool TakeAllPrefix(PickRewardView __instance)
        {
            if (!Active) return true;
            try
            {
                if (__instance.inSubList) return false;   // finish choosing from the open reward first

                // Roll everything first; only then change the inventory and the cards.
                var picks = new List<KeyValuePair<VendorItem, VendorProductEntity>>();
                VendorItem[] items = __instance.localItems;
                int shown = Math.Min(Math.Min(items.Length, Slots), __instance.rewardCache.drops.Count);
                for (int i = 0; i < shown; i++)
                {
                    VendorItem item = items[i];
                    if (item == null || !item.isLootCache || item.isCollected || item.lootCacheCard == null) continue;
                    LootCache cache = item.lootCacheCard.cache;
                    List<VendorProductEntity> rolled = __instance.RollLootTable(cache.id, 1, cache.fixedRarity);
                    if (rolled == null || rolled.Count == 0 || rolled[0].itemEntity == null)
                        throw new InvalidOperationException("nothing to roll for " + cache.id);
                    if (rolled[0].itemEntity.equipType == EquipmentType.Artifact) rolled[0].itemEntity.isUnstable = true;
                    picks.Add(new KeyValuePair<VendorItem, VendorProductEntity>(item, rolled[0]));
                }
                foreach (KeyValuePair<VendorItem, VendorProductEntity> pick in picks)
                {
                    GameData.AddItem(pick.Value.itemEntity, pick.Value.stackSize, pick.Value.isJunk);
                    pick.Key.SetCollected(true);
                }
                return true;
            }
            catch (Exception e)
            {
                Features.TakeAll.Fail("taking the pick-an-item rewards", e);
                return false;   // nothing more happens; the rewards stay on screen to pick by hand
            }
        }
    }

    // ================================================================ Gamble reroll cost
    // GambleView.UpdateRedrawCost sets the reroll price to 25 x 4^(rerolls so far). Replace it
    // with a flat price. (It also stops the game's price from overflowing after ~14 rerolls.)
    internal static class GambleCostPatch
    {
        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(GambleView), "UpdateRedrawCost", typeof(GambleCostPatch),
                postfix: nameof(Postfix));
        }

        private static void Postfix(ref int ____redrawCost)
        {
            if (Features.Gamble.Off || !Plugin.GambleFlatCost.Value) return;
            try
            {
                ____redrawCost = Mathf.Clamp(Plugin.GambleRerollCost.Value, 25, 1000);
            }
            catch (Exception e)
            {
                Features.Gamble.Fail("setting the reroll price", e);   // the game's price stays
            }
        }
    }

    // ================================================================ Fate and Supplies caps
    // CampaignEntity.RefreshResourceCaps works out the caps from difficulty, heroes and
    // artifacts. Add the bonus afterwards and update the stacks' limits the same way it does.
    internal static class ResourceCapsPatch
    {
        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(CampaignEntity), "RefreshResourceCaps", typeof(ResourceCapsPatch),
                postfix: nameof(Postfix));
        }

        private static void Postfix(CampaignEntity __instance)
        {
            if (Features.Caps.Off) return;
            try
            {
                int fate = Mathf.Clamp(Plugin.ExtraFateCap.Value, 0, 10);
                int supplies = Mathf.Clamp(Plugin.ExtraSuppliesCap.Value, 0, 50);
                if (fate == 0 && supplies == 0) return;
                int supplyCap = __instance.supplyCap + supplies, fateCap = __instance.fateCap + fate;
                __instance.supplyCap = supplyCap;
                __instance.fateCap = fateCap;
                ItemEntity supplyItem = GameData.GetItem(ItemId.Supplies);
                if (supplyItem != null) supplyItem.maxStackSize = supplyCap;
                ItemEntity fateItem = GameData.GetItem(ItemId.Fate);
                if (fateItem != null) fateItem.maxStackSize = fateCap;
                Messenger.Broadcast("UI_UpdateCurrency");
            }
            catch (Exception e)
            {
                Features.Caps.Fail("raising the Fate and Supplies caps", e);
            }
        }

        // After a change in the mod menu, so the new caps apply straight away.
        internal static void RefreshNow()
        {
            if (Features.Caps.Off) return;
            try
            {
                if (GameData.session != null) GameData.session.RefreshResourceCaps();
            }
            catch (Exception e)
            {
                Features.Caps.Fail("updating the caps", e);
            }
        }
    }

    // ================================================================ Quick camp hours
    // CampSceneController starts a camp with 12 hours at a Campsite and 5 anywhere else.
    // The camp's time bar is drawn for at most 12 hours, so quick camps go up to 12.
    internal static class CampHoursPatch
    {
        private const int QuickCamp = 5, MaxHours = 12;

        public static void Apply(Harmony harmony)
        {
            Plugin.PatchOrThrow(harmony, typeof(CampView), "Init", typeof(CampHoursPatch),
                prefix: nameof(Prefix), args: new[] { typeof(int) });
        }

        private static void Prefix(ref int hoursLeft)
        {
            if (Features.CampHours.Off) return;
            try
            {
                int want = Mathf.Clamp(Plugin.QuickCampHours.Value, QuickCamp, MaxHours);
                if (hoursLeft == QuickCamp && want > QuickCamp) hoursLeft = want;
            }
            catch (Exception e)
            {
                Features.CampHours.Fail("setting the camp hours", e);
            }
        }
    }

    // ================================================================ Stash Select All
    // In the town stash, select (or clear) every item shown on one side with one click. The
    // game's own Transfer button then moves them, with its usual inventory and stash limits.
    // Only items the game itself lists are touched (no equipped, key or currency items).
    internal static class StashSelectPatch
    {
        private static StashView _view;
        private static FieldInfo _inventoryData, _inventoryGuids, _stashData;

        public static void Apply(Harmony harmony)
        {
            _inventoryData = AccessTools.Field(typeof(StashView), "_data");
            _inventoryGuids = AccessTools.Field(typeof(StashView), "_guidsToTransfer");
            _stashData = AccessTools.Field(typeof(StashViewAccessDelegate), "_data");
            if (_inventoryData == null || _inventoryGuids == null || _stashData == null)
                throw new MissingFieldException("StashView item lists");
            Plugin.PatchOrThrow(harmony, typeof(StashView), "Init", typeof(StashSelectPatch), postfix: nameof(InitPostfix));
        }

        private static void InitPostfix(StashView __instance)
        {
            _view = __instance;
        }

        /// <summary>True while the stash screen is on screen and the feature is on.</summary>
        internal static bool Showing
        {
            get
            {
                if (Features.StashSelect.Off || !Plugin.StashSelectAll.Value) return false;
                try
                {
                    return _view != null && _view.IsOpen && _view.isActiveAndEnabled;
                }
                catch (Exception)
                {
                    return false;
                }
            }
        }

        /// <summary>Selects every item shown on one side, or clears them if all are selected already.</summary>
        internal static void ToggleAll(bool stashSide)
        {
            if (!Showing) return;
            try
            {
                StashView view = _view;
                var data = (EnhancedUI.SmallList<VendorProductEntity>)(stashSide ? _stashData.GetValue(view.accessDelegate) : _inventoryData.GetValue(view));
                List<Guid> guids = stashSide ? view.accessDelegate.guidsToTransfer : (List<Guid>)_inventoryGuids.GetValue(view);
                if (data == null || guids == null || data.Count == 0) return;

                bool allSelected = true;
                for (int i = 0; i < data.Count; i++)
                    if (data[i] != null && data[i].state != VendorItemState.Selected) { allSelected = false; break; }

                // Work out the new selection first, then apply it in one go.
                var newGuids = new List<Guid>(guids);
                for (int i = 0; i < data.Count; i++)
                {
                    VendorProductEntity product = data[i];
                    if (product == null) continue;
                    newGuids.Remove(product.guid);
                    if (!allSelected) newGuids.Add(product.guid);
                }
                for (int i = 0; i < data.Count; i++)
                    if (data[i] != null) data[i].state = allSelected ? VendorItemState.Normal : VendorItemState.Selected;
                guids.Clear();
                guids.AddRange(newGuids);

                var scroller = stashSide ? view.accessDelegate.scroller : view.scroller;
                scroller.ReloadData(scroller.NormalizedScrollPosition);
                view.RefreshActionButtons();
            }
            catch (Exception e)
            {
                Features.StashSelect.Fail("selecting all items", e);
            }
        }
    }
}
