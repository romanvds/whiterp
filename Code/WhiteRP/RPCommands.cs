/// <summary>
/// The chat commands. The buttons of the menus come through here too: everything is checked in one place, on the host.
/// </summary>
public static class RPCommands
{
	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	/// <summary>Runs a command from the menu. Example: RPCommands.Request( "/dropmoney 100" )</summary>
	public static void Request( string line ) => RpcRun( line );

	[Rpc.Host]
	static void RpcRun( string line )
	{
		if ( PlayerData.For( Rpc.Caller ) is { } ply && ply.IsValid() && line is { Length: < 800 } ) Run( ply, line );
	}

	/// <summary>Runs a command as a player. Returns false if it does not exist.</summary>
	public static bool Run( PlayerData ply, string line )
	{
		if ( ply.RPCommandBudget < 1 ) { RPActions.Refuse( ply, L( "too_fast" ) ); return true; }
		ply.RPCommandBudget--;
		if ( !line.StartsWith( "/afk", StringComparison.OrdinalIgnoreCase ) ) RPAfk.Active( ply );

		var parts = line.TrimStart( '/' ).Split( ' ', 2, StringSplitOptions.TrimEntries );
		var args = parts.Length > 1 ? parts[1] : "";
		if ( WhiteRP.Same( parts[0], "pocket" ) ) parts[0] = "bag"; // its older name
		if ( line.StartsWith( "//" ) ) { parts[0] = "ooc"; args = line[2..].Trim(); }

		var command = WhiteRP.Commands.FirstOrDefault( x => WhiteRP.Same( x.Name, parts[0] ) );
		if ( command is null )
		{
			// As in DarkRP: /police to become a police officer
			if ( WhiteRP.Jobs.FirstOrDefault( x => WhiteRP.Same( x.Command, parts[0] ) ) is { } job ) { RPActions.RequestJob( ply, job ); return true; }
			RPActions.Refuse( ply, L( "command_unknown", parts[0].Truncate( 30 ) ) );
			return false;
		}

		if ( !string.IsNullOrEmpty( command.Permission ) )
		{
			if ( !RPAdmin.Can( ply, command.Permission ) ) { RPActions.Refuse( ply, L( "no_permission" ) ); return true; }
			RPActions.Report( $"[Admin] {ply.RPName} ({ply.RPSteamId}) : /{command.Name} {args}" );
		}

		try { command.Action( ply, args ); }
		catch ( Exception e )
		{
			Log.Error( e, $"[WhiteRP] Error in /{command.Name}" );
			RPActions.Refuse( ply, L( "command_error" ) );
		}
		return true;
	}

	// ------------------------------------------------------------------ Reading the arguments

	/// <summary>A whole amount above zero.</summary>
	public static bool TryAmount( string text, out long amount ) =>
		long.TryParse( text?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out amount ) && amount > 0;

	/// <summary>
	/// Finds the player at the start of the text, the rest goes into rest. Accepts a name, the start of a name or id:SteamID.
	/// Tells the player and returns null if nobody matches.
	/// </summary>
	public static PlayerData Target( PlayerData ply, string text, out string rest )
	{
		text = text?.Trim() ?? "";
		var parts = text.Split( ' ', 2, StringSplitOptions.TrimEntries );
		rest = parts.Length > 1 ? parts[1] : "";
		if ( parts[0].Length == 0 ) { RPActions.Refuse( ply, L( "player_missing" ) ); return null; }

		if ( parts[0].StartsWith( "id:" ) && long.TryParse( parts[0][3..], out var id ) )
		{
			var byId = PlayerData.All.FirstOrDefault( x => x.RPSteamId == id );
			if ( byId is null ) RPActions.Refuse( ply, L( "player_unknown" ) );
			return byId;
		}

		// Full name first: it can contain spaces
		var full = PlayerData.All.Where( x => text.StartsWith( x.RPName, StringComparison.OrdinalIgnoreCase ) && (text.Length == x.RPName.Length || text[x.RPName.Length] == ' ') )
			.OrderByDescending( x => x.RPName.Length ).ToList();
		if ( full.Count > 0 && full.Count( x => x.RPName.Length == full[0].RPName.Length ) == 1 )
		{
			rest = text[full[0].RPName.Length..].Trim();
			return full[0];
		}

		var found = PlayerData.All.Where( x => x.RPName.Contains( parts[0], StringComparison.OrdinalIgnoreCase ) ).ToList();
		if ( found.Count == 1 ) return found[0];
		RPActions.Refuse( ply, L( found.Count == 0 ? "player_unknown" : "player_many" ) );
		return null;
	}

