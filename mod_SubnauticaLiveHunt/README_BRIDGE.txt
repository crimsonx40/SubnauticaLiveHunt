Live Hunt for Subnautica (v1.1.1) — BepInEx 5 Live Telemetry Bridge
===================================================================
Copyright (c) 2026 Crimson Gaming — All Rights Reserved (Free for Personal Use Only).

1-CLICK INSTALL (NO .NET SDK REQUIRED)
--------------------------------------
Just double-click Install-SubnauticaBridge.bat in the root folder!
It automatically:
  1. Locates your Subnautica install (Steam registry + libraryfolders.vdf, Epic Games
     manifests, Xbox app / Microsoft Store such as C:\XboxGames\Subnautica\Content),
     or asks you to paste the folder if it cannot be auto-detected
  2. Downloads and installs official BepInEx 5.4.23.2 (x64) if not already installed
  3. Compiles LiveHuntSubnauticaBridge.cs on YOUR PC with the built-in Windows C#
     compiler (C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe) against your
     own BepInEx\core\BepInEx.dll and Subnautica_Data\Managed UnityEngine DLLs, and
     writes it to BepInEx\plugins\LiveHuntSubnauticaBridge\LiveHuntSubnauticaBridge.dll.
     If compiling is unavailable or fails, it prints the compiler output and falls
     back to the included pre-compiled LiveHuntSubnauticaBridge.dll.
  4. Tells you to restart Subnautica and load your save.

v1.1.1 FIXES
-----------
- Pause-menu detection now only uses IngameMenu.selected (IngameMenu.main stays
  active/enabled while swimming, which previously flagged "in menu").
- Stale WaitScreen / uGUI loading flags no longer lock the bridge in "loading"
  once Player.main is alive in-world.
- telemetry.json is written as soon as the plugin wakes (inWorld: false on the
  main menu) and refreshed every ~150 ms, with a heartbeat fallback if a tick fails.

WHAT IT DOES
------------
- Writes atomic live telemetry every ~150 ms to:
  %LOCALAPPDATA%\SubnauticaLiveHunt\telemetry.json
- Reports live diver coordinates (X, Y, Z), depth in meters, compass heading, biome name,
  and in-world/menu/loading/PDA/scanner/cinematic/danger state flags.
- Universally auto-checks pins when blueprints, fragments, items, PDAs, or story goals are collected.
- Full C# source (LiveHuntSubnauticaBridge.cs) is included for complete transparency.

TROUBLESHOOTING
---------------
If the overlay still shows BRIDGE: WAITING after restarting Subnautica and loading a
save, check BepInEx\LogOutput.log in your Subnautica folder for
"Live Hunt Subnautica Bridge v1.1.1 initialized".
