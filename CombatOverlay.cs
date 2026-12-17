// Incoming damage overlay: during your turn in a fight, the part of each hero's health bar that
// the enemies' shown intents will take away is darkened and pulses, with a bright line where the
// health will end up. When it would kill the hero, the whole bar gets a pulsing red frame (also
// when the damage-over-time at the start of the hero's next turn would finish them). The game
// already marks that damage-over-time at the end of the bar; the attacks sit just before it.
// Hovering the bar shows the numbers.
//
// Read-only: it never changes the game. It reads the same planned actions the game shows as
// intent icons (IntentView._action) and the same preview numbers the icons show
// (UnitFloatingStatCounter.GetPreviewInstance), then applies what the game does when a hit
// lands (StatsCounter.TakeDamage -> ApplyDefenderStatuses -> ExpendHP): Guard first (Accurate
// halves it, Blind doubles it, Armor keeps it from being used up), then resistances (Piercing
// halves them), elemental states, Tough, Avert and Invulnerable. Concealed intents stay hidden.

using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
using GordianQuest;

namespace GordianQoL
{
    /// <summary>What one hero is expected to take before their next turn.</summary>
    internal sealed class Forecast
    {
        public BaseUnit Unit;
        public Image Bar;           // the game's health bar, read live when drawing so it follows animations
        public bool Aimed;          // the damage the card you're aiming will do (not incoming damage)
        public Rect Anchor;         // the hero's health bar on screen (pixels, top-left origin)
        public float LeftX;         // left edge of the bar, or of the Guard shield beside it
        public float Fill;          // how full the game draws it (0 to 1)
        public bool FromRight;      // the bar fills from the right
        public int Stored;          // the damage-over-time the game already marks on the bar
        public string Name;
        public int Hp, MaxHp;
        public int Attack;          // from enemy attacks, after Guard, resistances...
        public int Blocked;         // taken off by Guard, Avert, Invulnerable
        public int Dot;             // Burn, Poison, Shock and Chill at the start of the hero's turn
        public string DotNames;
        public bool Approximate;    // an attack whose number the game itself doesn't show exactly
        public readonly List<string> Lines = new List<string>();

        public int AfterAttacks => Hp - Attack;
        public int AfterAll => Hp - Attack - Dot;
        public bool Lethal => Hp > 0 && AfterAttacks <= 0;
        public bool LethalWithDot => Hp > 0 && !Lethal && AfterAll <= 0;
    }

    internal static class CombatOverlayPatch
    {
        /// <summary>The current forecasts, one per hero with something coming. Empty outside your turn.</summary>
        internal static readonly List<Forecast> Current = new List<Forecast>();
        /// <summary>Some enemies' intents are concealed, so the forecast can't include them.</summary>
        internal static bool SomeHidden;

        /// <summary>A game window (card picker, menu, hero sheet...) is open over the battle, so nothing is drawn.</summary>
        internal static bool Covered;
        private static readonly HashSet<string> LoggedCovers = new HashSet<string>();

        /// <summary>Called every frame: is something open on top of the battlefield?</summary>
        public static void UpdateCovered()
        {
            Covered = false;
            if (BattleElements.state != BattleElements.State.Ongoing) return;
            string by = null;
            // The "Pick 1" card picker turns off its own dark background, so ask for it by name.
            MainUIController ui = Singleton<MainUIController>.Instance;
            if (ui != null && ui.selectorModal != null && ui.selectorModal.IsOpen) by = "card picker";
            List<UIStackView> stack = SharedUIHandler.uiStack;
            if (by == null && stack != null)
                for (int i = stack.Count - 1; i >= 0; i--)
                {
                    UIStackView v = stack[i];
                    if (v != null && v.IsOpen && v.useModalBg)
                    {
                        by = v.GetType().Name;
                        break;
                    }
                }
            if (by == null) return;
            Covered = true;
            if (LoggedCovers.Add(by)) Plugin.Log.LogInfo("Combat overlay hidden while " + by + " is open.");
        }

        private static float _next;
        private static readonly HashSet<string> LoggedCards = new HashSet<string>();

        // Nothing to patch: the overlay only reads. This checks that what it reads exists in
        // this game version (TryPatch also reads through all of this class's code first).
        public static void Apply(Harmony harmony)
        {
            if (AccessTools.Field(typeof(IntentView), "_action") == null)
                throw new MissingFieldException("IntentView._action");
            if (AccessTools.Method(typeof(UnitFloatingStatCounter), "GetPreviewInstance") == null)
                throw new MissingMethodException("UnitFloatingStatCounter.GetPreviewInstance");
            // After each card you play, the game has every enemy think again (one frame after
            // your turn resumes, "Battle/UpdateIntent"); work the forecast out again right then.
            Plugin.PatchOrThrow(harmony, typeof(UnitAI), "OnUpdateIntent", typeof(CombatOverlayPatch), postfix: nameof(RefreshSoon));
            Plugin.PatchOrThrow(harmony, typeof(Phase_Tactics), "PhaseStart", typeof(CombatOverlayPatch), postfix: nameof(RefreshSoon));
        }

        private static void RefreshSoon()
        {
            _next = 0f;   // only a timestamp: the work happens in the next Tick, outside the game's code
        }