	/// <summary>Same as Target, but the player must be right next to them.</summary>
	static PlayerData Near( PlayerData ply, string text, out string rest )
	{
		var target = Target( ply, text, out rest );
		if ( target is null ) return null;
		if ( target == ply ) { RPActions.Refuse( ply, L( "not_self" ) ); return null; }
		if ( WhiteRP.Body( ply ) is { } a && WhiteRP.Body( target ) is { } b && a.WorldPosition.Distance( b.WorldPosition ) <= WhiteRP.Config.ArrestDistance + 20 ) return target;
		RPActions.Refuse( ply, L( "too_far" ) );
		return null;
	}

	/// <summary>A target the admin is allowed to act on.</summary>
	static PlayerData AdminTarget( PlayerData ply, string text, out string rest )
	{
		var target = Target( ply, text, out rest );
		if ( target is null || RPAdmin.CanTarget( ply, target ) ) return target;
		RPActions.Refuse( ply, L( "rank_too_high" ) );
		return null;
	}

	static bool Check( PlayerData ply, bool allowed )
	{
		if ( allowed && !ply.RPArrested ) return true;
		RPActions.Refuse( ply, L( ply.RPArrested ? "in_jail" : "not_allowed" ) );
		return false;
	}

	static void Door( PlayerData ply, Action<RPWorld, Sandbox.Mapping.Door> action )
	{
		if ( RPWorld.Current is not { } world || !Check( ply, true ) ) return;
		if ( RPWorld.DoorAimed( WhiteRP.Body( ply ) ) is { } door && door.IsValid() ) action( world, door );
		else RPActions.Refuse( ply, L( "door_look" ) );
	}

	static void Example( PlayerData ply, string example ) => RPActions.Refuse( ply, L( "example", example ) );

	// ------------------------------------------------------------------ Basic commands

