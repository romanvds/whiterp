using Sandbox.Mapping;

/// <summary>
/// The state of the city: laws, curfew, agendas, lottery, jail and doors.
/// The host decides, players only see the result.
/// </summary>
public sealed partial class RPWorld : Component, ICleanupEvents
{
	public static RPWorld Current => Game.ActiveScene?.Get<RPWorld>();

	[Sync( SyncFlags.FromHost )] public NetList<string> Laws { get; set; } = new();
	[Sync( SyncFlags.FromHost )] public bool Lockdown { get; set; }
	[Sync( SyncFlags.FromHost )] public NetDictionary<string, string> AgendaTexts { get; set; } = new();
	[Sync( SyncFlags.FromHost )] public string Announcement { get; set; }
	/// <summary>
	/// The settings used for this map: their name, "" if there are none, null while the map loads.
	/// Somebody who joins during the loading can receive another map name from the engine, and keep it.
	/// </summary>
	[Sync( SyncFlags.FromHost )] public string City { get; set; }

	RealTimeUntil _nextLockdown;
	RealTimeUntil _announcementEnd;
	bool _lotteryRunning;

	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	// ------------------------------------------------------------------ Mayor

	/// <summary>A law as it is read: the default ones follow the language of the server, those of the mayor stay as they are.</summary>
	public static string LawText( string law ) => WhiteRP.Config.DefaultLaws.Contains( law ) ? RPLanguage.Get( law ) : law;

	internal void ResetLaws()
	{
		Laws.Clear();
		foreach ( var law in WhiteRP.Config.DefaultLaws.Take( WhiteRP.Config.MaxLaws ) ) Laws.Add( law );
	}

	internal bool SetLockdown( bool active, out string reason )
	{
		reason = null;
		if ( active == Lockdown ) { reason = L( active ? "lockdown_already" : "lockdown_none" ); return false; }
		if ( active && _nextLockdown > 0 ) { reason = L( "wait", MathF.Ceiling( _nextLockdown ) ); return false; }
		if ( !WhiteRP.HookRun( new RPEvent { Name = active ? "LockdownStarted" : "LockdownEnded" } ) ) { reason = L( "not_allowed" ); return false; }

		Lockdown = active;
		if ( !active ) _nextLockdown = WhiteRP.Config.LockdownDelay;
		WhiteRP.NotifyAll( L( active ? "lockdown_start" : "lockdown_end" ), "campaign" );
		return true;
	}

	internal void OnMayorLeft()
	{
		if ( PlayerData.All.Any( x => x.RPJob.Mayor ) ) return;
		if ( Lockdown ) SetLockdown( false, out _ );
		RPLawBoard.RemoveAll();
		ResetLaws();
	}

	internal void Announce( string text )
	{
		Announcement = text;
		_announcementEnd = 10;
	}

	internal bool StartLottery( PlayerData mayor, long cost, out string reason )
	{
		var config = WhiteRP.Config;
		reason = null;
		if ( _lotteryRunning ) { reason = L( "lottery_running" ); return false; }
		if ( cost < config.MinLotteryCost || cost > config.MaxLotteryCost )
		{
			reason = L( "lottery_cost", WhiteRP.FormatMoney( config.MinLotteryCost ), WhiteRP.FormatMoney( config.MaxLotteryCost ) );
			return false;
		}

		_lotteryRunning = true;
		var paid = new List<PlayerData>();
		RPVotes.Ask( L( "lottery_ask", WhiteRP.FormatMoney( cost ) ), PlayerData.All, ( ply, yes ) =>
		{
			if ( !yes ) return;
			if ( RPActions.Take( ply, cost ) ) paid.Add( ply );
			else RPActions.Refuse( ply, L( "need_money", WhiteRP.FormatMoney( cost ) ) );
		}, () =>
		{
			_lotteryRunning = false;
			var players = paid.Where( x => x.IsValid() ).ToList();
			if ( players.Count == 0 ) { WhiteRP.NotifyAll( L( "lottery_nobody" ), "confirmation_number" ); return; }

			var winner = Game.Random.FromList( players );
			var pot = cost * paid.Count;
			RPActions.Give( winner, pot );
			WhiteRP.NotifyAll( L( "lottery_won", winner.RPName, WhiteRP.FormatMoney( pot ) ), "confirmation_number" );
		} );
		return true;
	}

