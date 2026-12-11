# GordianQoL — Quality of Life mod for Gordian Quest

One DLL with its own in-game settings menu. It adds quality-of-life changes, adjustable loot levels (up to "Dad mode"), and optional XP and solo boosts. It works with existing saves, and every feature can be switched on or off.

**[Download the latest version](https://github.com/B-Man-AltF4/GordianQoL/releases/latest)** · [Install on Windows](#install-on-windows) · [Mod menu](#mod-menu) · [Features](#features)

## Install on Windows

GordianQoL is a plugin for [BepInEx 5](https://github.com/BepInEx/BepInEx), a mod loader for Unity games. You install BepInEx once, then add GordianQoL.

1. **Open your game folder**, the one that contains `GordianQuest.exe`.
   - Steam: right-click Gordian Quest → **Manage** → **Browse local files**.
   - GOG Galaxy: open the game → the settings icon next to **Play** → **Manage installation** → **Show folder**.
2. **Install BepInEx 5.** From the [BepInEx 5.4.23.5 release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5), download:
   - `BepInEx_win_x86_5.4.23.5.zip` if your game folder has `UnityCrashHandler32.exe` (the GOG version does), or
   - `BepInEx_win_x64_5.4.23.5.zip` if it has `UnityCrashHandler64.exe`.

   Extract it into the game folder. You should now have a `BepInEx` folder and `winhttp.dll` next to `GordianQuest.exe`.
3. **Download GordianQoL.** From the [latest release](https://github.com/B-Man-AltF4/GordianQoL/releases/latest), download `GordianQoL-<version>.zip`. It's a good idea to [check the download](#check-the-download) before using it.
4. **Install GordianQoL.** Extract the zip into the same game folder, so that you end up with `BepInEx\plugins\GordianQoL.dll`.
5. **Start the game.** Click **Mods** in the top-right corner of the main menu, or press **F8** at any time.

   ![The Mods button in the top-right corner of the Gordian Quest main menu](docs/screenshots/main-menu-mods-button.png)

To **update**, close the game and extract the new zip over the old one. Your settings are kept.

### Check the download

Each release lists the SHA-256 hash of every file, and the hashes are also in the release's `SHA256SUMS.txt`. To check your download on Windows, open PowerShell in the folder you downloaded it to and run:

```powershell
Get-FileHash .\GordianQoL-*.zip -Algorithm SHA256
```

The `Hash` it prints must match the one on the release page. If it doesn't, don't use the file; download it again.

### Install on Linux or Steam Deck

Follow the same steps, then tell Wine or Proton to load BepInEx's `winhttp.dll`:

- **Steam (Proton):** set the game's launch options to `WINEDLLOVERRIDES="winhttp=n,b" %command%`
- **Lutris:** Configure → Runner options → DLL overrides → add `winhttp` = `n,b`

To check a download, run `sha256sum -c --ignore-missing SHA256SUMS.txt` in the folder you downloaded the files to.

### Coming from MoreLoot, XPMod or SoloMod?

Remove those DLLs. GordianQoL includes all three. If it finds one of them still installed, it turns off its own version of that feature (for MoreLoot, both the extra loot and the extra gold) so nothing is doubled.

## Mod menu

Click **Mods** in the top-right corner of the main menu, or press **F8** at any time, including mid-run. The menu has four tabs: Quality of Life, Loot, XP and Solo. Each feature has an on/off switch, and the numbers are set with sliders and +/- buttons. Changes apply immediately (loot changes from the next reward screen) and are saved automatically, so you don't need to restart the game. Each tab has a **Set to Default (vanilla settings)** button that puts its features back to how the unmodded game plays.

**Quality of Life**

![The Quality of Life tab: Rote Mastery at every camp and its exhaustion, gold redraws with their cost and limit, and the inventory and stash limits](docs/screenshots/menu-quality-of-life.png)

**Loot**

![The Loot tab: the main loot level, a loot level for each fight type, the gold multiplier, and the reward screen options](docs/screenshots/menu-loot.png)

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

**No more lost loot.** The reward screen only has room for 8 rewards. In the base game, anything beyond 8 silently disappears. With this mod those rewards go to your inventory, and a popup shows what you got. On Lots and DadMode many fights give more than 8 rewards, so expect the popup often. The game's own rewards (including map boons, artifact bonuses and trap rewards) are always shown first. Extra loot only fills the slots that are left, so it never takes a slot from them.

### 3. XP (off by default)
Multiply all XP gained. The default is 1.5x (+50%) once you switch it on.

### 4. Solo Realm mode (off by default)
In solo Realm mode your hero gets +1 Action Point and +1 card draw each turn. Both amounts are adjustable.

## Settings

The easiest way to change settings is the in-game mod menu. The menu saves to `BepInEx\config\gordianquest.qol.cfg`, which you can also edit in a text editor while the game is closed. Every option is explained in the file.

| Section | Setting | Default |
|---|---|---|
| 0. Mod Menu | `Hotkey` | F8 |
| | `ShowButtonOnMainMenu` | true |
| 1. Quality of Life | `RoteMasteryAtQuickCamps` | true |
| | `RoteMasteryExhaustion` (0–5) | 3 |
| | `GoldRedrawsEnabled` | true |
| | `GoldRedrawCost` (50 to 1000) | 50 |
| | `MaxGoldRedraws` (0 to 20; 0 = unlimited; DadMode is always unlimited) | 3 |
| | `InventoryLimit` (200 / 300 / 400 / 500 / 1000 / 2000 / 5000) | 200 |
| | `StashLimit` (300 / 500 / 1000 / 2000 / 5000) | 300 |
| 2. Loot | `Enabled` | true |
| | `LootLevel` (Vanilla / Normal / Lots / DadMode) | Normal |
| | `GoldMultiplier` (0 = follow each fight's loot level, or 1 to 10) | 0 |
| | `Level_NormalBattle`, `Level_Elite`, `Level_BigBattle`, `Level_Boss`, `Level_RealmBoss`, `Level_Raid`, `Level_Exploration` (Default / Vanilla / Normal / Lots / DadMode) | Default |
| | `OverflowFix` | true |
| | `OverflowPopup` | true |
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

- Built against Gordian Quest 1.3.7 (Unity 2021.3). If a different game version is missing something a feature needs, that feature turns itself off and writes a warning to `BepInEx\LogOutput.log`. The other features and the game itself are unaffected.
- The DLL works with both the 32-bit and the 64-bit version of BepInEx; install the BepInEx that matches your game (see step 2 of the install).
- If you uninstall the mod while holding more items than the vanilla limits, nothing is deleted. You just can't buy items or take things out of the stash until you're back under 200 items carried or 300 stored.
- PC only. Mobile and console versions can't load mods.

## Uninstall

Delete `BepInEx\plugins\GordianQoL.dll` (and `BepInEx\config\gordianquest.qol.cfg` if you like).

## Building from source

Most players don't need this: the [Releases](https://github.com/B-Man-AltF4/GordianQoL/releases/latest) page has the ready-made DLL. To build it yourself, you need the game installed with BepInEx 5 (see [Install on Windows](#install-on-windows)).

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
GQ_DIR="/path/to/Gordian Quest" ./build.sh install   # builds it and copies it into the game's BepInEx/plugins
```

The script compiles against the game's own DLLs (`GordianQuest_Data/Managed`) and BepInEx's (`BepInEx/core`). Those DLLs aren't included in this repository. If you keep the repository in `<game folder>/mods-src/GordianQoL`, you can leave out `GQ_DIR` (or `-GameDir` on Windows). On Linux, a game that's already running keeps the old version until you restart it.

Both scripts build deterministically, so the same compiler and game files always produce the same DLL. The release DLLs are built with Mono's C# compiler 3.9. Building with a different compiler, such as the one in the .NET SDK, gives a DLL that works the same but has a different SHA-256 hash.

## Credits

The loot rates, XP boost and solo bonus are based on **MoreLoot, XPMod and SoloMod** by Kristoff_Victorson, which grew out of **Loot Amplifier** by nikkey2x2 (r/GordianQuest). GordianQoL is an independent rewrite.

GordianQoL is a fan-made mod. It isn't affiliated with or endorsed by the makers of Gordian Quest.

## License

MIT. See [LICENSE](LICENSE).
