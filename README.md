# GordianQoL — Quality of Life mod for Gordian Quest

One DLL with its own in-game settings menu. It adds quality-of-life changes, adjustable loot levels (up to "Dad mode"), and optional XP and solo boosts. It works with existing saves, and every feature can be switched on or off.

**One download for every PC version:** the GOG and the Steam game, on Windows, and on Linux or Steam Deck (through Proton or Wine). Tested with game builds 1.3.7 (GOG) and 1.4.3 (Steam).

**[Download the latest version](https://github.com/B-Man-AltF4/GordianQoL/releases/latest)** · [See it in game](#see-it-in-game) · [Install](#install) · [Mod menu](#mod-menu) · [Features](#features)

## See it in game

**Mass salvage at the blacksmith.** Pick rarities and tiers (here: Magic + T1), check every item in the confirmation (hover over one for its affixes and sockets, click one to keep it) and see the materials you get before anything is salvaged.

![Mass salvage: the Mass salvage window under the blacksmith's tabs with Magic and T1 picked, and the confirmation listing 27 items as pictures with the hovered Leather Belt of Sanguinity's affixes, and +27 Magic Dust and +46 Chromatic Shards](docs/screenshots/mass-salvage.png)

**The Enchantress in Crafter mode.** Choose the exact affixes and augment you want; the Preview shows the item as it will be, with every planned change and the total price, and nothing is spent until you confirm.

![Crafter mode: the Preview window showing a Gold Ring with three new affixes and the planned changes with their costs, beside the Options window listing augment bonuses and downsides](docs/screenshots/enchantress-crafter.png)

**The Enchantress in Pick 1 of 3 mode.** Instead of one random affix, choose one of three, or pay to reroll the three.

![Pick 1 of 3 mode: a Kite Shield in the Preview window and the Options window offering +2 Cold, Lightning or Physical Resist, with a Reroll the 3 button](docs/screenshots/enchantress-pick-1-of-3.png)

**Incoming damage overlay.** On your turn, each hero's health bar shows the damage the enemies' intents will deal before that hero acts again: the darkened part of the bar, with gold notches where the health will end up.

![A boss fight: three heroes' health bars (71/81, 79/106, 63/75) each with a darkened segment and gold notches marking the damage the boss's intents will deal](docs/screenshots/combat-overlay.jpg)

## Install

The download is ready to use: it includes [BepInEx 5](https://github.com/BepInEx/BepInEx), the open-source mod loader GordianQoL runs on, so there's nothing else to download or set up.

**Which zip?** Both the Steam and the GOG version of Gordian Quest are 32-bit, so download **`GordianQoL-<version>-Windows-32bit.zip`** from the [latest release](https://github.com/B-Man-AltF4/GordianQoL/releases/latest). This is also the right download on Linux and Steam Deck. (Only if your game folder has `UnityCrashHandler64.exe` instead of `UnityCrashHandler32.exe` do you need the 64-bit zip.)

Pick the steps for your copy of the game:

- [Steam on Windows](#steam-on-windows)
- [Steam on Linux or Steam Deck](#steam-on-linux-or-steam-deck)
- [GOG on Windows](#gog-on-windows)
- [GOG on Linux (Lutris, Heroic or Wine)](#gog-on-linux-lutris-heroic-or-wine)

### Steam on Windows

1. **Open the game folder.** In your Steam Library, right-click **Gordian Quest** → **Manage** → **Browse local files**. This opens the folder with `GordianQuest.exe` (usually `C:\Program Files (x86)\Steam\steamapps\common\GordianQuest`).
2. **Download** `GordianQoL-<version>-Windows-32bit.zip`.
3. **Copy everything from the zip into the game folder** (say yes if Windows asks to replace files). You should now see `winhttp.dll` and a `BepInEx` folder next to `GordianQuest.exe`.
4. **Start the game from Steam** as usual. Click **Mods** in the top-right corner of the main menu, or press **F9** at any time.

### Steam on Linux or Steam Deck

Gordian Quest has no native Linux version: Steam runs the Windows game through Proton, so the Windows download is the right one.

1. **Open the game folder.** On Steam Deck, switch to **Desktop Mode** first. In Steam, right-click **Gordian Quest** → **Manage** → **Browse local files**. This opens the folder with `GordianQuest.exe` (usually `~/.local/share/Steam/steamapps/common/GordianQuest`).
2. **Download** `GordianQoL-<version>-Windows-32bit.zip`.
3. **Extract everything from the zip into the game folder**, replacing files if asked. You should now see `winhttp.dll` and a `BepInEx` folder next to `GordianQuest.exe`.
4. **Set the launch option.** Right-click **Gordian Quest** → **Properties** → **General** → **Launch Options**, and enter:

   ```
   WINEDLLOVERRIDES="winhttp=n,b" %command%
   ```

   This tells Proton to load BepInEx. Without it, the game starts without the mod.
5. **Start the game** (on Steam Deck you can go back to Game Mode). Click **Mods** in the top-right corner of the main menu, or press **F9**.

### GOG on Windows

1. **Open the game folder**, the one that contains `GordianQuest.exe`. In GOG Galaxy: open the game → the settings icon next to **Play** → **Manage installation** → **Show folder**. Installed without Galaxy, it is usually `C:\GOG Games\Gordian Quest`.
2. **Download** `GordianQoL-<version>-Windows-32bit.zip`.
3. **Copy everything from the zip into the game folder** (say yes if Windows asks to replace files). You should now see `winhttp.dll` and a `BepInEx` folder next to `GordianQuest.exe`.
4. **Start the game.** Click **Mods** in the top-right corner of the main menu, or press **F9** at any time.

### GOG on Linux (Lutris, Heroic or Wine)

1. **Open the game folder**, the one that contains `GordianQuest.exe` (in Lutris: right-click the game → **Browse files**).
2. **Download** `GordianQoL-<version>-Windows-32bit.zip`.
3. **Extract everything from the zip into the game folder**, replacing files if asked. You should now see `winhttp.dll` and a `BepInEx` folder next to `GordianQuest.exe`.
4. **Tell Wine to load BepInEx's `winhttp.dll`.** Without this, the game starts without the mod.
   - **Lutris:** right-click the game → **Configure** → **Runner options** → **DLL overrides** → add `winhttp` with the value `n,b` → **Save**.
   - **Heroic:** the game's settings → **Advanced** → **Environment Variables** → add `WINEDLLOVERRIDES` with the value `winhttp=n,b`.
   - **Plain Wine:** run `winecfg` → **Libraries** → add `winhttp` → **Edit** → **Native then Builtin**.
5. **Start the game.** Click **Mods** in the top-right corner of the main menu, or press **F9** at any time.

### After installing

![The Mods button in the top-right corner of the Gordian Quest main menu](docs/screenshots/main-menu-mods-button.png)

**No Mods button?**
- On Linux or Steam Deck, check the launch option or DLL override from the steps above first: it's the most common cause.
- Check that `winhttp.dll` and the `BepInEx` folder are directly next to `GordianQuest.exe`, not in a subfolder.
- If your game folder has `UnityCrashHandler64.exe`, you need the 64-bit zip; copy it over the 32-bit one.
- After one start, `BepInEx/LogOutput.log` in the game folder should exist and mention GordianQoL. If there is no log at all, BepInEx isn't loading.

To **update**, close the game and copy the new zip's contents over the old ones. Your settings are kept. Already using BepInEx for other mods? Copying the zip over it is fine: it's the official BepInEx 5.4.23.5, and your other mods stay as they are.

### Check the download

Each release lists the SHA-256 hash of every file, and the hashes are also in the release's `SHA256SUMS.txt`. To check your download on Windows, open PowerShell in the folder you downloaded it to and run:

```powershell
Get-FileHash .\GordianQoL-*.zip -Algorithm SHA256
```

The `Hash` it prints must match the one on the release page. If it doesn't, don't use the file; download it again. On Linux or Steam Deck, put `SHA256SUMS.txt` next to the zip and run `sha256sum -c --ignore-missing SHA256SUMS.txt`.

The BepInEx files inside are byte-for-byte the official [BepInEx 5.4.23.5 release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5); the release script refuses to package them unless their SHA-256 matches the one GitHub publishes.

### Coming from MoreLoot, XPMod or SoloMod?

Remove those DLLs. GordianQoL includes all three. If it finds one of them still installed, it turns off its own version of that feature (for MoreLoot, both the extra loot and the extra gold) so nothing is doubled.

## Mod menu

Click **Mods** in the top-right corner of the main menu, or press **F9** at any time, including mid-run. (Not F8: that key opens the game's own bug-report form, which sends a report to the game's developers.) At the top are two **presets**: **Vanilla** (everything as in the normal game) and **Dad mode** (everything generous: 4x loot and gold, the Crafter Enchantress, bigger bags, more Fate and Supplies, 12-hour camps, more choices and the damage previews on health bars; the XP and solo boosts stay off). One click sets every tab; **Undo** puts back what you had, and you can still change any setting afterwards. Below them, the menu has four tabs: Quality of Life, Loot, XP and Solo. Each feature has an on/off switch, and the numbers are set with sliders and +/- buttons. Changes apply immediately (loot changes from the next reward screen) and are saved automatically, so you don't need to restart the game. Each tab has a **Set to Default (vanilla settings)** button that puts its features back to how the unmodded game plays.

**Quality of Life** (scrolled down; above this are the camp, skill redraw, inventory and mass salvage settings)

![The Quality of Life tab: the Supplies limit, the Enchantress mode (Vanilla, Pick 1 of 3 or Crafter) with the Crafter price, the game-style panel switch, the socket crafter, the combat health bar previews and the gamble vendor's reroll price](docs/screenshots/menu-quality-of-life.png)

**Loot**

![The Loot tab: the main loot level set to Dad mode (4x), a loot level for each fight type, the gold multiplier, the reward screen options and 5 pick-an-item choices](docs/screenshots/menu-loot.png)

**XP**

![The XP tab: the XP multiplier switch and slider](docs/screenshots/menu-xp.png)

**Solo**

![The Solo tab: extra Action Points and extra cards drawn per turn in solo Realm mode](docs/screenshots/menu-solo.png)

## Features

### 1. Quality of Life
- **Rote Mastery at every camp.** The Rote Mastery activity (raise one skill's rank by 1) normally appears only at Campsite nodes. With this mod it's also offered at quick camps, the 5-hour camps you can set up anywhere. As in vanilla, it appears once your heroes' average character level is 3.
- **Rote Mastery exhaustion.** Choose how much Exhaustion Rote Mastery costs, from 0 to 5 (vanilla 3). This applies at every camp, and the activity's description shows the number you set.
- **Gold redraws.** When you pick a new skill, you normally get 2 redraws at 1 Fate each. After those, the Redraw button keeps working for gold: 50 by default, adjustable from 50 to 1,000. You get 3 gold redraws per skill pick by default (up to 20, or unlimited). In **Dad mode** they're unlimited, as long as you have the gold.
- **Bigger inventory and stash.** Raise how much you can carry from the vanilla 200 to 300, 400, 500, 1,000, 2,000 or 5,000 items, and the town stash from 300 to 500, 1,000, 2,000 or 5,000. This applies in both Campaign and Realm mode.
- **Select All in the stash.** Two buttons at the top of the town stash screen select every item shown on the inventory or the stash side (click again to clear). Then press the game's **Transfer** button as usual. Equipped, key and currency items are never selected.
- **Mass salvage at the blacksmith.** On the blacksmith's Salvage screen, a Mass salvage window opens under the blacksmith's service tabs (drag it anywhere). Pick any mix of rarities (**Common** grey, **Magic** green, **Rare** blue) and tiers (**T1** to **T5**). An item goes when both its rarity and its tier are picked, so Common + T1 means "all grey T1 items". Picking only rarities means every tier, and only tiers means every rarity. A separate button salvages **everything marked as junk**. Every button shows how many items it would take. A confirmation window then shows the items as pictures (rarity-coloured frame, tier in the corner) and the materials you get, also as pictures. Hover over an item to read its full description (affixes, sockets, what it salvages into) for a last check, and click an item to keep it out of the salvage. Nothing happens until you confirm. **Keep items with filled sockets** is ticked by default: items with a rune or skill socketed are left alone, because salvaging destroys whatever is socketed. Legendary items and loose runes are never mass-salvaged (unless you marked them as junk), and equipped items and the stash are never touched. The salvage itself is the game's own, so materials, artifact bonuses and achievements work as usual.
- **Longer quick camps.** Give quick camps up to 12 hours instead of 5, enough for Rote Mastery plus other activities. Campsites stay at 12 hours.
- **More skill choices.** Up to 2 extra cards to choose from when you learn or exchange a skill. Redraws keep the same number.
- **Higher Fate and Supplies limits.** Raise how much Fate (up to +10) and Supplies (up to +50) you can hold, so pickups aren't wasted at the cap.

  ![The game's top bar showing Supplies 75/75 and Fate 4/13 with the +50 Supplies and +10 Fate limits](docs/screenshots/fate-supplies-caps.png)
- **Flat gamble reroll price.** The gamble vendor's reroll normally costs 25 gold and grows 4x each time (25, 100, 400, 1,600…). Set one fixed price instead (25 to 1,000).
- **Enchantress modes.** Choose how the Enchantress works (F9 menu, Quality of Life tab). A panel appears beside her while an item is on her table. The item's tier never changes in any mode.

  | Mode | Enchant | Refine / values | Price |
  |---|---|---|---|
  | **Vanilla** | One random affix | Refine Legendary rerolls every value (can go down) | The game's |
  | **Pick 1 of 3** (default) | 3 random affixes, you choose one. Pay to reroll the 3; rerolls never repeat an affix until you've seen every one the item can get | Refine Legendary only raises values: each keeps the better of its old and new roll | The game's; rerolls 1x–4x the enchant price |
  | **Crafter** | Choose any affix the item can have, up to 2 prefixes + 2 suffixes. It starts at the tier's base value. Remove single affixes | Forge any value +1 at a time, up to the best roll for the item's tier | The game's prices x2 (adjustable up to x4) |

  **Augment in Crafter mode.** Pick the bonus (the slot's augment list, such as Talents, or an extra prefix), then either pick the downside you accept or take none. With a downside it costs the game's price (20 gold + 3 Augur's Orbs); with no downside it costs the game's price x the Crafter multiplier x 2 (4x by default). The downside's size rolls in its range as in the game; the bonus starts at its base value and can be forged up. As in the game, a new augment replaces the old one. In the other modes Augment is the game's own (50% chance of a downside).

  A new affix in Crafter mode starts at the base value for the item's tier (for example, *Start battles with X Critical* starts at 1 on a T1 item and 3 on a T3 item), and you forge it +1 at a time up to the best roll for that tier (4 at T1, 8 at T3). Forging has no game price to copy, so it costs 10 gold + 1 Rare Crystal per +1 (50 gold + 1 Soul Spark on legendaries), times the Crafter multiplier. Greatswords get two-handed weapon affixes in the mod's modes (the game gives them belt prefixes by mistake).
- **Preview and Options windows.** Next to the Enchantress and the socket crafter, two windows open:
  - **Preview** shows the item as it will be with everything you've planned: new lines, changed values (e.g. `4 → 6`) and removed lines are marked, and you can forge (+1 / Max) or remove lines right there. The planned changes, the total price (and what you have) and **Confirm** sit at the bottom. Nothing is spent until you confirm; × takes any single change back.
  - **Options** lists what you can add, in tabs (Prefixes / Suffixes / Augment, the 3 choices, or sockets). Your current choice is highlighted, and once a slot is full the other options are greyed out until you take a choice back, so it's always clear what you can still pick.
  - Augment downsides are rolled when you pick them, so the preview is exactly what you get. Pick 1 of 3 rerolls are paid right away, and Refine Legendary runs from the game's own Craft button.
  - The Preview sits right next to the Options window, tops lined up; both windows can be dragged.
- **Game-style panels.** The windows use the game's own frame and socket icons, borrowed from the running game (nothing is copied into the mod). Turn it off in the menu for the mod's plain look.
- **Socket crafter: choose your sockets.** The game's "Make 1 socket Red/Green/Blue/White" recolours a *random* rune socket, so on items with 2–3 sockets it often hits the wrong one. With this on, a panel beside the socket crafter lets you pick the socket. You can also **add sockets one at a time, up to 3 on any item** (rings and amulets normally get 1): a rune socket in the colour you choose, or a skill socket of the type you choose (on items that can have skill sockets; up to 2 on two-handed items and body armour, otherwise 1). Prices are the game's own (Roll Sockets for adding, the recolour crafts for colours) times a multiplier, 2x by default; each added socket costs more than the last. The game's own Roll buttons still work as before. 3 is the most sockets the item card can show, so the mod never goes past it.
- **Incoming damage overlay.** On your turn in a fight, the part of each hero's health bar that the enemies' shown intents will take away before that hero's next turn is darkened and pulses (only enemies that come before the hero in the turn order count), with small gold notches on the bar's edges where the hero's health will end up. It sits just before the game's own mark for Burn, Poison and other damage-over-time at the end of the bar. When the attacks would kill the hero, a skull and crossbones appears to the left of the bar (left of the Guard shield, if shown) and the bar gets a pulsing red frame; both turn orange when it's the damage-over-time at the start of the hero's next turn that would finish them. It counts Guard (including Accurate attacks and Armor), resistances, Piercing, Tough, Avert and Invulnerable, the way the game applies them when a hit lands. Hover a health bar for the numbers and the damage from each enemy. Concealed intents stay hidden. It only reads the game; it never changes a fight. It follows the enemies' current intents, which can change when you move or act. It is worked out again right after each card you play, when the game has the enemies pick their intents again.
- **Damage preview on enemies.** While you aim a damage card, each unit it would hit gets the same darkened segment on its health bar for the health it would lose, with the skull and red frame when the card would kill it. Unlike the game's own number over the target, it counts the target's Guard (and Armor) as well as resistances, Piercing, Tough, Avert and Invulnerable. Hover the bar for the numbers.
- Selling all your junk at once is already in the game: at a vendor's Sell tab, switch on the **Junk** filter and press Sell.

### 2. Loot levels

| Level | What you get |
|---|---|
| **Vanilla** (1x) | The normal game |
| **Normal** (2x) | Extra items, runes, consumables, attuned gems and tomes from fights; one extra reward from each chest, rack and cache; 2x gold |
| **Lots** (3x) | Extra rewards rolled twice; 3x gold |
| **DadMode** (4x) | Extra rewards rolled three times; 4x gold; unlimited gold redraws |

Set one main loot level, then optionally give each fight type its own: normal battles, elites, big battles, bosses, Realm bosses, raids, and chests & caches. For example, keep normal battles at 2x and set bosses to 4x. Gold follows each fight's level.

One round of extra rewards per fight:

| Fight | Extra rewards |
|---|---|
| Normal battle | 2 common items and 1 item suited to your party; 20% tier 1 rune; 30% consumable |
| Elite | 1 common item and 2 party items; 60% tier 1 rune; 60% uncommon consumable |
| Big battle | 1 pick-an-item and 1 party item; a rune (60% tier 2, 30% tier 1); 60% uncommon consumable; 25% attuned gem; 20% tome |
| Boss / Realm boss | 1 pick-an-item from all items, a tier 2 rune and a party item; 50% attuned gem; 30% tome |
| Raid | 1 tier 2 rune and 1 party item |

**Reward screen extras.** "Pick an item" rewards can offer 4 or 5 items to choose from instead of 3. **Take All** can always be available: the game normally hides it until every "pick an item" reward is opened, and with this on each unopened one gives a random item.

**No more lost loot.** The reward screen only has room for 8 rewards. In the base game, anything beyond 8 silently disappears. With this mod those rewards go to your inventory, and a popup shows what you got. On Lots and DadMode many fights give more than 8 rewards, so expect the popup often. The game's own rewards (including map boons, artifact bonuses and trap rewards) are always shown first. Extra loot only fills the slots that are left, so it never takes a slot from them.

### 3. XP (off by default)
Multiply all XP gained. The default is 1.5x (+50%) once you switch it on.

### 4. Solo Realm mode (off by default)
In solo Realm mode your hero gets +1 Action Point and +1 card draw each turn. Both amounts are adjustable.

## Settings

The easiest way to change settings is the in-game mod menu. The menu saves to `BepInEx\config\gordianquest.qol.cfg`, which you can also edit in a text editor while the game is closed. Every option is explained in the file.

| Section | Setting | Default |
|---|---|---|
| 0. Mod Menu | `Hotkey` | F9 (older versions used F8, which clashed with the game's bug reporter; it's moved to F9 automatically) |
| | `ShowButtonOnMainMenu` | true |
| 1. Quality of Life | `RoteMasteryAtQuickCamps` | true |
| | `RoteMasteryExhaustion` (0–5) | 3 |
| | `GoldRedrawsEnabled` | true |
| | `GoldRedrawCost` (50 to 1000) | 50 |
| | `MaxGoldRedraws` (0 to 20; 0 = unlimited; DadMode is always unlimited) | 3 |
| | `InventoryLimit` (200 / 300 / 400 / 500 / 1000 / 2000 / 5000) | 200 |
| | `StashLimit` (300 / 500 / 1000 / 2000 / 5000) | 300 |
| | `StashSelectAllButtons` | true |
| | `MassSalvage` | true |
| | `MassSalvageIncludeFilledSockets` (also salvage items with a rune or skill socketed) | false |
| | `QuickCampHours` (5 to 12) | 5 |
| | `ExtraSkillChoices` (0 to 2) | 0 |
| | `ExtraFateCap` (0 to 10) / `ExtraSuppliesCap` (0 to 50) | 0 / 0 |
| | `GambleFlatRerollCost` / `GambleRerollCost` (25 to 1000) | false / 25 |
| | `EnchantressMode` (Vanilla / PickOneOfThree / Crafter) | PickOneOfThree |
| | `EnchantRerollCostMultiplier` (1 to 4) / `CrafterCostMultiplier` (2 to 4) | 1 / 2 |
| | `SocketCrafterChoose` / `SocketCostMultiplier` (1 to 4) | true / 2 |
| | `CraftingPanelGameArt` | true |
| | `IncomingDamageOverlay` | true |
| | `DamagePreviewOnEnemies` | true |
| 2. Loot | `Enabled` | true |
| | `LootLevel` (Vanilla / Normal / Lots / DadMode) | Normal |
| | `GoldMultiplier` (0 = follow each fight's loot level, or 1 to 10) | 0 |
| | `Level_NormalBattle`, `Level_Elite`, `Level_BigBattle`, `Level_Boss`, `Level_RealmBoss`, `Level_Raid`, `Level_Exploration` (Default / Vanilla / Normal / Lots / DadMode) | Default |
| | `OverflowFix` | true |
| | `OverflowPopup` | true |
| | `PickAnItemChoices` (3 to 5) | 3 |
| | `TakeAllAlwaysAvailable` | true |
| 3. XP | `Enabled` | false |
| | `Multiplier` (0.1 to 10) | 1.5 |
| 4. Solo Realm Mode | `Enabled` | false |
| | `BonusActionPoints` / `BonusCardDraw` (0 to 5 each) | 1 / 1 |

## Stability

GordianQoL is built so that a problem in the mod can't take the game down with it:

- **At startup**, each feature checks that every part of the game it uses is there. A feature that doesn't fit your game version isn't switched on at all, and nothing of it is left half installed.
- **While you play**, if something unexpected goes wrong in one of the mod's changes, that action happens exactly as in the unmodded game. For example, you get a reward screen without the extra loot, or a skill draw without a gold redraw. The mod works out each change first and applies it all at once, so an error never leaves something half done. A gold redraw is paid before the cards are redrawn, so an error can never give a free redraw or charge you twice.
- **After 3 errors**, a feature switches itself off until you restart the game. The mod menu shows which features are off and why, and `BepInEx\LogOutput.log` has the details.
- **If the mod menu itself fails**, it closes and the game's own buttons work again. After 3 errors it stays off until you restart. Your settings still apply, and you can change them in the .cfg file.

## Compatibility

- One DLL for all PC versions. Tested with Gordian Quest **1.3.7** (GOG, Unity 2021.3.6) and **1.4.3** (Steam, Unity 2021.3.28), on Windows and on Linux through Proton/Wine. At startup the mod writes the game version it found to `BepInEx\LogOutput.log` (`Game version: ...`), and the mod menu shows it next to the mod's version.
- On any other game version, each feature first checks that everything it needs is there. A feature that doesn't fit turns itself off and writes a warning to `BepInEx\LogOutput.log`. The other features and the game itself are unaffected.
- The DLL works with both the 32-bit and the 64-bit version of BepInEx; install the BepInEx that matches your game (see [Which zip?](#install)).
- If you uninstall the mod while holding more items than the vanilla limits, nothing is deleted. You just can't buy items or take things out of the stash until you're back under 200 items carried or 300 stored.
- PC only. Mobile and console versions can't load mods.
- **Crash report when quitting:** with BepInEx installed, the game may show or log a crash at the very moment it closes. This is a known BepInEx issue that happens even with no plugins at all ([BepInEx #398](https://github.com/BepInEx/BepInEx/issues/398), [#290](https://github.com/BepInEx/BepInEx/issues/290)). It happens during shutdown, after the game has saved, so your progress isn't affected.

## Uninstall

Delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` and the `BepInEx` folder from the game folder. If you use other BepInEx mods, keep those and delete just `BepInEx\plugins\GordianQoL.dll` (and `BepInEx\config\gordianquest.qol.cfg` if you like).

## Building from source

Most players don't need this: the [Releases](https://github.com/B-Man-AltF4/GordianQoL/releases/latest) page has the ready-made download. To build it yourself, you need the game installed with the mod (see [Install](#install)), because the build uses the game's and BepInEx's DLLs.

### On Windows (PowerShell)

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) (version 6 or newer). It includes the C# compiler the script uses.
2. Download this repository: the green **Code** button → **Download ZIP**, then extract it anywhere.
3. Open PowerShell in the extracted folder: in File Explorer, open the folder, click the address bar, type `powershell` and press Enter.
4. Run the build, with your own game folder:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1 -GameDir "C:\GOG Games\Gordian Quest"
   ```

   This creates `bin\GordianQoL.dll`. To also copy it into the game's `BepInEx\plugins` folder, close the game and add `-Install` to the end of the command.

`-ExecutionPolicy Bypass` lets Windows run a script you downloaded, for this one command only; it doesn't change any settings. If the game folder path has spaces, keep the quotes around it.

### On Linux

You need Mono's C# compiler (`csc`, part of the `mono` package).

```sh
GQ_DIR="/path/to/Gordian Quest" ./build.sh           # builds bin/GordianQoL.dll
GQ_DIR="/path/to/Gordian Quest" ./build.sh check     # builds it and test-applies every feature to each game copy found
GQ_DIR="/path/to/Gordian Quest" ./build.sh install   # builds it and copies it into BepInEx/plugins of each game copy found
GQ_DIR="/path/to/Gordian Quest" ./build.sh release   # builds it and packages the download zips into release/<version>/
```

`release` makes the two download zips (32-bit and 64-bit), each with BepInEx 5.4.23.5, the DLL in `BepInEx/plugins`, a read-me and the third-party licenses (`third-party/`), plus `SHA256SUMS.txt`. It downloads the official BepInEx zips once (into `release/cache/`) and stops if their SHA-256 doesn't match the pinned value. The zips are deterministic too: building the same source again gives byte-identical zips.

`check` and `install` work on every copy of the game they find: `GQ_DIR`, the Steam copy in each Steam library, and any extra folders you list in `GQ_DIRS` (separated by `:`). `check` runs `tools/PatchCheck.cs` with Mono outside the game: it runs the mod's startup check and really applies every patch to that game version, so a build can be checked against both the GOG and the Steam version without playing. It can't test what happens in play.

The script compiles against the game's own DLLs (`GordianQuest_Data/Managed`) and BepInEx's (`BepInEx/core`). Those DLLs aren't included in this repository. If you keep the repository in `<game folder>/mods-src/GordianQoL`, you can leave out `GQ_DIR` (or `-GameDir` on Windows). On Linux, a game that's already running keeps the old version until you restart it.

Both scripts build deterministically, so the same compiler and game files always produce the same DLL. The release DLLs are built with Mono's C# compiler 3.9. Building with a different compiler, such as the one in the .NET SDK, gives a DLL that works the same but has a different SHA-256 hash.

## Credits

The loot rates, XP boost and solo bonus are based on **MoreLoot, XPMod and SoloMod** by Kristoff_Victorson, which grew out of **Loot Amplifier** by nikkey2x2 (r/GordianQuest). GordianQoL is an independent rewrite.

GordianQoL is a fan-made mod. It isn't affiliated with or endorsed by the makers of Gordian Quest.

## License

MIT. See [LICENSE](LICENSE).
