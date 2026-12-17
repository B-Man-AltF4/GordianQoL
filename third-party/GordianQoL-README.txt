GordianQoL __VERSION__ for Gordian Quest  (__ARCH__ version)
=======================================================

One download for every PC version: GOG and Steam, Windows, and Linux / Steam Deck
(Proton or Wine). Tested with game builds 1.3.7 (GOG) and 1.4.3 (Steam).

INSTALL
  1. Open your Gordian Quest folder (the one with GordianQuest.exe).
       Steam:  right-click Gordian Quest > Manage > Browse local files
       GOG:    Gordian Quest > settings icon next to Play > Manage installation > Show folder
  2. Copy EVERYTHING from this zip into that folder (say yes if asked to replace files).
     You should now see winhttp.dll and a BepInEx folder next to GordianQuest.exe.
  3. Start the game. Click "Mods" in the top-right of the main menu, or press F9.

  Linux / Steam Deck only (the game runs through Proton or Wine there), also tell it to
  load winhttp.dll, or the game starts without the mod:
     Steam:   right-click the game > Properties > Launch Options:
                WINEDLLOVERRIDES="winhttp=n,b" %command%
     Lutris:  Configure > Runner options > DLL overrides > add winhttp = n,b
     Heroic:  game settings > environment variable WINEDLLOVERRIDES = winhttp=n,b

WRONG VERSION?
  This is the __ARCH__ download, for games whose folder contains __CRASHHANDLER__.
  If your folder has __OTHERHANDLER__ instead, use the __OTHERARCH__ download.
  (The GOG version of Gordian Quest is 32-bit.) If the Mods button doesn't appear, this is
  the usual reason.

UPDATE
  Close the game and copy the new zip's contents over the old ones. Your settings are kept.

UNINSTALL
  Delete winhttp.dll, doorstop_config.ini, .doorstop_version and the BepInEx folder.
  (Keep the BepInEx folder if you use other BepInEx mods; then delete just
   BepInEx/plugins/GordianQoL.dll.)

What's in this zip: the GordianQoL mod (BepInEx/plugins/GordianQoL.dll) and the BepInEx 5
mod loader it runs on, unmodified from its official release. Licenses and source links are
in BepInEx/licenses/. More help: https://github.com/B-Man-AltF4/GordianQoL