	internal static void AddBase()
	{
		void Add( string category, string name, string usage, string help, Action<PlayerData, string> action, string permission = null )
			=> WhiteRP.AddChatCommand( name, help, action, usage, category, permission );

		Add( "Chat", "help", "", "See every command", ( ply, text ) => RPActions.Notify( ply, L( "help_hint" ), "help" ) );

		// Chat
		Add( "Chat", "ooc", "message", "Talk to the whole server, out of character (or //)", ( ply, text ) => { if ( Check( ply, WhiteRP.Config.OOC ) ) RPChat.Say( ply, text, "chat_ooc", 0 ); } );
		Add( "Chat", "w", "message", "Whisper", ( ply, text ) => RPChat.Say( ply, text, "chat_whisper", WhiteRP.Config.WhisperDistance ) );
		Add( "Chat", "y", "message", "Yell", ( ply, text ) => RPChat.Say( ply, text, "chat_yell", WhiteRP.Config.YellDistance ) );
		Add( "Chat", "me", "action", "Describe an action", ( ply, text ) => RPChat.Say( ply, text, "chat_me", WhiteRP.Config.MeDistance ) );
		Add( "Chat", "advert", "message", "Place an advert", ( ply, text ) => { if ( Check( ply, true ) ) RPChat.Say( ply, text, "chat_advert", 0 ); } );
		Add( "Chat", "pm", "player message", "Private message", ( ply, text ) =>
		{
			if ( Target( ply, text, out var message ) is not { } target || message.Length == 0 ) return;
			RPChat.SendTo( [target], L( "chat_pm_from", ply.RPName, message ), ply );
			RPChat.SendTo( [ply], L( "chat_pm_to", target.RPName, message ) );
		} );
		Add( "Chat", "g", "message", "Talk to your job group", ( ply, text ) =>
		{
			var jobs = WhiteRP.GroupChats.Where( x => x.Jobs.Contains( ply.RPJob.Command ) ).SelectMany( x => x.Jobs ).ToHashSet();
			if ( jobs.Count == 0 ) { RPActions.Refuse( ply, L( "no_group" ) ); return; }
			if ( text.Length > 0 ) RPChat.SendTo( PlayerData.All.Where( x => jobs.Contains( x.RPJob.Command ) ), L( "chat_group", ply.RPName, text ), ply );
		} );

		// Money
		Add( "Money", "give", "player amount", "Give money to the player next to you", ( ply, text ) =>
		{
			if ( Near( ply, text, out var rest ) is not { } target ) return;
			if ( !TryAmount( rest, out var amount ) ) { Example( ply, "/give Alex 100" ); return; }
			if ( !RPActions.Transfer( ply, target, amount ) ) { RPActions.Refuse( ply, L( "need_money", WhiteRP.FormatMoney( amount ) ) ); return; }
			RPActions.Notify( ply, L( "gave", WhiteRP.FormatMoney( amount ), target.RPName ), "payments" );
			RPActions.Notify( target, L( "received", ply.RPName, WhiteRP.FormatMoney( amount ) ), "payments" );
			RPActions.Report( $"{ply.RPName} gives {amount} to {target.RPName}" );
		} );
		foreach ( var name in new[] { "drop", "dropweapon" } )
			Add( "General", name, "", "Drop your weapon", ( ply, text ) => { if ( Check( ply, true ) ) RPActions.DropWeapon( ply ); } );
		Add( "Money", "dropmoney", "amount", "Drop money on the ground", ( ply, text ) =>
		{
			if ( !Check( ply, true ) || WhiteRP.Body( ply ) is not { } body ) return;
			if ( !TryAmount( text, out var amount ) ) { Example( ply, "/dropmoney 100" ); return; }
			if ( !RPActions.Take( ply, amount ) ) { RPActions.Refuse( ply, L( "need_money", WhiteRP.FormatMoney( amount ) ) ); return; }
			if ( RPShop.SpawnMoney( amount, RPShop.Place( body ) ) is null ) { RPActions.Give( ply, amount ); return; }
			WhiteRP.HookRun( new RPEvent { Name = "MoneyDropped", Player = ply, Amount = amount } );
		} );
		foreach ( var (name, kind, help) in new[] { ("buy", "entity", "Buy an entity"), ("buyshipment", "shipment", "Buy a crate of weapons"), ("buygun", "weapon", "Buy a weapon"), ("buyammo", "ammo", "Buy ammo"), ("buyfood", "food", "Buy food") } )
			Add( "Money", name, "name", help, ( ply, text ) => RPShop.Buy( ply, kind, text ) );
		Add( "Money", "sellitems", "", "Remove all your placed items", ( ply, _ ) => RPShop.RemoveAll( ply ) );

		Add( "Money", "cheque", "player amount", "Write a cheque that only this player can cash", ( ply, text ) =>
		{
			if ( !Check( ply, WhiteRP.Config.MaxCheques > 0 ) || Target( ply, text, out var rest ) is not { } target ) return;
			if ( WhiteRP.Body( ply ) is not { } body ) { RPActions.Refuse( ply, L( "dead" ) ); return; }
			if ( !TryAmount( rest, out var amount ) ) { Example( ply, "/cheque Alex 100" ); return; }
			RPCheque.Write( ply, target, amount, RPShop.Place( body ) );
		} );
		Add( "Money", "labprice", "amount", "Set the price of the lab you are looking at", ( ply, text ) =>
		{
			if ( !Check( ply, true ) ) return;
			if ( RPWorld.ItemAimed( WhiteRP.Body( ply ) ) is not RPLab lab ) { RPActions.Refuse( ply, L( "Look at an object up close." ) ); return; }
			if ( TryAmount( text, out var amount ) ) lab.SetPrice( ply, amount );
			else Example( ply, "/labprice 200" );
		} );

		// Bag, letters, contracts and away mode
		Add( "General", "bag", "", "Put the object you are looking at in your bag", ( ply, _ ) => RPBag.Store( ply, RPWorld.LookingAt( WhiteRP.Body( ply ) ) ) );
		Add( "General", "takeout", "number", "Take an object out of your bag", ( ply, text ) => RPBag.TakeOut( ply, TryAmount( text, out var number ) ? (int)Math.Min( number, 1000 ) - 1 : -1 ) );
		foreach ( var (name, signed, help) in new[] { ("write", true, "Write a letter signed with your name"), ("writeanon", false, "Write an anonymous letter") } )
			Add( "General", name, "text", help, ( ply, text ) =>
			{
				if ( !Check( ply, WhiteRP.Config.MaxLetters > 0 ) ) return;
				if ( WhiteRP.Body( ply ) is not { } body ) { RPActions.Refuse( ply, L( "dead" ) ); return; }
				RPLetter.Write( ply, text, signed, RPShop.Place( body ) );
			} );
		Add( "General", "removeletters", "", "Remove all your letters", ( ply, _ ) => { foreach ( var letter in RPShop.Items( ply ).OfType<RPLetter>().ToArray() ) letter.Remove(); } );
		Add( "General", "hit", "hitman target", "Pay the hitman next to you to kill someone", ( ply, text ) =>
		{
			if ( Check( ply, true ) && Near( ply, text, out var rest ) is { } killer && Target( ply, rest, out _ ) is { } target ) RPHits.Ask( ply, killer, target );
		} );
		Add( "General", "hitprice", "amount", "Set the price of your contracts (hitman)", ( ply, text ) =>
		{
			if ( !Check( ply, ply.RPJob.Hitman ) ) return;
			if ( !TryAmount( text, out var amount ) ) { Example( ply, "/hitprice 500" ); return; }
			ply.RPHitPrice = Math.Clamp( amount, WhiteRP.Config.MinHitPrice, Math.Max( WhiteRP.Config.MinHitPrice, WhiteRP.Config.MaxHitPrice ) );
			RPActions.Notify( ply, L( "Your price is now {0}.", WhiteRP.FormatMoney( ply.RPHitPrice ) ), "sell" );
		} );
		Add( "General", "cancelhit", "", "Give up your contract (hitman)", ( ply, _ ) => RPHits.Drop( ply ) );
		Add( "General", "afk", "", "Say that you are away, or that you are back", ( ply, _ ) => RPAfk.Toggle( ply ) );

		// Identity and job
		Add( "Identity", "rpname", "name", "Change name", ( ply, text ) =>
		{
			if ( !Check( ply, WhiteRP.Config.AllowRPNames ) ) return;
			if ( RPActions.SetName( ply, text, out var reason ) ) return;
			RPActions.Refuse( ply, reason );
		} );
		Add( "Identity", "job", "title", "Change the title shown for your job", ( ply, text ) =>
		{
			if ( !Check( ply, WhiteRP.Config.AllowCustomJobs ) ) return;
			ply.RPJobTitle = string.IsNullOrWhiteSpace( text ) ? null : text.Trim().Truncate( 30 );
			RPActions.Notify( ply, L( "job_title", ply.RPJobName ), "badge" );
		} );
		Add( "Identity", "demote", "player reason", "Start a vote to demote someone", ( ply, text ) =>
		{
			if ( !Check( ply, true ) || Target( ply, text, out var reason ) is not { } target ) return;
			if ( target == ply ) { RPActions.Refuse( ply, L( "not_self" ) ); return; }
			if ( !target.RPJob.CanDemote || target.RPJob == WhiteRP.DefaultJob ) { RPActions.Refuse( ply, L( "demote_impossible" ) ); return; }
			if ( reason.Length < 3 ) { Example( ply, "/demote Alex not doing their job" ); return; }
			var job = target.RPJob;
			if ( !RPVotes.StartFor( target, L( "vote_demote", target.RPName, job.Label, reason.Truncate( 80 ) ), PlayerData.All.Where( x => x != target ), won =>
			{
				if ( won && target.IsValid() && target.RPJob == job ) RPActions.Demote( target );
				else WhiteRP.NotifyAll( L( "demote_refused", target.IsValid() ? target.RPName : "?" ), "how_to_vote" );
			} ) ) RPActions.Refuse( ply, L( "vote_running" ) );
		} );

		// Doors
		Add( "Doors", "buydoor", "", "Buy the targeted door", ( ply, _ ) => Door( ply, ( world, door ) => world.Buy( ply, door ) ) );
		Add( "Doors", "selldoor", "", "Sell the targeted door", ( ply, _ ) => Door( ply, ( world, door ) => world.Sell( ply, door ) ) );
		Add( "Doors", "lock", "", "Lock or unlock the targeted door", ( ply, _ ) => Door( ply, ( world, door ) => world.ToggleLock( ply, door ) ) );
		Add( "Doors", "title", "text", "Name your door", ( ply, text ) => Door( ply, ( world, door ) => world.SetTitle( ply, door, text ) ) );
		Add( "Doors", "addowner", "player", "Give the keys of the targeted door", ( ply, text ) => { if ( Target( ply, text, out _ ) is { } target ) Door( ply, ( world, door ) => world.SetCoOwner( ply, door, target, true ) ); } );
		Add( "Doors", "removeowner", "player", "Take back the keys of the targeted door", ( ply, text ) => { if ( Target( ply, text, out _ ) is { } target ) Door( ply, ( world, door ) => world.SetCoOwner( ply, door, target, false ) ); } );
		Add( "Doors", "unownalldoors", "", "Sell all your doors", ( ply, _ ) => RPWorld.Current?.SellAll( ply ) );
		Add( "Doors", "lockpick", "", "Pick the lock of the targeted door", ( ply, _ ) => Door( ply, ( world, door ) => world.Force( ply, door, false ) ) );
		Add( "Doors", "ram", "", "Break down a suspect's door (police)", ( ply, _ ) => Door( ply, ( world, door ) => world.Force( ply, door, true ) ) );

		// Police
		Add( "Police", "arrest", "player", "Arrest the player next to you", ( ply, text ) =>
		{
			if ( Check( ply, ply.RPIsCop ) && Near( ply, text, out _ ) is { } target ) RPActions.TryArrest( ply, target );
		} );
		Add( "Police", "unarrest", "player", "Release the player next to you", ( ply, text ) => { if ( Check( ply, ply.RPIsCop ) && Near( ply, text, out _ ) is { } target ) RPActions.Release( target ); } );
		Add( "Police", "wanted", "player reason", "Mark a player as wanted", ( ply, text ) =>
		{
			if ( !Check( ply, ply.RPIsCop ) || Target( ply, text, out var reason ) is not { } target ) return;
			if ( reason.Length < 3 ) { Example( ply, "/wanted Alex car theft" ); return; }
			if ( target.RPArrested || target.RPWanted ) { RPActions.Refuse( ply, L( "wanted_already" ) ); return; }
			RPActions.Want( target, ply, reason.Truncate( 80 ) );
		} );
		Add( "Police", "unwanted", "player", "Cancel a wanted notice", ( ply, text ) => { if ( Check( ply, ply.RPIsCop ) && Target( ply, text, out _ ) is { } target ) RPActions.Unwant( target ); } );
		Add( "Police", "warrant", "player reason", "Ask for a warrant to enter someone's home", Warrant );
		Add( "Police", "givelicense", "player", "Give a gun licence", ( ply, text ) => License( ply, text, true ) );
		Add( "Police", "revokelicense", "player", "Take away a gun licence", ( ply, text ) => License( ply, text, false ) );
		Add( "General", "heal", "player", "Heal the player next to you (medic)", ( ply, text ) =>
		{
			if ( Check( ply, ply.RPJob.Medic ) && Near( ply, text, out _ ) is { } target ) RPActions.Heal( ply, target );
		} );

		// City hall
		Add( "City hall", "lockdown", "", "Start a lockdown", ( ply, _ ) => Lockdown( ply, true ) );
		Add( "City hall", "unlockdown", "", "Stop the lockdown", ( ply, _ ) => Lockdown( ply, false ) );
		Add( "City hall", "addlaw", "text", "Add a law", ( ply, text ) =>
		{
			if ( !Check( ply, ply.RPJob.Mayor ) || RPWorld.Current is not { } world || text.Length < 3 ) return;
			if ( world.Laws.Count >= WhiteRP.Config.MaxLaws ) { RPActions.Refuse( ply, L( "laws_max" ) ); return; }
			world.Laws.Add( text.Truncate( 120 ) );
			WhiteRP.NotifyAll( L( "laws_changed" ), "balance" );
		} );
		Add( "City hall", "removelaw", "number", "Remove a law", ( ply, text ) =>
		{
			if ( !Check( ply, ply.RPJob.Mayor ) || RPWorld.Current is not { } world ) return;
			if ( !TryAmount( text, out var index ) || index > world.Laws.Count ) { Example( ply, "/removelaw 2" ); return; }
			world.Laws.RemoveAt( (int)index - 1 );
			WhiteRP.NotifyAll( L( "laws_changed" ), "balance" );
		} );
		Add( "City hall", "resetlaws", "", "Restore the default laws", ( ply, _ ) => { if ( Check( ply, ply.RPJob.Mayor ) ) { RPWorld.Current?.ResetLaws(); WhiteRP.NotifyAll( L( "laws_changed" ), "balance" ); } } );
		Add( "City hall", "placelaws", "", "Place a law board in front of you", ( ply, _ ) => { if ( Check( ply, ply.RPJob.Mayor && WhiteRP.Config.MaxLawBoards > 0 ) ) RPLawBoard.Place( ply ); } );
		Add( "City hall", "removelawboards", "", "Remove the law boards", ( ply, _ ) => { if ( Check( ply, ply.RPJob.Mayor || RPAdmin.Can( ply, "map" ) ) ) RPLawBoard.RemoveAll(); } );
		Add( "City hall", "lottery", "price", "Start a lottery", ( ply, text ) =>
		{
			if ( !Check( ply, ply.RPJob.Mayor && WhiteRP.Config.Lottery ) || RPWorld.Current is not { } world ) return;
			TryAmount( text, out var cost );
			if ( !world.StartLottery( ply, cost, out var reason ) ) RPActions.Refuse( ply, reason );
		} );
		Add( "General", "agenda", "text", "Write your group's agenda", ( ply, text ) =>
		{
			var agenda = WhiteRP.Agendas.FirstOrDefault( x => x.Managers.Contains( ply.RPJob.Command ) );
			if ( !Check( ply, agenda is not null ) || RPWorld.Current is not { } world ) return;
			world.AgendaTexts[agenda.Name] = text.Truncate( 400 );
			foreach ( var reader in PlayerData.All.Where( x => agenda.Sees( x.RPJob.Command ) ) ) RPActions.Notify( reader, L( "agenda_changed" ), "event_note" );
		} );

		AddAdmin( Add );
	}

