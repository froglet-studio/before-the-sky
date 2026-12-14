Koto Engine: the Before the Sky project
=======================================

Open the editor from the Start menu: "Koto Engine".

This folder is your project. KotoSetup put it here:
  game\                     the game: scenes, scripts, test scenes. Yours to edit.
  engine\                   the engine source that building Game.exe compiles. KotoSetup replaces it on every update.
  Directory.*.props, global.json, .editorconfig   build settings for the above.

The editor itself lives in %LOCALAPPDATA%\Programs\Koto Engine and carries its own .NET runtime.

Updating: run the newer KotoSetup.exe. It keeps your game\ folder as it is, unless you tick
"Replace my Before the Sky project", which first moves yours to game-backup-<date>\ beside it.

Uninstalling (Settings > Apps > Koto Engine) removes the editor and leaves this folder.

Developers who want the whole repository (tests, the JS prototype, docs) clone
https://github.com/froglet-studio/before-the-sky instead; the installer is for using the engine.

The editor's log, when it was opened from the Start menu, is game\Library\editor.log.
