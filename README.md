How It works

Using this mod, when launching the game...
PeacockPatcher.exe and Peacock's Server Console will stay in the background,
which means they're gone for a smooth alt-tab experience.
you could still find them with task manager.
Both were supported configuration for hiding options.

This launcher also monitor "Is the game running?",
and automatically close PeacockPatcher.exe and Peacock's Server Console when closing the game.
Also configurable to turn this one off.
PS. if HidePeacock is On and this option is Off, you'll have to maunally close Peacock via task manager. you have been warned.

Information
This mod files contains:
.bat files x2
.cmdfiles x1
.vbs files x4
.ini files x1
.lnk files x1

The IsGameRunning.bat files will close the following program:
PeacockPatcher.exe
Node.exe (This is the program what Peacock Server end up to be)
Cmd.exe (This is what Peacock Server starts and launcher using)

How to Install
﻿
1. Download the mod and extract into Hitman 3 Installation directory.
(eg: C:\Program Files (x86)\Steam\steamapps\common\HITMAN 3)

2. Put "HidePeacockPatcher.vbs" & "HidePeacockServer.vbs" into where "PeacockPatcher.exe"is.
(eg: C:\Program Files (x86)\Steam\steamapps\common\HITMAN 3\Peacock)

3. Open Config.ini and setup for your Hitman 3 directory and Peacock.

The shortcut file provided by the mod, may not suitable for your setup, Please do the following...

4. Create a shortcut using "HideLauncher.vbs"
If you want the launcher console Visible use "SimpleHitmanLauncher.bat" instead.

5. Rename the shortcut as "SimpleHitmanLauncher.lnk"

For Steam Users:

6. Go to your Steam Library > HITMAN WoA > Manage > Properties > General > Launch Options
Add the following command.
For example:
﻿﻿"C:\Program Files (x86)\Steam\steamapps\common\HITMAN 3\SimpleHitmanLauncher.lnk" %command%

This command overwrites Steam launch options, skipping IOI launcher.
Launching the game through Steam library or shortcut provided by Steam, will take this into account.

Done! Simple!