        /// <summary>Called every frame; works the forecast out a few times a second.</summary>
        public static void Tick()
        {
            if (!Plugin.CombatOverlay.Value)
            {
                Clear();
                return;
            }
            if (Time.unscaledTime < _next) return;
            _next = Time.unscaledTime + 0.2f;
            Clear();
            try
            {
                Build();
                Track();
            }
            catch (Exception)
            {
                Clear();
                throw;   // Plugin.Update records it against the feature
            }
        }

        // ---- Forecast check, written to the log so the numbers can be compared with real fights:
        // when a hero's turn ends, remember what the overlay predicted for them; when their next
        // turn starts (or they die), log it next to the HP they actually lost.
        private sealed class Check
        {
            public string Name, Detail;
            public int Hp, Attack, Dot;
        }

        private static readonly Dictionary<BaseUnit, Check> Pending = new Dictionary<BaseUnit, Check>();
        private static readonly Dictionary<BaseUnit, Forecast> Latest = new Dictionary<BaseUnit, Forecast>();
        private static BaseUnit _lastActing, _checkUnit;
        private static float _checkAt;
        private static int _checksLogged;
        private const int MaxChecksLogged = 300;

        private static void Track()
        {
            if (BattleElements.state != BattleElements.State.Ongoing)
            {
                Pending.Clear();
                Latest.Clear();
                _lastActing = _checkUnit = null;
                return;
            }
            int index = BattleElements.turnOrderIndex;
            BaseUnit acting = index >= 0 && index < BattleElements.units.Count ? BattleElements.units[index] : null;
            float now = Time.unscaledTime;
            if (acting != _lastActing)
            {
                Forecast f;
                if (_lastActing != null && _lastActing.entity != null && Latest.TryGetValue(_lastActing, out f))
                    Pending[_lastActing] = new Check
                    {
                        Name = f.Name, Hp = _lastActing.entity.stats.hp, Attack = f.Attack, Dot = f.Dot,
                        Detail = (f.Lines.Count == 0 ? "no attacks aimed at them" : string.Join("; ", f.Lines.ToArray())) +
                                 (f.Dot > 0 ? "; then " + f.Dot + " " + f.DotNames : "")
                    };
                _lastActing = acting;
                if (acting != null && Pending.ContainsKey(acting))
                {
                    _checkUnit = acting;
                    _checkAt = now + 1f;   // after the turn-start ticks (Burn, Poison...)
                }
            }
            if (_checkUnit != null && now >= _checkAt)
            {
                Check c;
                if (_checkUnit == acting && _checkUnit.entity != null && Pending.TryGetValue(_checkUnit, out c))
                    LogCheck(c, _checkUnit.entity.stats.hp, false);
                Pending.Remove(_checkUnit);
                _checkUnit = null;
            }
            List<BaseUnit> dead = null;
            foreach (KeyValuePair<BaseUnit, Check> kv in Pending)
                if (kv.Key == null || kv.Key.entity == null || !kv.Key.IsAlive) (dead ?? (dead = new List<BaseUnit>())).Add(kv.Key);
            if (dead != null)
                foreach (BaseUnit u in dead)
                {
                    LogCheck(Pending[u], 0, true);
                    Pending.Remove(u);
                }
        }

        private static void LogCheck(Check c, int hpNow, bool died)
        {
            if (_checksLogged >= MaxChecksLogged) return;
            _checksLogged++;
            int lost = c.Hp - hpNow;
            Plugin.Log.LogInfo("Incoming damage check: " + c.Name + " - forecast " + c.Attack + " from attacks" +
                               (c.Dot > 0 ? " + " + c.Dot + " over time" : "") + " (" + c.Detail + "). " +
                               (died ? "Died before their next turn (had " + c.Hp + " HP)."
                                     : "Actually: HP " + c.Hp + " -> " + hpNow + " (" + (lost >= 0 ? "lost " + lost : "gained " + (-lost)) +
                                       "; heals and Guard gained in between also count)."));
        }

        private static void Clear()
        {
            Current.Clear();
            SomeHidden = false;
        }

        internal sealed class Sim
        {
            public BaseUnit Unit;
            public Forecast F;
            public int Guard, ArmorHits, Avert, Tough;
            public bool Invulnerable;
        }

