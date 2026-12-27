# How WhiteRP works

This page is for those who want to change the gamemode itself. To change jobs, prices or texts, read [modding.md](modding.md) instead.

## The parts

| Folder | Content |
|---|---|
| `Code/WhiteRP` | The roleplay gamemode |
| `Code/WhiteRP/UI` | Its menus and screens (Razor) |
| `Assets/whiterpmodification` | The original configuration files, copied on first start |
| `Assets/models/whiterp`, `Assets/sounds/whiterp` | Its models and sounds |
| everything else | The Sandbox gamemode by Facepunch, with small changes |

## Who decides

The host decides everything. A player's client only shows the result and asks.

1. A player clicks a button or types a command.
2. The client sends the text of the command to the host, for example `/buy printer`.
3. `RPCommands` finds the command, and the rules check the job, the distance, the money and the rank.
4. The host changes the values. s&box sends them to the players.

Menus use the same commands as the chat, so each rule is written in one place.
A few actions have their own call to the host, such as pressing E on an object or typing on a keypad. They are checked there too.

Values marked `[Sync( SyncFlags.FromHost )]` can only be changed by the host. Secrets, such as the code of a keypad, are never sent to the players.

## The files

| File | Role |
|---|---|
| `WhiteRP.cs` | Everything a configuration file can call |
| `RPDefinitions.cs` | What a job, an entity, a tool or a rank is made of |
| `RPSettings.cs` | The settings and their default values |
| `RPFiles.cs` | Reads and reloads `whiterpmodification` |
| `RPLanguage.cs` | The English texts, and the choice of the language |
| `RPSystem.cs` | Start, players joining and leaving, salaries, hunger, saving |
| `RPProfile.cs` | What is saved for each player |
| `PlayerData.WhiteRP.cs` | The values of a player: money, job, rank... |
| `RPActions.cs` | The rules: money, jobs, arrests, healing, searches |
| `RPCommands.cs` | The chat commands |
| `RPAdmin.cs`, `RPVotes.cs`, `RPChat.cs` | Ranks, votes and questions, chat |
| `RPWorld.cs`, `RPWorld.Doors.cs` | The city: laws, lockdown, lottery, jail, doors |
| `RPMap.cs`, `RPLawBoard.cs` | Doors made from the scenery, law boards |
| `RPShop.cs`, `RPItems.cs` | Purchases, and objects placed in the city |
| `RPLab.cs`, `RPPaper.cs` | Labs and drugs, letters and cheques |
| `RPPocket.cs`, `RPHits.cs`, `RPAfk.cs` | Pocket, hitman contracts, away mode |
| `RPTools.cs`, `RPWork.cs` | Objects held in hand, actions with a progress bar |
| `RPBuildTools.cs` | Tool gun tools: keypad, door button, fading door |
| `RPKeypad.cs`, `RPDoorControl.cs`, `RPSecretDoor.cs` | The keypad, the button and the fading door |
| `RPTests.cs` | Automatic checks |

The names of the tool gun tools are in `Localization/<language>/tools.json`, because that menu follows the language of the game.

## Loading the configuration

`.csx` files are C# scripts. The host reads them all and s&box sends them to the players, except `.server.csx` files.

All the files are always loaded together, in one batch. Loading one more file on its own breaks the functions (`OnUse`, `HookAdd`...) of the files already loaded.
If a file fails, the others are loaded and its previous version is used.

## Texts

The English sentence, or a short name, is the key: `RPLanguage.Get( "printer_hot" )`.
To add a text, add it to `RPLanguage.Defaults`, then to the files of `Assets/whiterpmodification/whiterp_language`.

## Money that is held

The money of a cheque or a contract leaves the player at once, but it still counts in their save until someone receives it. If the server stops, nobody loses it. See `Hold` and `Unhold` in `RPActions.cs`.

## Automatic checks

Create an empty file `whiterp/autotest.txt` in the data folder of the gamemode, then start a server without players.
The result is in the console: `[WhiteRP-TEST] 174 passed, 0 failed`.
Remove the file afterwards: the checks change the money, the jobs and the laws of the running game.

## Things to know

- Models and sounds are compiled by the s&box editor. Open the project once after adding one.
- Changing the C# code while a game is running puts the names back to English until the next Play.
- The default sounds of Sandbox were removed because some may not be redistributed. Do not bring them back when you update from Sandbox.
- Some assets of Sandbox only exist in compiled form (`_c` files). They are listed at the end of `.gitignore` so that they stay in the repository.