	/// <summary>An admin cleanup keeps the city and its doors.</summary>
	void ICleanupEvents.OnCleaningUp( CleanupEvent e ) => e.Objects.RemoveAll( x => x.IsValid() && (x.GetComponent<RPWorld>() is not null || x.GetComponentInParent<RPMapDoor>( true ) is not null) );

	internal void Tick()
	{
		if ( !string.IsNullOrEmpty( Announcement ) && _announcementEnd <= 0 ) Announcement = null;
		RPWork.Tick();
	}

	// ------------------------------------------------------------------ Settings of each map

	class MapData
	{
		public List<Vector3> Jail { get; set; } = new();
		public Dictionary<string, Vector3> Spawns { get; set; } = new();
		/// <summary>Door position to the name of the group.</summary>
		public Dictionary<string, string> DoorGroups { get; set; } = new();
		/// <summary>Doors nobody can buy.</summary>
		public List<string> Unownable { get; set; } = new();
	}

	MapData _map = new();

	static string MapFile
	{
		get
		{
			var number = RPMapSetup.WorkshopNumber( Networking.MapName );
			var name = new string( (RPMapSetup.Current?.Name ?? (number != 0 ? number.ToString() : Networking.MapName) ?? "").Select( x => char.IsAsciiLetterOrDigit( x ) ? x : '_' ).ToArray() );
			return $"whiterp/maps/{(name.Length == 0 ? "map" : name)}.json";
		}
	}

	internal void LoadMap()
	{
		_map = new();
		try
		{
			if ( FileSystem.Data.FileExists( MapFile ) ) _map = Json.Deserialize<MapData>( FileSystem.Data.ReadAllText( MapFile ) ) ?? new();
		}
		catch ( Exception e ) { Log.Warning( $"[WhiteRP] {MapFile} could not be read: {e.Message}" ); }
	}

	void SaveMap()
	{
		FileSystem.Data.CreateDirectory( "whiterp/maps" );
		FileSystem.Data.WriteAllText( MapFile, Json.Serialize( _map ) );
	}

	List<Vector3> Jail => _map.Jail.Count > 0 ? _map.Jail : RPMapSetup.Current?.Jail ?? new();
	internal bool HasJail => Jail.Count > 0;
	internal Vector3? JailPosition() => Jail is { Count: > 0 } places ? Game.Random.FromList( places ) : null;

	internal void SetJail( Vector3 position, bool add )
	{
		if ( !add ) _map.Jail.Clear();
		_map.Jail.Add( position );
		SaveMap();
	}

	/// <summary>Where to spawn this player. Null = normal spawn point of the map.</summary>
	internal Vector3? JobSpawn( PlayerData ply )
	{
		if ( ply.RPArrested && WhiteRP.Config.RespawnInJail && JailPosition() is { } jail ) return jail;
		if ( _map.Spawns.TryGetValue( ply.RPJob.Command, out var spawn ) ) return spawn;
		return RPMapSetup.Current is { } map && map.Spawns.TryGetValue( ply.RPJob.Command, out var usual ) ? usual : null;
	}

	/// <summary>Same as JobSpawn, with a spawn point of the map if nothing is set.</summary>
	internal Vector3? SpawnFor( PlayerData ply )
	{
		if ( JobSpawn( ply ) is { } spawn ) return spawn;
		var points = SpawnPoint.GetAllByPriority( Scene );
		return points.Count > 0 ? points[0].WorldPosition : null;
	}

	internal void SetSpawn( RPJob job, Vector3? position )
	{
		if ( position is { } spawn ) _map.Spawns[job.Command] = spawn;
		else _map.Spawns.Remove( job.Command );
		SaveMap();
	}
}