        private static void Build()
        {
            if (BattleElements.state != BattleElements.State.Ongoing) return;
            if (BattleElements.turnOrderIndex < 0 || BattleElements.turnOrderIndex >= BattleElements.units.Count) return;
            BaseUnit acting = BattleElements.units[BattleElements.turnOrderIndex];
            if (acting == null || acting.entity == null || acting.entity.team != GridTeam.Party) return;   // your turn only

            var sims = new Dictionary<BaseUnit, Sim>();
            foreach (BaseUnit hero in BattleElements.partyUnits)
            {
                if (hero == null || hero.entity == null || !hero.IsAlive) continue;
                Sim sim = NewSim(hero);
                if (sim != null) sims[hero] = sim;
            }
            if (sims.Count == 0) return;

            bool nodeConcealed = false;
            try
            {
                nodeConcealed = GameData.session != null && GameData.session.partyOnNode != null &&
                                GameData.session.partyOnNode.HasNodeModifier(MapNodeModId.Bane_MonsterIntentionsConcealed);
            }
            catch (Exception) { nodeConcealed = false; }

            // Heroes and enemies take turns in one initiative order (BattleElements.units: the
            // next to act is the first that hasn't acted this round). An enemy's attack only
            // lands before a hero's next turn if the enemy comes first in that order:
            //  - a hero still waiting this round: enemies between now and the hero;
            //  - a hero who has acted (or is acting now): every enemy left this round, plus the
            //    enemies ahead of the hero next round.
            // Enemies are gone through in the order they will act, so Guard is used up in order.
            List<BaseUnit> order = BattleElements.units;
            int current = BattleElements.turnOrderIndex;
            var enemies = new HashSet<BaseUnit>(BattleElements.enemyUnits);
            var heroIndex = new Dictionary<BaseUnit, int>();
            var heroWaiting = new Dictionary<BaseUnit, bool>();
            for (int i = 0; i < order.Count; i++)
            {
                BaseUnit u = order[i];
                if (u == null || !sims.ContainsKey(u)) continue;
                heroIndex[u] = i;
                heroWaiting[u] = i != current && u.turnState == UnitActState.HasNotActed;
            }
            for (int pass = 0; pass < 2; pass++)   // 0: the rest of this round, 1: next round
            {
                for (int i = pass == 0 ? current + 1 : 0; i < order.Count; i++)
                {
                    BaseUnit enemy = order[i];
                    if (enemy == null || !enemies.Contains(enemy)) continue;
                    if (pass == 0 && enemy.turnState != UnitActState.HasNotActed) continue;
                    if (enemy.entity == null || !enemy.IsAlive || enemy.statsCounter == null) continue;
                    IntentView[] intents = enemy.statsCounter.intents;
                    if (intents == null) continue;

                    int at = i;
                    bool nextRound = pass == 1;
                    Func<BaseUnit, bool> before = hero =>
                    {
                        int h;
                        if (!heroIndex.TryGetValue(hero, out h)) return false;
                        if (heroWaiting[hero]) return !nextRound && at < h;
                        return !nextRound || at < h;
                    };
                    bool anyone = false;
                    foreach (BaseUnit hero in heroIndex.Keys)
                        if (before(hero)) { anyone = true; break; }
                    if (!anyone) continue;

                    bool concealed = nodeConcealed || enemy.entity.status.HasEffect(StatusEffectId.SpTrait_Concealed);
                    for (int k = 0; k < intents.Length; k++)
                    {
                        IntentView view = intents[k];
                        if (view == null || !view.IsActive) continue;
                        if (concealed)
                        {
                            SomeHidden = true;   // the game hides it, so the forecast does too
                            break;
                        }
                        AddAction(enemy, view._action, k, sims, before);
                    }
                }
            }

            Sim actingSim;
            if (sims.TryGetValue(acting, out actingSim)) Latest[acting] = actingSim.F;   // for the forecast check

            foreach (Sim sim in sims.Values)
            {
                AddDamageOverTime(sim);
                Forecast f = sim.F;
                if (f.Attack > 0 || f.Dot > 0 || f.Blocked > 0 || SomeHidden) Current.Add(f);
            }
        }

        private static void AddAction(BaseUnit enemy, UnitAI.TurnAction action, int index, Dictionary<BaseUnit, Sim> sims,
                                      Func<BaseUnit, bool> before)
        {
            SkillEntity card = action.card;
            if (card == null || action.cycleReason != UnitAI.CycleReason.WillPlay) return;   // greyed-out intent
            if (card.actionType != CardActionType.Damage || action.selectionCells == null || action.selectionCells.Count == 0) return;
            try
            {
                // The same setup the intent icon uses for its number.
                BaseUnit first = action.selectionCells[0] != null ? action.selectionCells[0].attachedUnit : null;
                var primary = new DamageInstance(enemy, first, card) { selectionCells = new List<Cell>(action.selectionCells) };
                var hitThisAction = new HashSet<BaseUnit>();
                foreach (Cell cell in action.selectionCells)
                {
                    if (cell == null) continue;
                    BaseUnit target = cell.attachedUnit;
                    Sim sim;
                    if (target == null || !hitThisAction.Add(target) || !sims.TryGetValue(target, out sim)) continue;
                    if (!before(target)) continue;   // this enemy acts after the hero's next turn

                    DamageInstance preview = enemy.statsCounter.GetPreviewInstance(enemy, target, card, primary, index);
                    if (preview == null || preview.playedCard == null) continue;
                    int count, each;
                    if (!HitsOf(preview, out count, out each)) sim.F.Approximate = true;

                    int dealt = 0, blocked = 0;
                    for (int h = 0; h < count && h < 50; h++) Hit(sim, enemy, card, preview, each, ref dealt, ref blocked);
                    sim.F.Attack += dealt;
                    sim.F.Blocked += blocked;
                    string line = enemy.entity.Name + ": " + dealt + (count > 1 ? " (" + count + " hits)" : "");
                    if (blocked > 0) line += ", " + blocked + " blocked";
                    sim.F.Lines.Add(line);
                }
            }
            catch (Exception e)
            {
                // One unusual card shouldn't switch the overlay off: leave it out and say so once.
                string key = card.id.ToString();
                if (LoggedCards.Add(key))
                    Plugin.Log.LogWarning("Incoming damage overlay: can't work out " + key + " (" + Plugin.Describe(e) + "); it's left out of the forecast.");
            }
        }

