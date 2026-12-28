/// <summary>
/// Quick checks, only run if whiterp/autotest.txt exists in the data of the server.
/// </summary>
static class RPTests
{
	static int _ok, _failed;
	static readonly long[] Ids = { 1, 2, 3, 4 };

	static void Check( string name, bool result )
	{
		if ( result ) { _ok++; return; }
		_failed++;
		Log.Warning( $"[WhiteRP-TEST] FAILED: {name}" );
	}

	static PlayerData Fake( Scene scene, long id )
	{
		var ply = new GameObject( true, $"Test {id}" ).AddComponent<PlayerData>();
		RPSystem.Install( ply, id );
		return ply;
	}

	/// <summary>Runs a command without the speed limit.</summary>
	static void Run( PlayerData ply, string line )
	{
		ply.RPCommandBudget = 10;
		RPCommands.Run( ply, line );
	}

	public static void Run( Scene scene )
	{
		_ok = _failed = 0;
		foreach ( var id in Ids ) RPProfile.Delete( id );
		var world = RPWorld.Current;
		var file = $"{RPFiles.Root}/whiterp_modules/zz_test.csx";
		PlayerData a = Fake( scene, 1 ), b = Fake( scene, 2 ), c = Fake( scene, 4 );

		try
		{
			// Files
			Check( $"files without errors: {string.Join( " | ", RPFiles.Errors )}", RPFiles.Errors.Count == 0 );
			Check( "content loaded", WhiteRP.Jobs.Count() == 12 && WhiteRP.Shipments.Count() == 9 && WhiteRP.Entities.Count() == 7 && WhiteRP.Food.Count() == 3 && WhiteRP.Ammo.Count() == 4 && WhiteRP.Ranks.Count() == 4 );
			Check( "module command", WhiteRP.Commands.Any( x => x.Name == "dice" ) );
			Check( "Sandbox setting applied", !ServerSettings.AllowNoclip );

			FileSystem.Data.WriteAllText( file, "WhiteRP.CreateJob( \"Pilot\", new RPJob { Command = \"pilot\", Salary = 10 } );\nWhiteRP.HookAdd( \"PlayerSalary\", \"t\", e => { if ( e.Job.Command == \"pilot\" ) e.Amount = 999; } );\nWhiteRP.AddChatCommand( \"w\", \"replaced\", ( ply, args ) => { } );\npublic class TestComponent : Component { public int Value { get; set; } = 7; }\nWhiteRP.CreateEntity( \"Test item\", new RPEntity { Command = \"testitem\", Model = \"models/dev/box.vmdl\", Component = \"TestComponent\" } );\nWhiteRP.AddF4Tab( \"Test\", \"star\", panel => { panel.AddChild( new Sandbox.UI.Label { Text = \"ok\" } ); } );" );
			Check( $"new file loaded: {string.Join( " | ", RPFiles.Errors )}", RPFiles.Load() && WhiteRP.GetJob( "pilot" ) is not null && WhiteRP.Tabs.Count() == 1 );
			Check( "base command replaced", WhiteRP.Commands.Single( x => x.Name == "w" ).Help == "replaced" );
			RPActions.ChangeJob( a, WhiteRP.GetJob( "pilot" ), false, out _ );
			var before = a.RPMoney;
			RPActions.Pay( a );
			Check( "salary hook", a.RPMoney == before + 999 );
			var custom = RPShop.SpawnEntity( WhiteRP.Entities.Single( x => x.Command == "testitem" ), Vector3.Up * 5000, a );
			Check( "component written in a file", custom.IsValid() && custom.GameObject.Components.GetAll().Any( x => x.GetType().Name.Contains( "TestComponent" ) ) );
			custom?.Remove();

			FileSystem.Data.WriteAllText( file, "\nWhiteRP.CreateJob( \"Broken\", new RPJob { Whatever = 1 } );" );
			Check( "error reported with its line", !RPFiles.Load() && RPFiles.Errors.Any( x => x.Contains( "zz_test.csx" ) && x.Contains( "2," ) ) );
			Log.Info( $"[WhiteRP-TEST] example of an error: {RPFiles.Errors.FirstOrDefault()}" );
			Check( "the other files stay loaded", WhiteRP.GetJob( "police" ) is not null && WhiteRP.Jobs.Count( x => x.Command == "police" ) == 1 );

			FileSystem.Data.DeleteFile( file );
			Check( $"deleted file forgotten: {string.Join( " | ", RPFiles.Errors )}", RPFiles.Load() && WhiteRP.GetJob( "pilot" ) is null && WhiteRP.Commands.Single( x => x.Name == "w" ).Help != "replaced" );
			Check( "job gone = default job", a.RPJob.Command == "citizen" );
			a.RPMoney = 500;

			// Languages
			var phrases = $"{RPFiles.Root}/whiterp_modules/zz_langue.csx";
			var chosen = FileSystem.Data.ReadAllText( $"{RPFiles.Root}/{RPFiles.Settings}" );
			try
			{
				foreach ( var (code, word) in new Dictionary<string, string> { ["en"] = "Jobs", ["fr"] = "Métiers", ["es"] = "Trabajos", ["pt"] = "Trabalhos", ["de"] = "Jobs", ["it"] = "Lavori", ["pl"] = "Prace", ["tr"] = "Meslekler", ["ru"] = "Работы", ["ar"] = "الوظائف", ["zh"] = "职业" } )
				{
					FileSystem.Data.WriteAllText( $"{RPFiles.Root}/{RPFiles.Settings}", System.Text.RegularExpressions.Regex.Replace( chosen, "c\\.Language = \"\\w+\"", $"c.Language = \"{code}\"" ) );
					Check( $"language {code}: {RPLanguage.Get( "ui_jobs" )} {string.Join( " | ", RPFiles.Errors )}", RPFiles.Load() && RPLanguage.Get( "ui_jobs" ) == word );
				}
				Check( "name translated, identity kept", WhiteRP.GetJob( "mayor" ).Label == "市长" && WhiteRP.GetJob( "mayor" ).Name == "Mayor" );
				FileSystem.Data.WriteAllText( phrases, "WhiteRP.AddPhrase( \"ui_jobs\", \"Boulots\" );" );
				Check( "a single text changed", RPFiles.Load() && RPLanguage.Get( "ui_jobs" ) == "Boulots" );
				FileSystem.Data.WriteAllText( $"{RPFiles.Root}/{RPFiles.Settings}", chosen.Replace( "c.Language = \"fr\"", "c.Language = \"xx\"" ) );
				Check( "missing language reported", !RPFiles.Load() && RPFiles.Errors.Any( x => x.Contains( "xx.csx" ) ) && RPLanguage.Get( "in_jail" ) == "You are in jail." );
			}
			finally
			{
				FileSystem.Data.WriteAllText( $"{RPFiles.Root}/{RPFiles.Settings}", chosen );
				if ( FileSystem.Data.FileExists( phrases ) ) FileSystem.Data.DeleteFile( phrases );
				RPFiles.Load();
			}

			// The functions written in a file still work when other files are read after it
			a.RPMoney = b.RPMoney = 100;
			var jar = RPShop.SpawnEntity( WhiteRP.Entities.Single( x => x.Command == "tipjar" ), Vector3.Up * 5000, a );
			jar.TestUse( b );
			Check( "tip jar", a.RPMoney == 105 && b.RPMoney == 95 );
			jar.TestUse( a );
			Check( "no tip to yourself", a.RPMoney == 105 );
			b.RPMoney = 2;
			jar.TestUse( b );
			Check( "tip without money", a.RPMoney == 105 && b.RPMoney == 2 );
			jar.Remove();
			b.RPMoney = 500;
			a.RPMoney = 500;

			Check( "default laws translated", RPWorld.LawText( world.Laws[0] ) == RPLanguage.Get( "Do not attack other citizens." ) && RPWorld.LawText( world.Laws[0] ) != world.Laws[0] && RPWorld.LawText( "Interdit" ) == "Interdit" );
			var texts = WhiteRP.Jobs.Cast<RPDefinition>().Concat( WhiteRP.Entities ).Concat( WhiteRP.Categories ).Concat( WhiteRP.Food ).Concat( WhiteRP.Ammo ).Select( x => x.Name ).Concat( WhiteRP.Commands.Select( x => x.Category ) ).Concat( WhiteRP.Commands.Select( x => x.Help ) ).Distinct();
			var same = texts.Where( x => RPLanguage.Get( x ) == x ).ToList();
			Check( $"texts without French: {string.Join( ", ", same )}", same.All( x => x is "Admin" or "Gangster" or "Police" ) );

			// A player leaves
			var mine = new GameObject( true, "Player prop" );
			var other = new GameObject( true, "Prop of someone else" );
			Ownable.Set( mine, Connection.Local );
			Ownable.Set( other, null );
			var removed = RPShop.RemoveBuilds( Connection.Local?.Id ?? default );
			Check( $"Q menu props removed on leaving: {removed}, id {Connection.Local?.Id}, owner {mine.GetComponent<Ownable>()?.Owner?.Id}, {mine.IsValid()} {mine.IsDestroyed} {other.IsDestroyed}", removed == 1 && mine.IsDestroyed && !other.IsDestroyed && RPShop.RemoveBuilds( Guid.Empty ) == 0 );
			mine.Destroy();
			other.Destroy();

			// Banknotes
			foreach ( var (sum, name) in new Dictionary<long, string> { [5] = "money_notes", [999] = "money_notes", [1000] = "money_bundle", [25000] = "money_stack" } )
			{
				var bills = RPShop.SpawnMoney( sum, Vector3.Up * 5000 );
				Check( $"banknotes {sum}", bills.GetComponent<ModelRenderer>().Model is { IsError: false } look && look.ResourcePath.Contains( name ) );
				bills.Remove();
			}

			// Hunger
			Check( "no hunger without a cook", !RPSystem.HungerRuns );
			RPActions.ChangeJob( b, WhiteRP.GetJob( "cook" ), true, out _ );
			Check( "hunger with a cook", RPSystem.HungerRuns );
			RPActions.ChangeJob( b, WhiteRP.GetJob( "citizen" ), true, out _ );
			WhiteRP.Config.HungerNeedsCook = false;
			Check( "hunger always on if wanted", RPSystem.HungerRuns );
			WhiteRP.Config.HungerMod = false;
			Check( "hunger off", !RPSystem.HungerRuns );
			WhiteRP.Config.HungerMod = WhiteRP.Config.HungerNeedsCook = true;

			// Maps
			var area = WhiteRP.Maps.Single( x => x.Name == "emrald.rockford" ).DoorAreas;
			Check( "map found by ident and by Workshop number", RPMapSetup.Find( "emrald.rockford" ) is { } rockford && RPMapSetup.Find( "3840731227" ) == rockford && RPMapSetup.Find( "workshop://3840731227" ) == rockford && RPMapSetup.Find( "workshop://" ) is null && RPMapSetup.Find( "0" ) is null && RPMapSetup.Find( null ) is null );
			var city = RPMapSetup.Find( "emrald.rockford" );
			Check( "lifts and vault of the map", city.Elevators.Count == 2 && city.Elevators.All( x => x.Floors.Count == 2 && x.Doors.Count > 0 ) && city.Vaults.Count == 1 && city.Vaults[0].Plate != Vector3.Zero );
			Check( "groups of the vault", RPMachine.Allowed( a, new() ) && !RPMachine.Allowed( a, new() { "Police" } ) );
			Check( "commands to drop a weapon", WhiteRP.Commands.Any( x => x.Name == "drop" ) && WhiteRP.Commands.Any( x => x.Name == "dropweapon" ) );
			Check( "door areas", area.First( x => x.Contains( new Vector3( -7194, -5380, 60 ) ) ).Locked && area.First( x => x.Contains( new Vector3( -7548, -5178, 60 ) ) ) is { Locked: false, Group: "Police" } && !area.Any( x => x.Contains( Vector3.Zero ) ) && area.All( x => WhiteRP.DoorGroups.Any( g => g.Name == x.Group ) ) );

			// Mini-map and large map
			bool Near( Vector2 one, Vector2 two ) => one.Distance( two ) < 0.01f;
			Check( "north up on the map", Near( WhiteRPUI.RPMapPanel.ToPanel( new Vector2( 100, 300 ), new Vector2( 100, 100 ), new Vector2( 50, 50 ), 10, 0 ), new Vector2( 50, 30 ) ) );
			Check( "the map turns with the player", Near( WhiteRPUI.RPMapPanel.ToPanel( new Vector2( 300, 100 ), new Vector2( 100, 100 ), new Vector2( 50, 50 ), 10, -90 ), new Vector2( 50, 30 ) ) );
			Check( "lost objects cut from the map", RPCityPhoto.Used( [0, 1, 0, 0, 90, 100, 80, 0, 1] ) == (4, 6) && RPCityPhoto.Used( [0, 0, 0] ) == (0, 2) );
			RPCityMap.ToggleWaypoint( new Vector3( 500, 500, 0 ), 50 );
			var placed = RPCityMap.Marks.Count() == 1 && RPCityMap.Waypoint.AlwaysVisible;
			RPCityMap.ToggleWaypoint( new Vector3( 900, 500, 0 ), 50 );
			placed &= RPCityMap.Waypoint?.Position.x == 900;
			RPCityMap.ToggleWaypoint( new Vector3( 920, 500, 0 ), 50 );
			Check( "marker placed, moved and removed", placed && RPCityMap.Waypoint is null );
			var zoom = WhiteRPUI.RPMiniMap.PlayerZoom;
			WhiteRPUI.RPMiniMap.PlayerZoom = 100;
			WhiteRPUI.RPMiniMap.ChangeZoom( -1 );
			var wider = WhiteRPUI.RPMiniMap.PlayerZoom;
			WhiteRPUI.RPMiniMap.ChangeZoom( 1 );
			Check( "zoom of the mini-map", wider < 100 && WhiteRPUI.RPMiniMap.PlayerZoom == 100 );
			ConsoleSystem.SetValue( "whiterp.minimap_zoom", $"{zoom}" );
			var size = WhiteRP.Config.BagSize;
			WhiteRP.Config.PocketSize = 3;
			Check( "older names of the bag", WhiteRP.GetTool( "bag" ) is { Carried: true } bag && WhiteRP.GetTool( "pocket" ) == bag && WhiteRP.Config.BagSize == 3 );
			WhiteRP.Config.BagSize = size;

			// Law board
			var board = RPLawBoard.Create( Vector3.Up * 5000, Rotation.Identity );
			Check( "law board", board.IsValid() && board.Network.Active && board.GetComponent<ModelRenderer>().Model is { IsError: false } );
			RPLawBoard.RemoveAll();

			// Money
			Check( "starting money and job", b.RPMoney == 500 && b.RPJob.Command == "citizen" );
			Check( "transfer", RPActions.Transfer( a, b, 200 ) && a.RPMoney == 300 && b.RPMoney == 700 );
			Check( "invalid transfers", !RPActions.Transfer( a, b, 301 ) && !RPActions.Transfer( a, b, -50 ) && !RPActions.Transfer( a, a, 10 ) && a.RPMoney == 300 && b.RPMoney == 700 );
			Check( "money limit", !RPActions.Give( a, long.MaxValue ) && a.RPMoney == 300 );
			Check( "amounts", !RPCommands.TryAmount( "-5", out _ ) && !RPCommands.TryAmount( "0", out _ ) && !RPCommands.TryAmount( "1.5", out _ ) && RPCommands.TryAmount( "12", out var amount ) && amount == 12 );

			// Jobs and votes
			Check( "job with a step", RPActions.WhyNotJob( a, WhiteRP.GetJob( "chief" ) ) is not null );
			Run( a, "/police" );
			Check( "vote asked", a.RPJob.Command == "citizen" );
			RPVotes.Answer( b, VoteId(), true );
			RPVotes.Answer( b, VoteId(), true );
			RPVotes.Answer( c, VoteId(), false );
			RPVotes.Tick();
			Check( "tie = refused", a.RPJob.Command == "citizen" );
			a.RPNextJob = 0;
			Run( a, "/police" );
			RPVotes.Answer( b, VoteId(), true );
			RPVotes.Answer( c, VoteId(), true );
			RPVotes.Tick();
			Check( "vote won", a.RPJob.Command == "police" && a.RPLicense && a.RPIsCop );
			Check( "step done", RPActions.WhyNotJob( a, WhiteRP.GetJob( "chief" ) ) is null );
			WhiteRP.GetJob( "boss" ).Max = 1;
			RPActions.ChangeJob( b, WhiteRP.GetJob( "boss" ), false, out _ );
			Check( "job full", !RPActions.ChangeJob( c, WhiteRP.GetJob( "boss" ), false, out _ ) );

			// Police
			Run( b, "/wanted id:4 il court" );
			Check( "a mob boss cannot mark as wanted", !c.RPWanted );
			Run( a, "/wanted id:4 car theft" );
			Check( "wanted", c.RPWanted && c.RPWantedReason == "car theft" );
			Run( a, "/arrest id:4" );
			Check( "arrest from far away refused", !c.RPArrested );
			RPActions.Arrest( c, a );
			Check( "in jail", c.RPArrested && !c.RPWanted && RPActions.WhyNotJob( c, WhiteRP.GetJob( "thief" ) ) is not null );
			before = c.RPMoney;
			RPActions.Pay( c );
			Check( "no salary in jail", c.RPMoney == before );
			RPSystem.Save( c );
			Check( "jail kept", RPProfile.Read( 4, out _ )?.JailLeft > 100 );
			RPActions.Release( c );
			Check( "released", !c.RPArrested );
			Run( a, "/warrant id:2 imprimantes" );
			Check( "warrant", b.RPWarrantEnd > 0 );

			// City hall
			Run( a, "/addlaw Interdit de courir" );
			Check( "a police officer does not write the laws", world.Laws.Count == 4 );
			RPActions.ChangeJob( c, WhiteRP.GetJob( "mayor" ), true, out _ );
			Run( c, "/addlaw Interdit de courir" );
			Run( c, "/removelaw 99" );
			Run( c, "/lockdown" );
			Check( "laws and curfew", world.Laws.Count == 5 && world.Lockdown );
			var pot = a.RPMoney + b.RPMoney + c.RPMoney;
			Run( c, "/lottery 5" );
			Run( c, "/lottery 100" );
			RPVotes.Answer( a, VoteId(), true );
			RPVotes.Answer( b, VoteId(), true );
			RPVotes.Answer( c, VoteId(), false );
			Check( "lottery paid", a.RPMoney + b.RPMoney + c.RPMoney == pot - 200 );
			RPVotes.Tick();
			Check( "lottery won", a.RPMoney + b.RPMoney + c.RPMoney == pot );
			Run( c, "/agenda Meeting at 8 pm" );
			Check( "agenda", world.AgendaTexts.TryGetValue( "Police agenda", out var agenda ) && agenda == "Meeting at 8 pm" );
			RPActions.Demote( c );
			Check( "mayor demoted", c.RPJob.Command == "citizen" && !world.Lockdown && world.Laws.Count == 4 && c.RPJobBans["mayor"] > 0 );

			// Ranks
			Run( a, "/setmoney id:2 5" );
			Check( "player without a rank refused", b.RPMoney != 5 );
			RPAdmin.SetFromFile( "76561190000000001", "admin" );
			a.RPRankName = "admin";
			b.RPRankName = "superadmin";
			Run( a, "/setjob id:2 thief" );
			Check( "higher rank protected", b.RPJob.Command == "boss" );
			Run( a, "/setjob id:4 thief" );
			Check( "admin changes a job", c.RPJob.Command == "thief" );
			Run( a, "/setmoney id:4 5" );
			Check( "missing permission", c.RPMoney != 5 );
			Run( b, "/setmoney id:4 5" );
			Check( "superadmin", c.RPMoney == 5 );
			a.RPRankName = b.RPRankName = "user";
			var badId = false;
			try { RPAdmin.SetFromFile( "STEAM_0:1:1", "admin" ); } catch ( ArgumentException ) { badId = true; }
			Check( "wrong SteamID reported", badId );
			RPFiles.Load();

			// Name
			Check( "name", RPActions.SetName( a, "  John   Smith ", out _ ) && a.RPName == "John Smith" && !RPActions.SetName( b, "john smith", out _ ) && !RPActions.SetName( b, "<b>", out _ ) );
			Check( "player found by full name", RPCommands.Target( b, "John Smith hello you", out var rest ) == a && rest == "hello you" );

			// Tools held in hand
			Check( "ten tools", WhiteRP.Tools.Count() == 10 && WhiteRP.Tools.All( x => FileSystem.Mounted.FileExists( x.Icon ) && !Model.Load( x.Model ).IsError ) );
			Check( "tools of the jobs", RPActions.Weapons( WhiteRP.GetJob( "police" ) ).Count( x => WhiteRP.GetTool( x ) is not null ) == 7 && RPActions.Weapons( WhiteRP.DefaultJob ).Contains( "keys" ) );
			foreach ( var tool in WhiteRP.Tools )
			{
				var ok = true;
				var empty = new RPToolUse { Tool = tool };
				foreach ( var action in new[] { tool.OnPrimary, tool.OnSecondary, tool.OnReload } )
					try { action?.Invoke( a, empty ); } catch ( Exception e ) { ok = false; Log.Error( e, tool.Name ); }
				Check( $"{tool.Name} on nothing", ok );
			}
			Check( "a thief arrests nobody", !c.RPIsCop && !WhiteRP.Arrest( c, b ) && !b.RPArrested );

			// Keypad and fading door
			var wall = new GameObject( true, "test wall" ) { WorldPosition = Vector3.Up * 6000 };
			wall.AddComponent<BoxCollider>();
			var secret = wall.AddComponent<RPSecretDoor>();
			var pad = RPKeypad.Create( new Transform( Vector3.Up * 6100 ), "407", 5 );
			pad.Doors.Add( secret );
			void Tap( params int[] keys ) { foreach ( var key in keys ) pad.Type( a, key ); }
			Tap( 4, 0, 7 );
			Check( "digits counted", pad.Typed == 3 && pad.State == RPKeypadState.Idle && !secret.IsOpen );
			Tap( 10, 4, 0, 11 );
			Check( "wrong code", pad.State == RPKeypadState.Denied && !secret.IsOpen );
			var second = RPKeypad.Create( new Transform( Vector3.Up * 6200 ), "407", 5 );
			second.Doors.Add( secret );
			foreach ( var key in new[] { 9, 10, 4, 0, 7, 11 } ) second.Type( b, key );
			Check( "right code", second.State == RPKeypadState.Granted && secret.IsOpen );
			Check( "keypad blocked while open", second.Typed == 0 );
			Check( "build protection", Ownable.OwnershipChecks == WhiteRP.Config.PropProtection );

			// Stay open, button and key
			void Shut() { secret.RemoveDoor(); secret = wall.AddComponent<RPSecretDoor>(); }
			Shut();
			var keeps = RPKeypad.Create( new Transform( Vector3.Up * 6300 ), "1", 5, true );
			keeps.Doors.Add( secret );
			keeps.Type( a, 1 ); keeps.Type( a, 11 );
			Check( "the code leaves it open", keeps.State == RPKeypadState.Granted && secret.IsOpen && !secret.Closing );
			keeps.Grant( b, true );
			Check( "the cracker does not close it", secret.IsOpen && !secret.Closing );
			keeps.Grant( a );
			Check( "the same code closes it", keeps.State == RPKeypadState.Closed && secret.Closing );
			Shut();
			var push = RPDoorButton.Create( new Transform( Vector3.Up * 6400 ), 5, true );
			push.Doors.Add( secret );
			Check( "button opens", push.Press( a ) && secret.IsOpen && !secret.Closing );
			Check( "button not twice in a row", !push.Press( a ) && !secret.Closing );
			Shut();
			WhiteRP.Config.AllowStayOpen = false;
			keeps.Doors.Clear(); keeps.Doors.Add( secret );
			keeps.Grant( a ); keeps.Grant( a );
			Check( "stay open forbidden by the server", keeps.State == RPKeypadState.Granted && secret.IsOpen );
			WhiteRP.Config.AllowStayOpen = true;
			Shut();
			secret.UseKey( true );
			Check( "key without an owner", !secret.IsOpen );
			Check( "looks of the fading door", Enum.GetValues<RPFadingLook>().Skip( 2 ).Select( x => $"models/whiterp/fading_{x.ToString().ToLowerInvariant()}.vmat" ).All( x => FileSystem.Mounted.FileExists( x ) || FileSystem.Mounted.FileExists( x + "_c" ) ) );
			foreach ( var go in new[] { wall, pad.GameObject, second.GameObject, keeps.GameObject, push.GameObject } ) go.Destroy();

			// Shop
			Check( "job not allowed to buy", RPShop.WhyNot( a, WhiteRP.Shipments.First( x => x.Name == "MP5" ) ) is not null && RPShop.WhyNot( a, WhiteRP.Shipments.First( x => x.Name == "Crowbar" ), true ) is null );
			foreach ( var entity in WhiteRP.Entities )
			{
				var item = RPShop.SpawnEntity( entity, Vector3.Up * 5000, a );
				Check( $"entity {entity.Name}", item.IsValid() && item.Network.Active && item.Owner == a );
			}
			Check( "items counted", RPShop.Items( a ).Count() == 7 );
			var press = scene.GetAll<RPPrinter>().First();
			press.Print();
			Check( "money printed", scene.GetAll<RPMoneyPile>().Any( x => x.Amount == press.Definition.PrintAmount ) );
			foreach ( var item in WhiteRP.Shipments )
			{
				var weapon = RPShop.SpawnWeapon( item.Weapon, Vector3.Up * 5000 );
				Check( $"weapon {item.Name}", weapon.IsValid() && weapon.GetComponent<BaseCombatWeapon>().IsValid() );
				weapon?.Destroy();
			}
			foreach ( var food in WhiteRP.Food ) Check( $"food {food.Name}", RPShop.Spawn<RPFoodItem>( food.Name, food.Model, Vector3.Up * 5000, a ).IsValid() );
			RPShop.RemoveAll( a );
			foreach ( var pile in scene.GetAll<RPMoneyPile>().ToArray() ) pile.Remove();

			// Bag
			RPItem Make( string command, PlayerData owner ) => RPShop.SpawnEntity( WhiteRP.Entities.Single( x => x.Command == command ), Vector3.Up * 5000, owner );
			var printer = Make( "printer", a );
			Check( "a printer does not fit in the bag", !printer.CanStore && !Make( "gunlab", a ).CanStore );
			var pills = Make( "drugs", a );
			RPBag.Put( b, pills );
			Check( "item in the bag", b.RPBag.Count == 1 && !pills.GameObject.Enabled && pills.OwnerId == b.RPSteamId && RPShop.Items( b ).Contains( pills ) );
			Check( "weapon in the bag", RPBag.Put( b, RPShop.SpawnWeapon( "weapons/usp/usp.prefab", Vector3.Up * 5000 ).GetComponent<BaseCombatWeapon>() ) == "USP" && b.RPBagItems.Count == 2 );
			Check( "bag search", RPBag.Suspicious( b ).Count() == 2 );
			Check( "item taken out", RPBag.TakeOut( b, 0, Vector3.Up * 5100 ) && pills.GameObject.Enabled && pills.WorldPosition.z > 5050 && b.RPBag.Count == 1 );
			RPBag.Put( b, pills );
			Check( "bag confiscated", RPBag.Seize( b ) == 2 && b.RPBag.Count == 0 && b.RPConfiscated.Count == 1 && pills.Gone );
			b.RPConfiscated.Clear();
			var melon = RPShop.Spawn<RPFoodItem>( "melon", WhiteRP.Food.First().Model, Vector3.Up * 5000, b );
			RPBag.Put( b, melon );
			RPShop.RemoveAll( b );
			RPBag.Clean( b );
			Check( "items also removed from the bag", b.RPBag.Count == 0 );

			// Labs and drugs
			a.RPMoney = b.RPMoney = 1000;
			var lab = (RPLab)Make( "druglab", a );
			lab.TestUse( b );
			Check( "lab paid", lab.Working && b.RPMoney == 880 && a.RPMoney == 1070 );
			lab.TestUse( b );
			Check( "lab busy", b.RPMoney == 880 );
			Check( "lab product", lab.Finish()?.GetComponent<RPItem>() is { Command: "drugs" } made && made.Owner == b && !lab.Working );
			lab.TestUse( a );
			Check( "the owner pays the cost", a.RPMoney == 1020 );
			Check( "lab price", !lab.SetPrice( b, 500 ) && !lab.SetPrice( a, 10 ) && !lab.SetPrice( a, 5000 ) && lab.SetPrice( a, 500 ) && lab.Price == 500 );
			var weapons = (RPLab)Make( "gunlab", a );
			Check( "gun lab", weapons.Finish()?.GetComponent<BaseCombatWeapon>() is { } );
			Check( "drugs are not on sale", !RPShop.Buy( b, "entity", "drugs" ) );
			Check( "drug effect", WhiteRP.TakeDrug( b, 60, 1.2f, 0.25f, 20 ) && b.RPDrugged && b.RPDrugSpeed == 1.2f );
			b.RPDrugLeft = 0;
			RPDrugs.Tick( b );
			Check( "tired after the drug", b.RPTired && b.RPDrugSpeed < 1 );
			b.RPDrugLeft = 0;
			RPDrugs.Tick( b );
			Check( "drug over", !b.RPDrugged && !b.RPTired && b.RPDrugSpeed == 1 );

			// Letters and cheques
			var letter = RPLetter.Write( a, "Meet me\nat midnight", false, Vector3.Up * 5000 );
			Check( "anonymous letter", letter.IsValid() && letter.Text.Contains( '\n' ) && string.IsNullOrEmpty( letter.Signature ) && string.IsNullOrEmpty( letter.OwnerName ) && letter.Owner == a );
			for ( var i = 0; i < 9; i++ ) RPLetter.Write( a, "again", true, Vector3.Up * 5000 );
			Check( "letter limit", RPShop.Items( a ).OfType<RPLetter>().Count() == WhiteRP.Config.MaxLetters );
			a.RPMoney = b.RPMoney = 1000;
			var cheque = RPCheque.Write( a, b, 300, Vector3.Up * 5000 );
			Check( "cheque: money held", cheque.IsValid() && a.RPMoney == 700 && a.RPHeld == 300 );
			cheque.TestUse( c );
			Check( "cheque of someone else", !cheque.Gone && b.RPMoney == 1000 );
			cheque.TestUse( b );
			cheque.TestUse( a );
			Check( "cheque cashed once", cheque.Gone && a.RPMoney == 700 && a.RPHeld == 0 && b.RPMoney == 1300 );
			RPCheque.Write( a, b, 200, Vector3.Up * 5000 ).TestUse( a );
			Check( "cheque torn up", a.RPMoney == 700 && a.RPHeld == 0 );
			RPCheque.Write( a, b, 200, Vector3.Up * 5000 ).GameObject.DestroyImmediate();
			Check( "destroyed cheque refunded", a.RPMoney == 700 && a.RPHeld == 0 );
			Check( "cheques refused", RPCheque.Write( a, b, 5000, Vector3.Up * 5000 ) is null && RPCheque.Write( a, a, 10, Vector3.Up * 5000 ) is null && a.RPMoney == 700 );
			RPCheque.Write( a, b, 200, Vector3.Up * 5000 );
			RPSystem.Save( a );
			Check( "held money kept", RPProfile.Read( 1, out _ )?.Money == 700 );
			RPShop.RemoveAll( a );

			// Hitman
			a.RPMoney = b.RPMoney = c.RPMoney = 1000;
			RPActions.ChangeJob( b, WhiteRP.GetJob( "hitman" ), true, out _ );
			void Order() { a.RPNextHit = 0; c.RPHitRest = 0; RPHits.Ask( a, b, c ); }
			Order();
			RPVotes.Answer( b, VoteId(), false );
			RPVotes.Tick();
			Check( "contract refused", a.RPMoney == 1000 && string.IsNullOrEmpty( b.RPHitTarget ) );
			Order();
			RPVotes.Answer( b, VoteId(), true );
			RPVotes.Tick();
			Check( "contract accepted", a.RPMoney == 500 && a.RPHeld == 500 && b.RPHitTarget == c.RPName );
			var last = VoteId();
			RPHits.Ask( c, b, a );
			Check( "one contract at a time", VoteId() == last );
			RPHits.OnDeath( c, a );
			RPHits.OnDeath( c, null );
			Check( "killed by someone else: nothing", b.RPMoney == 1000 && b.RPHitTarget == c.RPName );
			RPHits.OnDeath( c, b );
			Check( "contract paid", b.RPMoney == 1500 && a.RPMoney == 500 && a.RPHeld == 0 && string.IsNullOrEmpty( b.RPHitTarget ) );
			RPHits.OnDeath( c, b );
			Check( "paid only once", b.RPMoney == 1500 );
			a.RPNextHit = 0;
			last = VoteId();
			RPHits.Ask( a, b, c );
			Check( "target left alone", VoteId() == last );
			a.RPMoney = 1000;
			foreach ( var (name, action) in new Dictionary<string, Action> { ["death of the hitman"] = () => RPHits.OnDeath( b, null ), ["job changed"] = () => RPActions.ChangeJob( b, WhiteRP.GetJob( "citizen" ), true, out _ ), ["jail"] = () => { RPActions.Arrest( b, null ); RPActions.Release( b ); }, ["leaving"] = () => RPHits.Forget( c ) } )
			{
				RPActions.ChangeJob( b, WhiteRP.GetJob( "hitman" ), true, out _ );
				Check( $"contract possible before: {name}", RPHits.Accept( b, a, c, 400 ) && a.RPMoney == 600 );
				action();
				Check( $"refunded: {name}", a.RPMoney == 1000 && a.RPHeld == 0 && string.IsNullOrEmpty( b.RPHitTarget ) );
			}
			RPActions.ChangeJob( b, WhiteRP.GetJob( "hitman" ), true, out _ );
			Run( b, "/hitprice 5" );
			Check( "minimum price of the hitman", RPHits.PriceOf( b ) == WhiteRP.Config.MinHitPrice );

			// Away
			before = b.RPMoney;
			RPAfk.Set( b, true );
			RPActions.Pay( b );
			Check( "no salary while away", b.RPAfk && b.RPMoney == before );
			Run( b, "/hitprice 300" );
			Check( "a command brings back", !b.RPAfk );
			b.RPActive = WhiteRP.Config.AfkTime + 1;
			RPAfk.Tick( b );
			Check( "away automatically", b.RPAfk && b.RPJob.Hitman );
			b.RPActive = WhiteRP.Config.AfkDemoteTime + 1;
			RPAfk.Tick( b );
			Check( "slot given back", b.RPJob == WhiteRP.DefaultJob );
			RPAfk.Active( b );

			// Saving
			a.RPMoney = 390;
			a.RPDirty = true;
			RPSystem.Save( a );
			var again = Fake( scene, 1 );
			Check( "save read back", again.RPMoney == 390 && again.RPCustomName == "John Smith" );
			again.DestroyGameObject();
			FileSystem.Data.WriteAllText( RPProfile.PathFor( 1 ), "{broken" );
			Check( "backup copy", RPProfile.Read( 1, out var failed )?.Money == 390 && !failed );
			FileSystem.Data.WriteAllText( RPProfile.PathFor( 3 ), "{broken" );
			var blocked = Fake( scene, 3 );
			RPActions.Give( blocked, 10 );
			RPSystem.Save( blocked );
			Check( "unreadable profile not overwritten", FileSystem.Data.ReadAllText( RPProfile.PathFor( 3 ) ) == "{broken" );
			blocked.DestroyGameObject();

			for ( var i = 0; i < 30; i++ ) RPCommands.Run( a, "/lock" );
			Check( "speed limit", a.RPCommandBudget < 1 );
			Check( "networked city", world.IsValid() && world.Network.Active );
		}
		catch ( Exception e )
		{
			_failed++;
			Log.Error( e, "[WhiteRP-TEST] exception" );
		}
		finally
		{
			foreach ( var ply in new[] { a, b, c } ) if ( ply.IsValid() ) { RPShop.RemoveAll( ply ); ply.DestroyGameObject(); }
			foreach ( var id in Ids ) RPProfile.Delete( id );
			if ( FileSystem.Data.FileExists( file ) ) FileSystem.Data.DeleteFile( file );
			world.ResetLaws();
			world.AgendaTexts.Clear();
			RPVotes.Reset();
		}

		Log.Info( $"[WhiteRP-TEST] {_ok} passed, {_failed} failed" );
	}

	static int VoteId() => RPVotes.LastId;
}
