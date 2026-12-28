# Changing WhiteRP

You do not need to touch the code of the gamemode. Everything here is done in the `whiterpmodification` folder.

## Where the folder is

WhiteRP creates it on first start, on the machine that hosts the game:

- game hosted from s&box: `<s&box folder>/data/<org>/whiterp/whiterpmodification`
- dedicated server: `<server folder>/data/<org>/whiterp/whiterpmodification`

`<org>` is the organisation that published the gamemode, or `local` when you open the project yourself.
An existing folder is never overwritten. After an update, new settings use their default value until you add them.
The original files are in `Assets/whiterpmodification`.

## What is inside

| Folder | File | Content |
|---|---|---|
| `whiterp_config` | `settings.csx` | Money, doors, police, hunger, chat, colors... |
| | `disabled_defaults.csx` | Parts of WhiteRP to turn off |
| | `ranks.csx` | Ranks and their permissions |
| | `admins.server.csx` | Who is admin |
| | `maps.csx` | Doors, jail and spawns of each map |
| `whiterp_customthings` | `jobs.csx` | Jobs |
| | `entities.csx` | Printers, labs, tip jar, first aid kit |
| | `shipments.csx`, `ammo.csx`, `food.csx` | Things for sale |
| | `tools.csx` | Objects held in hand: keys, lockpick, batons, bag... |
| | `categories.csx`, `agendas.csx`, `groups.csx` | Menu sections, shared agendas, groups of jobs |
| `whiterp_language` | `en.csx`, `fr.csx`... | Every text, one file for each language |
| `whiterp_modules` | your files | Your own scripts |

The top of each file explains every line it accepts.

## How changes are applied

Save a file: it is reloaded in about two seconds, or with `/reload`.
If a file has a mistake, the console shows the file and the line, and the previous version stays active.

**Files are sent to the players.** Only files ending in `.server.csx` stay on the server. Never put a password or a private link in the others.

## Examples

### Become admin

In `whiterp_config/admins.server.csx`:

```csharp
WhiteRP.SetRank( "76561190000000001", "superadmin" );
```

Whoever hosts the game from their own s&box is superadmin automatically.

### Add a job

In `whiterp_customthings/jobs.csx`:

```csharp
WhiteRP.CreateJob( "Taxi driver", new RPJob
{
    Command = "taxi", Color = "#e0b13c", Icon = "local_taxi", Category = "Citizens",
    Description = "Drives people around the city.",
    Salary = 100, Max = 3
} );
```

Players take it in the menu or with `/taxi`.
Creating something with the same `Command` as an existing one replaces it.

### Change a price

In `whiterp_customthings/entities.csx`, change `Price` in the block of the entity.

### Change the language

In `whiterp_config/settings.csx`: `c.Language = "en";`
Available: `en`, `fr`, `es`, `pt`, `de`, `it`, `pl`, `tr`, `ru`, `ar`, `zh`. One language for the whole server.

For a new language, copy `en.csx` to `nl.csx` for example, translate the text on the right of each line and set `c.Language = "nl";`.
A missing line is shown in English. A text of your own is translated by adding a line: `["Taxi driver"] = "Taxichauffeur",`

### Add a command

In a new file of `whiterp_modules`:

```csharp
WhiteRP.AddChatCommand( "dice", "Roll a die", ( ply, args ) =>
{
    WhiteRP.Chat( WhiteRP.L( "{0} rolls a die and gets {1}.", ply.RPName, Game.Random.Int( 1, 6 ) ) );
} );
```

### React to an event

```csharp
WhiteRP.HookAdd( "PlayerSalary", "police_bonus", e =>
{
    if ( e.Job.Police ) e.Amount *= 2;
} );
```

The second text is a name of your choice, used by `WhiteRP.HookRemove`. `e.Cancel = true` stops actions that can be refused.