        // A unit's defences as they are now, and an empty forecast on its health bar
        // (null when the bar isn't on screen).
        internal static Sim NewSim(BaseUnit unit)
        {
            Rect? anchor = HealthBar(unit);
            if (anchor == null) return null;
            UnitStatusData status = unit.entity.status;
            StatusEffectEntity tough = status.GetEffect(StatusEffectId.SDefTrait_Tough);
            Image bar = unit.statsCounter.hpBar;
            return new Sim
            {
                Unit = unit,
                Guard = status.GetEffectValue(StatusEffectId.Guard),
                ArmorHits = status.GetEffect(StatusEffectId.Armor) != null ? Math.Max(1, status.GetEffectValue(StatusEffectId.Armor)) : 0,
                Avert = status.GetEffectValue(StatusEffectId.Avert),
                Invulnerable = status.HasEffect(StatusEffectId.Invulnerable),
                Tough = tough != null && status.IsToughTraitActive() ? tough.value : 0,
                F = new Forecast
                {
                    Unit = unit,
                    Bar = bar,
                    Anchor = anchor.Value,
                    LeftX = LeftOfBar(unit, anchor.Value),
                    Fill = Mathf.Clamp01(bar.fillAmount),
                    FromRight = bar.fillMethod == Image.FillMethod.Horizontal && bar.fillOrigin == (int)Image.OriginHorizontal.Right,
                    Stored = StoredDamage(unit),
                    Name = unit.entity.Name,
                    Hp = unit.entity.stats.hp,
                    MaxHp = unit.entity.stats.maxHp
                }
            };
        }

        // How many hits and how much each (before the receiver's defences), read the way the
        // game's own preview number does. Changes the preview instance (some cards add to its
        // value), so it's only used on a fresh one. False when the game shows text, not a number.
        internal static bool HitsOf(DamageInstance preview, out int count, out int each)
        {
            int hits, perHit;
            preview.playedCard.OverrideValuePreviewText(preview, out hits, out perHit);
            count = 1;
            each = preview.effectValue;
            if (hits == -999 && perHit == -999) return false;
            if (hits > 1 && perHit >= 0) { count = hits; each = perHit; }
            else if (hits != -1 && perHit >= 0) each = perHit;
            return true;
        }

        // One hit landing, in the order the game applies things (see the top of the file).
        internal static void Hit(Sim s, BaseUnit actor, SkillEntity card, DamageInstance preview, int value,
                                ref int dealt, ref int blocked)
        {
            if (value <= 0) return;
            if (s.Invulnerable) { blocked += value; return; }
            int v = value;

            if (preview.reducedByGuard && s.Guard > 0)
            {
                float eff = 1f;
                if (card.tags != null && card.tags.Contains(CardTag.Accurate)) eff /= 2f;
                if (actor.entity.status.HasEffect(StatusEffectId.Blind)) eff *= 2f;
                if (card.id == CardId.IonCannon || card.id == CardId.HandBlast) eff *= 2f;
                bool armor = s.ArmorHits > 0;
                int needed = Mathf.CeilToInt(v / eff);
                if (s.Guard >= needed)
                {
                    if (!armor) s.Guard -= needed;
                    blocked += v;
                    v = 0;
                }
                else
                {
                    int stopped = Mathf.CeilToInt(s.Guard * eff);
                    v -= stopped;
                    blocked += stopped;
                    if (!armor) s.Guard = 0;
                }
                if (armor) s.ArmorHits--;
            }
            if (v <= 0) return;

            float mult = UnitStatsData.GetDamageMultiplierForResist(s.Unit.entity.stats.GetResist(preview.damageType));
            if (preview.IsPiercing(mult)) mult = 1f - (1f - mult) * 0.5f;
            v = Math.Max(0, Mathf.CeilToInt(v * mult));
            if (Immune(s.Unit, preview.damageType)) v = 0;
            if (s.Tough > 0 && v > s.Tough) v = s.Tough;
            if (v > 0 && s.Avert > 0)
            {
                s.Avert--;
                blocked += v;
                v = 0;
            }
            dealt += v;
        }

        // The same number the game uses for the damage-over-time mark on the health bar
        // (UnitFloatingStatCounter._RefreshStoredDamageBar), so the attacks can sit beside it.
        private static int StoredDamage(BaseUnit unit)
        {
            StatusEffectId highest;
            int total = unit.entity.status.GetTotalValueOfAllDamageStatusAilments(out highest);
            if (total <= 0) return 0;
            DamageType type = DamageType.Pure;
            switch (highest)
            {
                case StatusEffectId.Burn: type = DamageType.Fire; break;
                case StatusEffectId.Chill: type = DamageType.Cold; break;
                case StatusEffectId.Shock: type = DamageType.Lightning; break;
                case StatusEffectId.Poison: type = DamageType.Chaos; break;
                case StatusEffectId.Bleed: type = DamageType.Physical; break;
            }
            return DamageResolver.ResolveResistances(unit.entity, total, type);
        }

        private static bool Immune(BaseUnit unit, DamageType type)
        {
            UnitStatusData status = unit.entity.status;
            return (type == DamageType.Fire && status.HasEffect(StatusEffectId.ColdState)) ||
                   (type == DamageType.Cold && status.HasEffect(StatusEffectId.HotState)) ||
                   (type == DamageType.Lightning && status.HasEffect(StatusEffectId.EarthState));
        }

        // Burn, Poison, Shock and Chill hit at the start of the hero's own turn, after the
        // enemies have acted. Counted without Guard, which may be gone by then (worst case).
        internal static void AddDamageOverTime(Sim s)
        {
            if (s.Invulnerable) return;
            AddDot(s, StatusEffectId.Burn, DamageType.Fire, "Burn");
            AddDot(s, StatusEffectId.Poison, DamageType.Chaos, "Poison");
            AddDot(s, StatusEffectId.Shock, DamageType.Lightning, "Shock");
            AddDot(s, StatusEffectId.Chill, DamageType.Cold, "Chill");
        }

