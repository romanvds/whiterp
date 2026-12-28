# WhiteRP

An open source roleplay gamemode for [s&box](https://sbox.game), in the spirit of DarkRP.
Jobs, prices, entities, doors, laws, ranks, tools and every text are plain files that you can open, change and share.

WhiteRP is built on the Sandbox gamemode by Facepunch and is released under the MIT License.

## Features

- 12 jobs with salaries, votes, slots and outfits
- Doors to buy, share, lock, lockpick and ram, including on maps whose doors are only scenery
- Police: wanted notices, warrants, searches, arrests and jail
- A mayor with laws, law boards, lockdowns and lotteries
- Money printers, weapon crates, gun lab, drug lab, food and hunger
- Bag, hitman contracts, letters, cheques, away mode
- Keypads, door buttons and fading doors in the tool gun
- Ranks, admin commands, votes, agendas and group chats
- 11 languages: English, French, Spanish, Portuguese, German, Italian, Polish, Turkish, Russian, Arabic, Chinese
- Changes are reloaded in about two seconds, without a restart

![WhiteRP](presentation/screenshots/0_background.jpg)

## Play

Subscribe on the [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3864718015), then start WhiteRP from s&box.

## Host a server

You do not need this repository. Install the s&box dedicated server, then start it with:

```
sbox-server.exe +game playwhiterp.whiterp 3840731227 +hostname "My WhiteRP server"
```

`3840731227` is the Workshop number of the map, here RP Rockford. On first start, the server creates the `whiterpmodification` folder in `data/playwhiterp/whiterp`: everything you can change is there.

## Change the code

1. Install s&box from Steam.
2. Download this repository.
3. Open `whiterp.sbproj` with the s&box editor. The first time, it compiles the models and sounds: let it finish.
4. Press Play.

The default map, RP Rockford (`emrald.rockford`, credits: Statua), is downloaded by s&box.

To test with two players alone: press Play, press F8 to free the mouse, click the network icon, then "Join via new instance".

## Controls

| Key | Use |
|---|---|
| J | Main menu (F4 in DarkRP; s&box keeps F1 to F12) |
| K | Actions on the door or player you look at, otherwise on yourself |
| L | Lock or unlock a door |
| H | Help and list of commands |
| M | Large map: wheel to zoom, drag to move, right click for your marker |
| O / P | Vote yes / no |
| Q | Building menu |
| Tab | Players and admin actions |

## Make it yours

On first start, WhiteRP creates a folder named `whiterpmodification` in the data folder of the game. Everything you change goes there, and updates never overwrite it.

| Read | To learn |
|---|---|
| [docs/modding.md](docs/modding.md) | How to change jobs, prices, texts and maps, and write your own scripts |
| [docs/how-it-works.md](docs/how-it-works.md) | How the code is organised, for those who want to change the gamemode itself |

## Contributing

Bug reports and pull requests are welcome. Translations need native speakers: the texts are in `Assets/whiterpmodification/whiterp_language`.

## License

MIT, see [LICENSE](LICENSE). Sounds and map: see [THIRD_PARTY_NOTICES](THIRD_PARTY_NOTICES).