	static void License( PlayerData ply, string text, bool give )
	{
		// The mayor decides, otherwise the chief, otherwise the police
		var allowed = ply.RPJob.Mayor || ply.RPJob.Chief && !PlayerData.All.Any( x => x.RPJob.Mayor ) || ply.RPJob.Police && !PlayerData.All.Any( x => x.RPJob.Mayor || x.RPJob.Chief );
		if ( !Check( ply, allowed ) || Near( ply, text, out _ ) is not { } target ) return;
		target.RPLicense = give;
		RPActions.Notify( ply, L( give ? "license_gave" : "license_took", target.RPName ), "badge" );
		RPActions.Notify( target, L( give ? "license_got" : "license_lost" ), "badge" );
	}

	static void Lockdown( PlayerData ply, bool active )
	{
		if ( !Check( ply, ply.RPJob.Mayor && WhiteRP.Config.Lockdown ) || RPWorld.Current is not { } world ) return;
		if ( !world.SetLockdown( active, out var reason ) ) RPActions.Refuse( ply, reason );
	}

	static void Warrant( PlayerData ply, string text )
	{
		if ( !Check( ply, ply.RPIsCop ) || Target( ply, text, out var reason ) is not { } target ) return;
		if ( reason.Length < 3 ) { Example( ply, "/warrant Alex money printers" ); return; }

		void Give()
		{
			if ( !target.IsValid() ) return;
			target.RPWarrantEnd = WhiteRP.Config.WarrantTime;
			foreach ( var cop in PlayerData.All.Where( x => x.RPIsCop ).ToArray() ) RPActions.Notify( cop, L( "warrant_ok", target.RPName, MathF.Ceiling( WhiteRP.Config.WarrantTime ) ), "gavel" );
		}

		var judge = PlayerData.All.FirstOrDefault( x => x.RPJob.Mayor ) ?? PlayerData.All.FirstOrDefault( x => x.RPJob.Chief );
		if ( judge is null || judge == ply || judge == target ) { Give(); return; }

		RPActions.Notify( ply, L( "warrant_asked", judge.RPName ), "gavel" );
		RPVotes.Start( L( "warrant_question", ply.RPName, target.RPName, reason.Truncate( 80 ) ), [judge], yes =>
		{
			if ( yes ) Give();
			else RPActions.Refuse( ply, L( "warrant_refused" ) );
		} );
	}