        private static void AddDot(Sim s, StatusEffectId id, DamageType type, string name)
        {
            int value = s.Unit.entity.status.GetEffectValue(id);
            if (value <= 0) return;
            int v = DamageResolver.ResolveResistances(s.Unit.entity, value, type);
            if (Immune(s.Unit, type)) v = 0;
            if (s.Tough > 0 && v > s.Tough) v = s.Tough;
            if (v <= 0) return;
            s.F.Dot += v;
            s.F.DotNames = s.F.DotNames == null ? name : s.F.DotNames + ", " + name;
        }

        // Where the hero's health bar is on screen, or null when it isn't showing.
        private static Rect? HealthBar(BaseUnit unit)
        {
            UnitFloatingStatCounter counter = unit.statsCounter;
            if (counter == null || counter.hpBar == null || !counter.hpBar.gameObject.activeInHierarchy) return null;
            if (counter.canvasGroup != null && counter.canvasGroup.alpha < 0.05f) return null;
            Rect box = ScreenRect(counter.hpBar.rectTransform);
            if (box.width < 4f || box.xMax < 0f || box.x > Screen.width || box.yMax < 0f || box.y > Screen.height) return null;
            return box;
        }

        // The Guard/Armor shield sits on the left of the bar when the hero has Guard; the skull
        // goes to the left of whichever is further left.
        private static float LeftOfBar(BaseUnit unit, Rect bar)
        {
            float left = bar.x;
            UnityEngine.UI.Image[] icons = { unit.statsCounter.defenseImage, unit.statsCounter.incomingDefenseImage };
            foreach (UnityEngine.UI.Image icon in icons)
            {
                if (icon == null || !icon.enabled || !icon.gameObject.activeInHierarchy || icon.color.a < 0.05f) continue;
                Rect r = ScreenRect(icon.rectTransform);
                if (r.width > 0f && r.yMax > bar.y - bar.height && r.y < bar.yMax + bar.height) left = Mathf.Min(left, r.x);
            }
            return left;
        }

