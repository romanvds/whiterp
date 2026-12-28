/// <summary>
/// The heart of WhiteRP: start, players joining, salaries, hunger, saving.
/// </summary>
public sealed class RPSystem : GameObjectSystem<RPSystem>, ISceneStartup, Global.IConnectionEvents, Global.IPlayerEvents, Local.IPlayerEvents, Global.ISpawnEvents, Component.IDamageable.IEvents, IChatEvent, IHudEvents
{
	RealTimeUntil _nextSave = 10;
	bool _ready;
	readonly RPMapSetup _mapSetup = new();

	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	public RPSystem( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, Tick, "WhiteRP" );
	}

	void ISceneStartup.OnHostInitialize() => Prepare();

	void Prepare()
	{
		if ( !Networking.IsHost || Scene.IsEditor ) return;
		if ( OpenedMapDirectly )
		{
			_ready = false;
			_ = LoadCityScene();
			return;
		}
		// Runs again after a change of map: the city went away with the old one
		if ( RPWorld.Current.IsValid() ) return;
		_ready = true;

		RPVotes.Reset();
		RPWork.Reset();
		RPHits.Reset();
		RPAdmin.Load();

		var city = new GameObject( true, "WhiteRP - City" );
		var world = city.AddComponent<RPWorld>();
		city.NetworkSpawn( null );
		world.LoadMap();

		RPFiles.Start();
		world.ResetLaws();
		Log.Info( $"[WhiteRP] Ready: {WhiteRP.Config.ServerName}, version {WhiteRP.Version}." );

		if ( FileSystem.Data.FileExists( "whiterp/autotest.txt" ) ) RPTests.Run( Scene );
	}

	/// <summary>
	/// Outside the editor, s&box opens a scene map directly, without our scene and its MapInstance.
	/// Players who join then get an empty world if the map does not network its scenery, like RP Rockford.
	/// </summary>
	bool OpenedMapDirectly => !string.IsNullOrWhiteSpace( LaunchArguments.Map ) && Scene.Get<MapInstance>() is null;

	/// <summary>Our scene has a MapInstance: it loads the map of the launch arguments, for the host and for each player.</summary>
	async Task LoadCityScene()
	{
		await Task.Yield();
		if ( !Scene.IsValid() || Scene != Game.ActiveScene || !OpenedMapDirectly ) return;
		var options = new SceneLoadOptions();
		options.SetScene( "scenes/sandbox.scene" );
		if ( !Game.ChangeScene( options ) ) Log.Warning( "[WhiteRP] scenes/sandbox.scene could not be loaded" );
	}

	/// <summary>After each reading of whiterpmodification.</summary>
	internal void OnFilesLoaded()
	{
		ConsoleSystem.SetValue( "sandbox.ownership.checks", WhiteRP.Config.PropProtection ? "true" : "false" );
		foreach ( var (name, value) in WhiteRP.Config.ConsoleVars ) ConsoleSystem.SetValue( name, value );
		RPAdmin.Refresh();
		RPWorld.Current?.ApplyDoorSettings();
		foreach ( var ply in PlayerData.All.Where( x => RPAdmin.Can( x, "reload" ) ).ToArray() )
		{
			if ( RPFiles.Errors.Count == 0 ) RPActions.Notify( ply, L( "reload_ok" ), "sync" );
			else RPActions.Refuse( ply, L( "reload_errors", RPFiles.Errors.Count, RPFiles.Errors[0] ) );
		}
	}

	void Tick()
	{
		if ( Scene.IsEditor ) return;
		_mapSetup.Tick( Scene );
		if ( !Application.IsDedicatedServer ) TickClient();
		if ( !Networking.IsHost || !_ready ) return;

		RPFiles.Watch();
		RPVotes.Tick();
		RPHits.Tick();
		RPWorld.Current?.Tick();
		foreach ( var ply in PlayerData.All.ToArray() ) TickPlayer( ply );

		if ( _nextSave > 0 ) return;
		_nextSave = 10;
		SaveAll();
	}

	/// <summary>Hunger is going down right now: settings, and a cook in the city if required.</summary>
	internal static bool HungerRuns => WhiteRP.Config.HungerMod && (!WhiteRP.Config.HungerNeedsCook || PlayerData.All.Any( x => x.RPJob.Cook ));

	static void TickPlayer( PlayerData ply )
	{
		ply.RPCommandBudget = Math.Min( 10, ply.RPCommandBudget + Time.Delta * 4 );
		if ( ply.RPHostSteamId == 0 ) return;

		if ( ply.RPNextPay <= 0 )
		{
			ply.RPNextPay = WhiteRP.Config.PayDelay;
			RPActions.Pay( ply );
		}

		RPAfk.Tick( ply );
		RPDrugs.Tick( ply );
		RPBag.Clean( ply );

		if ( ply.RPArrested && ply.RPJailLeft <= 0 ) RPActions.Release( ply );
		if ( ply.RPWanted && ply.RPWantedEnd <= 0 ) RPActions.Unwant( ply );

		if ( ply.RPNextHunger > 0 ) return;
		ply.RPNextHunger = Math.Max( 1, WhiteRP.Config.HungerSpeed );
		if ( !HungerRuns || ply.RPAfk ) return;
		if ( WhiteRP.Body( ply ) is not { } body || ply.IsGodMode ) return;
		if ( ply.RPHunger > 0 ) ply.RPHunger = Math.Max( 0, ply.RPHunger - 1 );
		else body.OnDamage( new DamageInfo( WhiteRP.Config.StarveDamage, body.GameObject, null ) );
	}

	void TickClient()
	{
		// A 3D preview in a menu has its own scene, without a city: adding the interface there would make it open inside itself forever
		if ( !Scene.Get<RPWorld>().IsValid() ) return;
		if ( Player.FindLocalPlayer() is not { } body || !body.IsValid() ) return;

		if ( !Scene.Get<WhiteRPUI.RPScreen>().IsValid() )
		{
			var screen = new GameObject( true, "WhiteRP - Interface" ) { NetworkMode = NetworkMode.Never };
			screen.AddComponent<ScreenPanel>().ZIndex = 110;
			screen.AddComponent<WhiteRPUI.RPScreen>();
			screen.AddComponent<RPCityPhoto>();
		}

		// Speed is simulated by the player's own client
		if ( body.PlayerData is not { } ply || !ply.IsValid() || !body.Controller.IsValid() ) return;
		var job = ply.RPJob;
		body.Controller.WalkSpeed = job.WalkSpeed > 0 ? job.WalkSpeed : WhiteRP.Config.WalkSpeed;
		body.Controller.RunSpeed = job.RunSpeed > 0 ? job.RunSpeed : WhiteRP.Config.RunSpeed;
		RPDrugs.Show( Scene, ply );
		if ( ply.RPDrugged )
		{
			body.Controller.WalkSpeed *= ply.RPDrugSpeed;
			body.Controller.RunSpeed *= ply.RPDrugSpeed;
		}
		if ( !ply.RPStunned ) return;
		body.Controller.WalkSpeed *= 0.4f;
		body.Controller.RunSpeed *= 0.35f;
	}

	void Local.IPlayerEvents.OnMove( ref bool allowMovement )
	{
		if ( PlayerData.For( Connection.Local ) is { RPFrozen: true } ) allowMovement = false;
	}

	/// <summary>WhiteRP draws its own version of these elements.</summary>
	void IHudEvents.OnHudVisibility( ref HudElement hidden )
	{
		if ( WhiteRP.Config.HudEnabled ) hidden |= HudElement.Vitals | HudElement.Ammo | HudElement.Scoreboard;
	}

	// ------------------------------------------------------------------ Joining and saving

	internal static void Install( PlayerData ply, long steamId )
	{
		ply.RPHostSteamId = steamId;
		var profile = RPProfile.Read( steamId, out var failed );
		ply.RPSaveBlocked = failed;
		if ( failed ) Log.Error( $"[WhiteRP] Profile {steamId} could not be read: it is left untouched, fix it by hand." );

		ply.RPMoney = profile?.Money ?? WhiteRP.Config.StartingMoney;
		ply.RPCustomName = profile?.RPName;
		ply.RPJobCommand = WhiteRP.DefaultJob.Command;
		ply.RPLicense = WhiteRP.DefaultJob.HasLicense;
		ply.RPNextPay = WhiteRP.Config.PayDelay;
		ply.RPDirty = profile is null;
		ply.RPActive = 0;
		if ( profile?.JailLeft > 0 ) { ply.RPArrested = true; ply.RPJailLeft = profile.JailLeft; }
		RPAdmin.Refresh( ply );
	}

	internal static void Save( PlayerData ply )
	{
		// The jail time goes down all the time: keep it up to date
		if ( ply.RPHostSteamId == 0 || !(ply.RPDirty || ply.RPArrested) || ply.RPSaveBlocked ) return;
		try
		{
			new RPProfile { SteamName = ply.Network.Owner?.DisplayName, RPName = ply.RPCustomName, Money = ply.RPMoney + ply.RPHeld, JailLeft = ply.RPArrested ? Math.Max( 0, ply.RPJailLeft ) : 0 }.Write( ply.RPHostSteamId );
			ply.RPDirty = false;
		}
		catch ( Exception e )
		{
			Log.Error( e, $"[WhiteRP] Saving {ply.RPHostSteamId} failed, trying again soon" );
		}
	}

	void SaveAll()
	{
		foreach ( var ply in PlayerData.All.ToArray() ) Save( ply );
	}

	void Global.IConnectionEvents.OnPlayerJoined( PlayerData ply )
	{
		if ( ply.Network.Owner is not { } owner ) return;
		Prepare();
		if ( ply.RPHostSteamId == 0 ) Install( ply, (long)owner.SteamId );
		WhiteRP.HookRun( new RPEvent { Name = "PlayerInitialSpawn", Player = ply } );
	}

	void Global.IConnectionEvents.OnPlayerLeft( PlayerData ply )
	{
		Save( ply );
		WhiteRP.HookRun( new RPEvent { Name = "PlayerDisconnected", Player = ply } );
		RPWorld.Current?.FreeAll( ply.RPSteamId );
		// Contracts cancelled, cheques refunded and bag emptied before removing their objects
		RPHits.Forget( ply );
		if ( WhiteRP.Body( ply ) is { } body ) RPBag.Empty( ply, body.WorldPosition );
		foreach ( var cheque in RPShop.Items( ply ).OfType<RPCheque>().ToArray() ) cheque.Remove();
		if ( WhiteRP.Config.RemoveOnDisconnect )
		{
			RPShop.RemoveAll( ply );
			var builds = RPShop.RemoveBuilds( ply.Network.OwnerId );
			if ( WhiteRP.Config.Logging ) Log.Info( $"[WhiteRP] {ply.RPName} left: {builds} props removed" );
		}
		if ( ply.RPJob.Mayor )
		{
			ply.RPJobCommand = WhiteRP.DefaultJob.Command;
			RPWorld.Current?.OnMayorLeft();
		}
		Save( ply );
	}

	// ------------------------------------------------------------------ Life and death

	void Global.IPlayerEvents.OnPlayerRespawning( PlayerRespawnEvent e )
	{
		if ( e.PlayerData.IsValid() && RPWorld.Current?.JobSpawn( e.PlayerData ) is { } spawn ) e.SpawnLocation = e.SpawnLocation.WithPosition( spawn );
	}

	/// <summary>WhiteRP gives the weapons itself, to know which ones come from the job.</summary>
	void Global.IPlayerEvents.OnPlayerLoadout( PlayerLoadoutEvent e )
	{
		if ( e.Player.PlayerData is not { } ply || !ply.IsValid() ) return;
		e.Items = new();
		e.Cancelled = true;
		ply.RPJobWeapons.Clear();
		ply.RPConfiscated.Clear();
		ply.RPStunTime = 0;
		RPDrugs.Clear( ply );
		RPActions.GiveWeapons( ply, e.Player );
	}

	void Global.IPlayerEvents.OnPlayerSpawned( Player body )
	{
		if ( !Networking.IsHost || body.PlayerData is not { } ply || !ply.IsValid() ) return;
		ply.RPHunger = 100;
		RPActions.ApplyBody( body, ply.RPJob, true );
		if ( ply.RPJob.Clothes.Count > 0 ) RPActions.Dress( ply, body );

		if ( ply.RPJob.PlayerSpawn is { } custom )
		{
			try { custom( ply ); }
			catch ( Exception e ) { Log.Error( e, $"[WhiteRP] Error in the PlayerSpawn of {ply.RPJob.Name}" ); }
		}
		WhiteRP.HookRun( new RPEvent { Name = "PlayerSpawn", Player = ply, Job = ply.RPJob } );
	}

	void Global.IPlayerEvents.OnPlayerDied( Player body, PlayerDiedParams args )
	{
		if ( !Networking.IsHost || body.PlayerData is not { } ply || !ply.IsValid() ) return;
		var killer = args.Instigator.IsValid() ? args.Instigator.Root.GetComponent<Player>()?.PlayerData : null;
		WhiteRP.HookRun( new RPEvent { Name = "PlayerDeath", Player = ply, Target = killer } );
		RPHits.OnDeath( ply, killer );
		if ( WhiteRP.Config.DropBagOnDeath ) RPBag.Empty( ply, body.WorldPosition );

		var lost = Math.Min( WhiteRP.Config.DeathFee, ply.RPMoney );
		if ( !WhiteRP.Config.DropMoneyOnDeath || lost <= 0 || !RPActions.Take( ply, lost ) ) return;
		RPShop.SpawnMoney( lost, body.WorldPosition + Vector3.Up * 20 );
	}

	void Component.IDamageable.IEvents.OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( !Networking.IsHost || !e.Victim.IsValid() || e.Victim.GetComponent<Player>()?.PlayerData is not { } ply || !ply.IsValid() ) return;
		if ( ply.RPAfk && WhiteRP.Config.AfkProtected ) e.Cancelled = true;
		if ( ply.RPDrugged ) e.AcceptedDamage *= 1 - ply.RPDrugGuard;
	}

	void Global.IPlayerEvents.OnPlayerPickup( PlayerPickupEvent e )
	{
		if ( !Networking.IsHost || !e.Player.IsValid() ) return;
		// A dead player would pick up what falls from their bag, and everything would disappear with the body
		if ( e.Player.Health < 1 || e.Player.PlayerData is { RPArrested: true } ) e.Cancelled = true;
	}

	/// <summary>The weapons of the job cannot be dropped: changing job would create endless copies.</summary>
	void Global.IPlayerEvents.OnPlayerDrop( PlayerDropEvent e )
	{
		if ( !e.Weapon.IsValid() || e.Player.PlayerData is not { } ply || !ply.RPJobWeapons.Contains( e.Weapon.GameObject.Id ) ) return;
		e.Cancelled = true;
		RPActions.Refuse( ply, L( "weapon_job" ) );
	}

	/// <summary>Players build with props. Weapons, entities, NPCs and copies are for admins.</summary>
	void Global.ISpawnEvents.OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Player is null || Permissions.Has( e.Player, Permissions.Admin ) ) return;
		var ply = PlayerData.For( e.Player );
		if ( e.Spawner is PropSpawner or BuilderSpawner && WhiteRP.Config.PropSpawning && ply is { RPArrested: false } ) return;
		e.Cancelled = true;
		RPActions.Refuse( ply, L( "spawn_admin" ) );
	}

	void IChatEvent.OnChatMessage( ChatMessageEvent e )
	{
		if ( !Networking.IsHost || e.Sender is null || string.IsNullOrWhiteSpace( e.Message ) ) return;
		if ( PlayerData.For( e.Sender ) is not { } ply || !ply.IsValid() ) return;

		e.Suppress = true;
		if ( !e.Message.StartsWith( '/' ) ) RPAfk.Active( ply );
		if ( e.Message.StartsWith( '/' ) ) RPCommands.Run( ply, e.Message );
		else RPChat.Say( ply, e.Message, "chat_say", WhiteRP.Config.AllTalk ? 0 : WhiteRP.Config.TalkDistance );
	}

	public override void Dispose()
	{
		if ( _ready && Networking.IsHost ) SaveAll();
		base.Dispose();
	}
}