	// ------------------------------------------------------------------ Admin commands

	static void AddAdmin( Action<string, string, string, string, Action<PlayerData, string>, string> add )
	{
		void Add( string name, string usage, string help, string permission, Action<PlayerData, string> action ) => add( "Admin", name, usage, help, action, permission );

		// A command aimed at a living player
		void AddOn( string name, string help, string permission, Action<PlayerData, PlayerData, Player> action ) => Add( name, "player", help, permission, ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out _ ) is not { } target ) return;
			if ( WhiteRP.Body( target ) is { } body ) action( ply, target, body );
			else RPActions.Refuse( ply, L( "dead" ) );
		} );

		void Done( PlayerData ply, string key, params object[] args ) => RPActions.Notify( ply, L( key, args ), "shield_person" );

		Add( "kick", "player reason", "Kick", "kick", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var reason ) is not { } target || target == ply ) return;
			WhiteRP.NotifyAll( L( "kicked", target.RPName, reason.Length > 0 ? reason : "-" ), "person_remove" );
			target.Network.Owner?.Kick( reason.Length > 0 ? reason : L( "kick_default" ) );
		} );
		Add( "ban", "player reason", "Ban", "ban", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var reason ) is not { } target || target == ply || target.Network.Owner is not { IsHost: false } owner ) return;
			BanSystem.Current.Ban( owner, reason.Length > 0 ? reason : L( "kick_default" ) );
		} );
		Add( "unban", "SteamID", "Unban", "ban", ( ply, text ) =>
		{
			if ( !long.TryParse( text, out var id ) || !BanSystem.Current.IsBanned( id ) ) { RPActions.Refuse( ply, L( "player_unknown" ) ); return; }
			BanSystem.Current.Unban( id );
			Done( ply, "done" );
		} );
		AddOn( "goto", "Go to a player", "goto", ( ply, target, body ) =>
		{
			if ( WhiteRP.Body( ply ) is not { } mine || target == ply ) return;
			ply.RPReturnTo = mine.WorldPosition;
			RPActions.Teleport( ply, body.WorldPosition - body.EyeTransform.Rotation.Angles().WithPitch( 0 ).Forward * 50 );
		} );
		AddOn( "bring", "Bring a player", "bring", ( ply, target, body ) =>
		{
			if ( WhiteRP.Body( ply ) is not { } mine || target == ply ) return;
			target.RPReturnTo = body.WorldPosition;
			RPActions.Teleport( target, mine.WorldPosition + mine.EyeTransform.Rotation.Angles().WithPitch( 0 ).Forward * 60 );
		} );
		AddOn( "return", "Send a player back where they were", "bring", ( ply, target, body ) =>
		{
			if ( target.RPReturnTo is { } back ) RPActions.Teleport( target, back );
			target.RPReturnTo = null;
		} );
		Add( "freeze", "player", "Freeze or unfreeze a player", "freeze", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out _ ) is not { } target ) return;
			target.RPFrozen = !target.RPFrozen;
			Done( ply, target.RPFrozen ? "frozen" : "unfrozen", target.RPName );
			Done( target, target.RPFrozen ? "frozen_you" : "unfrozen_you" );
		} );
		AddOn( "slay", "Kill a player", "slay", ( ply, target, body ) =>
		{
			target.IsGodMode = false;
			body.OnDamage( new DamageInfo( 100000, body.GameObject, null ) );
		} );
		AddOn( "sethealth", "Restore full health", "heal", ( ply, target, body ) => { body.Health = body.MaxHealth; target.RPHunger = 100; Done( ply, "healed", target.RPName ); } );
		Add( "god", "player", "Make a player invincible", "god", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text.Length > 0 ? text : $"id:{ply.RPSteamId}", out _ ) is not { } target ) return;
			target.IsGodMode = !target.IsGodMode;
			Done( ply, target.IsGodMode ? "god_on" : "god_off", target.RPName );
		} );
		Add( "setmoney", "player amount", "Set a player's money", "setmoney", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var rest ) is not { } target ) return;
			if ( !long.TryParse( rest, out var amount ) || amount < 0 || amount > RPActions.MaxMoney ) { Example( ply, "/setmoney Alex 5000" ); return; }
			target.RPMoney = amount;
			target.RPDirty = true;
			Done( ply, "money_set", target.RPName, WhiteRP.FormatMoney( amount ) );
		} );
		Add( "addmoney", "player amount", "Give newly created money", "setmoney", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var rest ) is not { } target ) return;
			if ( !TryAmount( rest, out var amount ) || !RPActions.Give( target, amount ) ) { Example( ply, "/addmoney Alex 100" ); return; }
			Done( ply, "money_set", target.RPName, WhiteRP.FormatMoney( target.RPMoney ) );
		} );
		Add( "setjob", "player job", "Give a job without a vote", "setjob", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var rest ) is not { } target ) return;
			if ( !RPActions.ChangeJob( target, WhiteRP.GetJob( rest ), true, out var reason ) ) { RPActions.Refuse( ply, reason ); return; }
			Done( ply, "job_set", target.RPName, target.RPJob.Label );
		} );
		Add( "setname", "player name", "Rename a player", "setname", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var rest ) is { } target && !RPActions.SetName( target, rest, out var reason ) ) RPActions.Refuse( ply, reason );
		} );
		Add( "setrank", "player rank", "Give a rank", "setrank", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var name ) is not { } target ) return;
			var rank = RPAdmin.Rank( name );
			if ( !WhiteRP.Same( rank.Name, name ) ) { RPActions.Refuse( ply, L( "rank_unknown", string.Join( ", ", WhiteRP.Ranks.Select( x => x.Name ) ) ) ); return; }
			if ( target == ply || rank.Level > ply.RPRank.Level ) { RPActions.Refuse( ply, L( "rank_too_high" ) ); return; }
			if ( !RPAdmin.SetSaved( target, rank.Name, out var reason ) ) { RPActions.Refuse( ply, reason ); return; }
			WhiteRP.NotifyAll( L( "rank_set", target.RPName, L( rank.Title ) ), "shield_person" );
		} );
		Add( "jail", "player seconds", "Put in jail", "arrest", ( ply, text ) =>
		{
			if ( AdminTarget( ply, text, out var rest ) is not { } target ) return;
			RPActions.Arrest( target, ply, TryAmount( rest, out var seconds ) ? Math.Min( seconds, 86400 ) : 0 );
		} );
		Add( "unjail", "player", "Take out of jail", "arrest", ( ply, text ) => { if ( AdminTarget( ply, text, out _ ) is { } target ) RPActions.Release( target ); } );
		Add( "announce", "message", "Show a message at the top of every screen", "announce", ( ply, text ) => { if ( text.Length > 0 ) RPWorld.Current?.Announce( text.Truncate( 200 ) ); } );
		foreach ( var (name, more) in new[] { ("jailpos", false), ("addjailpos", true) } )
			Add( name, "", more ? "Add a jail spot here" : "Set the jail here", "map", ( ply, _ ) =>
			{
				if ( WhiteRP.Body( ply ) is not { } body ) return;
				RPWorld.Current?.SetJail( body.WorldPosition, more );
				Done( ply, "jail_set" );
			} );
		Add( "pos", "", "Show your position, for maps.csx", "map", ( ply, _ ) =>
		{
			if ( WhiteRP.Body( ply )?.WorldPosition is { } p ) RPChat.SendTo( [ply], $"new Vector3( {MathF.Round( p.x )}, {MathF.Round( p.y )}, {MathF.Round( p.z )} )   {Networking.MapName}", ply );
		} );
		Add( "setspawn", "job", "Make a job spawn here", "map", ( ply, text ) =>
		{
			if ( WhiteRP.GetJob( text ) is not { } job ) { RPActions.Refuse( ply, L( "job_unknown" ) ); return; }
			if ( WhiteRP.Body( ply ) is not { } body ) return;
			RPWorld.Current?.SetSpawn( job, body.WorldPosition );
			Done( ply, "spawn_set", job.Label );
		} );
		Add( "removespawn", "job", "Restore the normal spawn of a job", "map", ( ply, text ) =>
		{
			if ( WhiteRP.GetJob( text ) is not { } job ) { RPActions.Refuse( ply, L( "job_unknown" ) ); return; }
			RPWorld.Current?.SetSpawn( job, null );
			Done( ply, "done" );
		} );
		Add( "doorgroup", "group | none | sale", "Reserve the targeted door for a group, for nobody, or put it back on sale", "map", ( ply, text ) => Door( ply, ( world, door ) =>
		{
			if ( world.SetGroup( door, text ) ) Done( ply, "done" );
			else RPActions.Refuse( ply, L( "group_unknown", string.Join( ", ", WhiteRP.DoorGroups.Select( x => x.Name ) ) ) );
		} ) );
		Add( "reload", "", "Reload whiterpmodification", "reload", ( ply, _ ) =>
		{
			RPFiles.Load();
			if ( RPFiles.Errors.Count == 0 ) { Done( ply, "reload_ok" ); return; }
			foreach ( var error in RPFiles.Errors.Take( 4 ) ) RPActions.Refuse( ply, error );
		} );
	}
}