        internal static Rect ScreenRect(RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners);
            Canvas canvas = rt.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null)
            {
                Canvas root = canvas.rootCanvas;
                if (root.renderMode != RenderMode.ScreenSpaceOverlay) cam = root.worldCamera;
            }
            Vector2 a = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 b = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            return new Rect(Mathf.Min(a.x, b.x), Screen.height - Mathf.Max(a.y, b.y), Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y));
        }
    }

    // Damage preview on enemies: while you aim a damage card, the game writes the damage over
    // each unit it would hit (UnitFloatingStatCounter.UpdateEffectReceiveText). This adds the same
    // darkened segment to that unit's health bar, with the skull when the card would kill it. It
    // also counts the target's Guard, which the game's number leaves out. Read-only, like the
    // incoming damage overlay; it shares its drawing.
    internal static class AimPreviewPatch
    {
        /// <summary>The units the card you're aiming would hit, with what it would do to each.</summary>
        internal static readonly Dictionary<BaseUnit, Forecast> Aimed = new Dictionary<BaseUnit, Forecast>();

        public static void Apply(Harmony harmony)
        {
            if (AccessTools.Method(typeof(UnitFloatingStatCounter), "GetPreviewInstance") == null)
                throw new MissingMethodException("UnitFloatingStatCounter.GetPreviewInstance");
            Plugin.PatchOrThrow(harmony, typeof(UnitFloatingStatCounter), "UpdateEffectReceiveText", typeof(AimPreviewPatch),
                postfix: nameof(ShownPostfix));
            Plugin.PatchOrThrow(harmony, typeof(UnitFloatingStatCounter), "ResetEffectReceiveText", typeof(AimPreviewPatch),
                postfix: nameof(HiddenPostfix));
            // A card was played (or your turn began): whatever was being aimed is done with.
            Plugin.PatchOrThrow(harmony, typeof(Phase_Tactics), "PhaseStart", typeof(AimPreviewPatch), postfix: nameof(Clear));
        }

        private static void Clear()
        {
            Aimed.Clear();
        }

        // The game has just written its number over a unit the aimed card would hit.
        private static void ShownPostfix(DamageInstance fakeInstance)
        {
            if (Features.AimPreview.Off) return;
            BaseUnit target = fakeInstance != null ? fakeInstance.receiver : null;
            try
            {
                if (target == null) return;
                Aimed.Remove(target);
                if (!Plugin.AimPreview.Value) return;
                BaseUnit actor = fakeInstance.actor;
                SkillEntity card = fakeInstance.playedCard;
                if (actor == null || actor.entity == null || card == null || card.actionType != CardActionType.Damage) return;
                if (target.entity == null || !target.IsAlive || target.statsCounter == null) return;

                CombatOverlayPatch.Sim sim = CombatOverlayPatch.NewSim(target);
                if (sim == null) return;
                // A fresh copy of the game's preview, so the game's own one isn't touched.
                DamageInstance preview = target.statsCounter.GetPreviewInstance(actor, target, card, fakeInstance.PrimaryInstance);
                if (preview == null || preview.playedCard == null) return;
                preview.selectionCells = fakeInstance.selectionCells;
                int count, each;
                if (!CombatOverlayPatch.HitsOf(preview, out count, out each)) sim.F.Approximate = true;

                int dealt = 0, blocked = 0;
                for (int h = 0; h < count && h < 50; h++) CombatOverlayPatch.Hit(sim, actor, card, preview, each, ref dealt, ref blocked);
                Forecast f = sim.F;
                f.Aimed = true;
                f.Attack = dealt;
                f.Blocked = blocked;
                string line = card.Name + ": " + dealt + (count > 1 ? " (" + count + " hits)" : "");
                if (blocked > 0) line += ", " + blocked + " blocked";
                f.Lines.Add(line);
                CombatOverlayPatch.AddDamageOverTime(sim);
                if (f.Attack > 0 || f.Blocked > 0) Aimed[target] = f;
            }
            catch (Exception e)
            {
                if (target != null) Aimed.Remove(target);
                Features.AimPreview.Fail("working out the damage preview", e);
            }
        }

        // The game took its number away again.
        private static void HiddenPostfix(UnitFloatingStatCounter __instance)
        {
            try
            {
                if (Aimed.Count == 0) return;
                List<BaseUnit> gone = null;
                foreach (KeyValuePair<BaseUnit, Forecast> kv in Aimed)
                    if (kv.Key == null || kv.Key.statsCounter == __instance) (gone ?? (gone = new List<BaseUnit>())).Add(kv.Key);
                if (gone != null)
                    foreach (BaseUnit u in gone) Aimed.Remove(u);   // destroyed units are "== null" but still valid keys
            }
            catch (Exception)
            {
                Aimed.Clear();
            }
        }

        /// <summary>Called every frame: drops previews that no longer apply.</summary>
        public static void Tick()
        {
            if (Aimed.Count == 0) return;
            if (!Plugin.AimPreview.Value || BattleElements.state != BattleElements.State.Ongoing)
            {
                Aimed.Clear();
                return;
            }
            List<BaseUnit> stale = null;
            foreach (KeyValuePair<BaseUnit, Forecast> kv in Aimed)
            {
                BaseUnit u = kv.Key;
                bool ok = u != null && u.entity != null && u.IsAlive && u.statsCounter != null &&
                          (u.statsCounter.effectReceiveTextCvGroup == null || u.statsCounter.effectReceiveTextCvGroup.alpha > 0f);
                if (!ok) (stale ?? (stale = new List<BaseUnit>())).Add(u);
            }
            if (stale != null)
                foreach (BaseUnit u in stale) Aimed.Remove(u);
        }
    }

    internal sealed partial class ModMenu
    {
        private GUIStyle _oTip;
        private static bool _barLogged;

        private void EnsureOverlayStyles()
        {
            if (_oTip != null) return;
            _oTip = new GUIStyle(GUI.skin.label)
            {
                fontSize = 13, richText = true, wordWrap = false, alignment = TextAnchor.UpperLeft,
                padding = new RectOffset(9, 9, 6, 6), border = new RectOffset(6, 6, 6, 6), margin = new RectOffset(0, 0, 0, 0)
            };
            _oTip.normal.background = Rounded(Hex("#141210", 0.92f), Hex("#8C7D60", 0.9f), 5);
            _oTip.normal.textColor = Hex("#ECE3CF");
        }

        // On each hero's own health bar: the health the attacks will take is darkened and pulses,
        // with a bright line where it ends up; a pulsing red frame when it would be lethal.
        private readonly List<Forecast> _drawList = new List<Forecast>();

        private void DrawCombatOverlay()
        {
            bool incoming = !Features.Overlay.Off && CombatOverlayPatch.Current.Count > 0;
            bool aimed = !Features.AimPreview.Off && AimPreviewPatch.Aimed.Count > 0;
            if (!incoming && !aimed) return;
            if (CombatOverlayPatch.Covered) return;   // never on top of the game's own windows
            if (Event.current.type != EventType.Repaint && Event.current.type != EventType.MouseMove) return;
            Feature drawing = Features.Overlay;
            try
            {
                // The card you're aiming replaces a unit's incoming damage while you aim it.
                _drawList.Clear();
                if (incoming)
                    foreach (Forecast f in CombatOverlayPatch.Current)
                        if (!aimed || f.Unit == null || !AimPreviewPatch.Aimed.ContainsKey(f.Unit)) _drawList.Add(f);
                if (aimed) _drawList.AddRange(AimPreviewPatch.Aimed.Values);

                EnsureOverlayStyles();
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f);
                Color old = GUI.color;
                Forecast hovered = null;
                Rect hoveredBar = default(Rect);
                foreach (Forecast f in _drawList)
                {
                    drawing = f.Aimed ? Features.AimPreview : Features.Overlay;
                    // Where the bar is and how full it is right now, so the segment follows the
                    // camera and the bar's own animation between updates.
                    Rect anchor = f.Anchor;
                    float fill = f.Fill;
                    if (f.Bar != null)
                    {
                        if (!f.Bar.gameObject.activeInHierarchy) continue;
                        anchor = CombatOverlayPatch.ScreenRect(f.Bar.rectTransform);
                        fill = Mathf.Clamp01(f.Bar.fillAmount);
                    }
                    var bar = new Rect(anchor.x / _guiScale, anchor.y / _guiScale, anchor.width / _guiScale, anchor.height / _guiScale);
                    if (!_barLogged)
                    {
                        _barLogged = true;
                        Plugin.Log.LogInfo("Incoming damage overlay: " + f.Name + "'s health bar is at " + anchor + ", " +
                                           Mathf.RoundToInt(fill * 100f) + "% full" + (f.FromRight ? ", filling from the right" : "") + ".");
                    }
                    float skullSize = Mathf.Round(bar.height * 1.35f);
                    float leftX = (f.LeftX - f.Anchor.x + anchor.x) / _guiScale;
                    var skull = new Rect(leftX - skullSize - 4f, bar.center.y - skullSize / 2f, skullSize, skullSize);
                    bool deadly = f.Lethal || f.LethalWithDot;
                    if (bar.Contains(Event.current.mousePosition) || (deadly && skull.Contains(Event.current.mousePosition)))
                    {
                        hovered = f;
                        hoveredBar = bar;
                    }
                    if (Event.current.type != EventType.Repaint) continue;

                    // Measured along the bar from its full end: the game's damage-over-time mark
                    // covers [fill - stored, fill]; the attacks go just before it.
                    float max = Mathf.Max(1, f.MaxHp);
                    float end = Mathf.Max(0f, fill - f.Stored / max);
                    float start = Mathf.Max(0f, end - f.Attack / max);
                    // A little inside the bar, so it sits within the red fill and its frame shows.
                    var inner = new Rect(bar.x + 1f, bar.y + bar.height * 0.2f, Mathf.Max(0f, bar.width - 2f), bar.height * 0.6f);
                    if (f.Attack > 0 && end > start)
                    {
                        Rect lost = Segment(inner, start, end, f.FromRight);
                        GUI.color = new Color(0f, 0f, 0f, 0.45f + 0.25f * pulse);
                        GUI.DrawTexture(lost, Texture2D.whiteTexture);
                        GUI.color = new Color(1f, 0.35f, 0.25f, 0.25f + 0.35f * pulse);
                        GUI.DrawTexture(lost, Texture2D.whiteTexture);
                        if (start > 0f)
                        {
                            // Where the health ends up: short gold notches on the bar's top and
                            // bottom edges, clear of the game's HP number in the middle.
                            Rect edge = Segment(inner, start, start, f.FromRight);
                            float tick = Mathf.Max(4f, bar.height * 0.3f);
                            GUI.color = new Color(1f, 0.83f, 0.42f, 0.95f);
                            GUI.DrawTexture(new Rect(edge.x - 1f, bar.y - tick * 0.5f, 2f, tick), Texture2D.whiteTexture);
                            GUI.DrawTexture(new Rect(edge.x - 1f, bar.yMax - tick * 0.5f, 2f, tick), Texture2D.whiteTexture);
                        }
                    }
                    if (f.Lethal || f.LethalWithDot)
                    {
                        GUI.color = f.Lethal ? new Color(1f, 0.2f, 0.15f, 0.55f + 0.45f * pulse)
                                             : new Color(1f, 0.6f, 0.2f, 0.45f + 0.45f * pulse);
                        Frame(new Rect(bar.x - 2f, bar.y - 2f, bar.width + 4f, bar.height + 4f), 2f);

                        // Skull and crossbones on a pulsing badge, left of the bar.
                        EnsureSkull();
                        GUI.color = f.Lethal ? new Color(0.85f, 0.12f, 0.08f, 0.75f + 0.25f * pulse)
                                             : new Color(0.95f, 0.5f, 0.12f, 0.7f + 0.25f * pulse);
                        GUI.DrawTexture(skull, _badgeTex);
                        GUI.color = Color.white;
                        float pad = skullSize * 0.14f;
                        GUI.DrawTexture(new Rect(skull.x + pad, skull.y + pad, skull.width - pad * 2f, skull.height - pad * 2f), _skullTex);
                    }
                }
                GUI.color = old;
                if (hovered != null && Event.current.type == EventType.Repaint) DrawOverlayTip(hovered, hoveredBar);
            }
            catch (Exception e) when (!(e is ExitGUIException))
            {
                drawing.Fail("drawing the damage segment on a health bar", e);
            }
        }

        private static Texture2D _skullTex, _badgeTex;

        private static void EnsureSkull()
        {
            if (_skullTex == null) _skullTex = MakeSkull(64);
            if (_badgeTex == null) _badgeTex = MakeBadge(64);
        }

        // A round badge: tinted by GUI.color, darker in the middle, with a lighter rim.
        private static Texture2D MakeBadge(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            float c = size / 2f, r = size / 2f - 1f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x + 0.5f - c) * (x + 0.5f - c) + (y + 0.5f - c) * (y + 0.5f - c)) - r;
                    float coverage = Mathf.Clamp01(0.5f - d);
                    float rim = Mathf.Clamp01(1f - Mathf.Abs(d + 2.5f) / 2.5f);
                    float shade = Mathf.Lerp(0.55f, 1f, rim);
                    t.SetPixel(x, y, new Color(shade, shade, shade, coverage * Mathf.Lerp(0.85f, 1f, rim)));
                }
            t.Apply();
            return t;
        }

        // A small skull and crossbones in bone white with a dark outline, drawn from simple
        // shapes (signed distances) so the edges are smooth at any size.
        private static Texture2D MakeSkull(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            float k = size / 64f;
            Color bone = new Color(0.96f, 0.93f, 0.85f, 1f), ink = new Color(0.08f, 0.04f, 0.03f, 1f);
            for (int py = 0; py < size; py++)
                for (int px = 0; px < size; px++)
                {
                    float x = (px + 0.5f) / k, y = (size - 1 - py + 0.5f) / k;   // 64-unit space, y down
                    // crossbones: two bars with a pair of knobs at each end
                    float bones = Mathf.Min(Capsule(x, y, 12, 12, 52, 52, 3.6f), Capsule(x, y, 52, 12, 12, 52, 3.6f));
                    bones = Mathf.Min(bones, Mathf.Min(Mathf.Min(Circle(x, y, 8, 13, 4.6f), Circle(x, y, 13, 8, 4.6f)),
                                                       Mathf.Min(Circle(x, y, 56, 51, 4.6f), Circle(x, y, 51, 56, 4.6f))));
                    bones = Mathf.Min(bones, Mathf.Min(Mathf.Min(Circle(x, y, 51, 8, 4.6f), Circle(x, y, 56, 13, 4.6f)),
                                                       Mathf.Min(Circle(x, y, 8, 51, 4.6f), Circle(x, y, 13, 56, 4.6f))));
                    // skull: round cranium and a jaw
                    float skull = Mathf.Min(Circle(x, y, 32, 27, 16f), Capsule(x, y, 25, 41, 39, 41, 7f));
                    float holes = Mathf.Min(Mathf.Min(Circle(x, y, 25.5f, 28, 5f), Circle(x, y, 38.5f, 28, 5f)), Circle(x, y, 32, 37, 2.4f));
                    float teeth = Mathf.Min(Capsule(x, y, 28, 44, 28, 47, 0.9f), Capsule(x, y, 36, 44, 36, 47, 0.9f));
                    holes = Mathf.Min(holes, Mathf.Min(teeth, Capsule(x, y, 32, 44, 32, 47, 0.9f)));

                    Color c = Color.clear;
                    c = Over(c, ink, Mathf.Clamp01(0.5f - (bones - 2.2f) * k));
                    c = Over(c, bone, Mathf.Clamp01(0.5f - bones * k));
                    c = Over(c, ink, Mathf.Clamp01(0.5f - (skull - 2.4f) * k));
                    c = Over(c, bone, Mathf.Clamp01(0.5f - skull * k));
                    c = Over(c, ink, Mathf.Clamp01(0.5f - holes * k) * Mathf.Clamp01(0.5f - skull * k));
                    t.SetPixel(px, py, c);
                }
            t.Apply();
            return t;
        }

        private static float Circle(float x, float y, float cx, float cy, float r)
        {
            return Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) - r;
        }

        private static float Capsule(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float pax = x - ax, pay = y - ay, bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / (bax * bax + bay * bay));
            float dx = pax - bax * h, dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static Color Over(Color under, Color top, float alpha)
        {
            if (alpha <= 0f) return under;
            float a = alpha + under.a * (1f - alpha);
            if (a <= 0f) return Color.clear;
            Color c = (top * alpha + under * under.a * (1f - alpha)) / a;
            c.a = a;
            return c;
        }

        // The part of the bar between two fill amounts (0 = empty end, 1 = full end).
        private static Rect Segment(Rect bar, float from, float to, bool fromRight)
        {
            float x0 = bar.x + bar.width * from, x1 = bar.x + bar.width * to;
            if (fromRight)
            {
                x0 = bar.xMax - bar.width * to;
                x1 = bar.xMax - bar.width * from;
            }
            return new Rect(x0, bar.y, Mathf.Max(0f, x1 - x0), bar.height);
        }

        private static void Frame(Rect r, float t)
        {
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), Texture2D.whiteTexture);
        }

        private void DrawOverlayTip(Forecast f, Rect near)
        {
            var lines = new List<string> { "<b>" + f.Name + "</b>  " + f.Hp + " / " + f.MaxHp + " HP" };
            if (f.Lethal) lines.Add("<color=#FF7A5C><b>Lethal:</b> " + (f.Aimed ? "this card would kill them." : "the attacks would kill this hero.") + "</color>");
            else if (f.LethalWithDot) lines.Add("<color=#EBA35E><b>Lethal</b> once " + f.DotNames + " hits at the start of their turn.</color>");
            if (f.Lines.Count == 0) lines.Add("No attacks aimed at this hero.");
            foreach (string l in f.Lines) lines.Add(l);
            lines.Add((f.Aimed ? "After this card: <b>" : "After attacks: <b>") + f.AfterAttacks + " HP</b>" + (f.Blocked > 0 ? "  (" + f.Blocked + " blocked)" : ""));
            if (f.Dot > 0) lines.Add("<color=#FF8A50>Then " + f.Dot + " from " + f.DotNames + " at the start of their turn: " + f.AfterAll + " HP</color>");
            if (!f.Aimed && CombatOverlayPatch.SomeHidden) lines.Add("<color=#A59C88>Some enemy intents are concealed and not counted.</color>");
            if (f.Approximate) lines.Add("<color=#A59C88>" + (f.Aimed ? "This card's" : "One attack's") + " damage depends on things the game doesn't preview.</color>");
            if (!f.Aimed) lines.Add("<color=#A59C88>From the enemies' current intents; they can change when you move or act.</color>");
            string text = string.Join("\n", lines.ToArray());
            Vector2 size = _oTip.CalcSize(new GUIContent(text));
            float screenW = Screen.width / _guiScale;
            var r = new Rect(Mathf.Clamp(near.center.x - size.x / 2f, 4f, Mathf.Max(4f, screenW - size.x - 4f)),
                             Mathf.Max(4f, near.y - size.y - 8f), size.x, size.y);
            GUI.Label(r, text, _oTip);
        }
    }
}