| About | Events |
|---|---|
| Players | `PlayerInitialSpawn` `PlayerSpawn` `PlayerDeath` `PlayerDisconnected` `PlayerSay` `PlayerAfk` `PlayerBack` |
| Jobs and money | `PlayerSalary` `PlayerCanChangeJob` `PlayerChangedJob` `PlayerCanBuy` `PlayerBought` `MoneyDropped` `PrinterPrinted` `ChequeWritten` |
| Police and mayor | `PlayerArrested` `PlayerUnArrested` `PlayerWanted` `PlayerUnWanted` `LockdownStarted` `LockdownEnded` |
| Doors | `DoorBought` `DoorSold` `KeypadOpened` `KeypadRefused` `KeypadCrack` `ButtonPressed` `SecretDoorOpened` `VaultCrack` `VaultOpened` |
| Objects | `PlayerCanStore` `LabUsed` `DrugTaken` `LetterWritten` `ToolUsed` |
| Hitman | `HitRequested` `HitAccepted` `HitCompleted` `HitFailed` |

### Add a tab to the menu

```csharp
WhiteRP.AddF4Tab( "Discord", "forum", panel =>
{
    panel.AddChild( new Sandbox.UI.Label { Text = "Join us!" } );
} );
```

## Functions you can use

| Function | Use |
|---|---|
| `WhiteRP.AddMoney( ply, amount )` | Gives money, or takes it with a negative amount |
| `WhiteRP.CanAfford( ply, amount )` | Whether the player has enough |
| `WhiteRP.ChangeJob( ply, "police", force )` | Changes the job |
| `WhiteRP.Notify( ply, text )`, `WhiteRP.NotifyAll( text )` | Message on screen |
| `WhiteRP.Chat( text )` | Message in the chat of everybody |
| `WhiteRP.StartVote( question, yes => { } )` | Asks everybody a question |
| `WhiteRP.StartWork( ply, label, seconds, done )` | Action with a progress bar, cancelled by moving |
| `WhiteRP.Body( ply )` | The player in the world, `null` when dead |
| `WhiteRP.TakeDrug( ply, seconds, speed, guard, tired )` | Effect of a drug |
| `WhiteRP.GiveTool( ply, "keys" )` | Gives a tool held in hand |
| `WhiteRP.PlaySound( file, position )` | Sound heard around a place |
| `WhiteRP.L( text, ... )` | Text in the language of the server |

The full list, with comments, is in `Code/WhiteRP/WhiteRP.cs`.

## Maps

Any map works. Its own doors can be bought right away.
On some maps doors are only scenery: list their models in `maps.csx` and WhiteRP turns them into real doors.

| In `maps.csx` | Use |
|---|---|
| `WorkshopId` | Number at the end of the Steam Workshop link of the map. s&box often gives it instead of the ident, so always set it |
| `RotatingDoors`, `SlidingDoors` | Scenery models that become doors |
| `Hide` | Map objects to hide |
| `Jail`, `Spawns` | Jail places, and where each job spawns |
| `DoorAreas` | A box: every door inside belongs to a group, such as Police |
| `Elevators` | Lifts of the scenery that really work: doors, buttons and floors |
| `Vaults` | Round vault doors. `Groups` open them with E, the others need the keypad cracker (`CrackTime` seconds) and the police hears about it (`Alarm`) |
| `MapMin`, `MapMax` | Two corners of the area shown on the mini-map and the large map |
| `MapHeight` | The city is photographed from this height: only what is below is shown |
| `MapPicture` | A ready-made picture instead of the photo, north up, exactly between `MapMin` and `MapMax` |

The four `Map` lines are optional: each computer takes a photo of the city by itself when the map is loaded.
The `MiniMap` and `BigMap` settings of `settings.csx` turn the maps on or off.
`MiniMapZoom` is the distance shown around the player; each player can then change the zoom in the help tab of the menu or below the large map.

`/pos` shows your position. In game, `/jailpos`, `/setspawn` and `/doorgroup` take priority over this file.

## Models

The model of an entity is its `Model` line. The WhiteRP models are in `Assets/models/whiterp`.
For an object held in hand, the origin of the model is the middle of the fist.
