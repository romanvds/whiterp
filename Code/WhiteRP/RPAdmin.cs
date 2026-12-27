/// <summary>
/// The ranks. They come from whiterp_config/admins.server.csx, then from those given in game.
/// </summary>
public static class RPAdmin
{
	const string SavedFile = "whiterp/ranks.json";

	static readonly RPRank _user = new() { Name = "user", Title = "Player" };
	static readonly RPRank _owner = new() { Name = "superadmin", Title = "Superadmin", Color = "#e0a33c", Level = 3, Permissions = new() { "*" }, SandboxAdmin = true };

	static readonly Dictionary<long, string> _fromFile = new();
	static Dictionary<long, string> _saved = new();

	public static RPRank Rank( string name ) => WhiteRP.Ranks.FirstOrDefault( x => WhiteRP.Same( x.Name, name ) )
		?? (WhiteRP.Same( name, _owner.Name ) ? _owner : _user);

	internal static void ClearFromFile() => _fromFile.Clear();

	internal static void SetFromFile( string steamId, string rank )
	{
		if ( !long.TryParse( steamId?.Trim(), out var id ) || id < 76561190000000000 )
			throw new ArgumentException( $"'{steamId}' is not a SteamID64: it has 17 digits and starts with 7656" );
		_fromFile[id] = rank;
	}

	internal static void Load()
	{
		_saved = new();
		try
		{
			if ( FileSystem.Data.FileExists( SavedFile ) )
				_saved = Json.Deserialize<Dictionary<long, string>>( FileSystem.Data.ReadAllText( SavedFile ) ) ?? new();
		}
		catch ( Exception e ) { Log.Warning( $"[WhiteRP] {SavedFile} could not be read: {e.Message}" ); }
	}

	/// <summary>Puts everybody's rank back. Host only.</summary>
	internal static void Refresh()
	{
		foreach ( var ply in PlayerData.All.ToArray() ) Refresh( ply );
	}

	internal static void Refresh( PlayerData ply )
	{
		// Whoever hosts the game from their own client is its owner
		var name = _fromFile.GetValueOrDefault( ply.RPSteamId ) ?? _saved.GetValueOrDefault( ply.RPSteamId )
			?? (ply.Network.Owner?.IsHost == true ? _owner.Name : _user.Name);

		ply.RPRankName = Rank( name ).Name;
		Permissions.Refresh( ply );
	}

	internal static bool SetSaved( PlayerData target, string rank, out string reason )
	{
		reason = null;
		if ( _fromFile.ContainsKey( target.RPSteamId ) ) { reason = L( "rank_in_file" ); return false; }
		if ( rank == _user.Name ) _saved.Remove( target.RPSteamId );
		else _saved[target.RPSteamId] = rank;
		FileSystem.Data.CreateDirectory( "whiterp" );
		FileSystem.Data.WriteAllText( SavedFile, Json.Serialize( _saved ) );
		Refresh( target );
		return true;
	}

	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	public static bool Can( PlayerData ply, string permission ) => ply.IsValid() && ply.RPRank.Can( permission );

	/// <summary>You can only act on yourself or on a lower rank.</summary>
	public static bool CanTarget( PlayerData ply, PlayerData target ) => ply == target || ply.RPRank.Level > target.RPRank.Level;

	/// <summary>For the kick and ban buttons of Sandbox: nobody acts on an equal or higher rank.</summary>
	public static bool CanTarget( Connection caller, Connection target )
		=> target is not null && !target.IsHost && (PlayerData.For( target ) is not { } b || !b.IsValid() || (PlayerData.For( caller ) is { } a && a.IsValid() && a != b && CanTarget( a, b )));

	/// <summary>Used by the permissions of Sandbox.</summary>
	public static bool IsSandboxAdmin( Connection connection ) => PlayerData.For( connection ) is { } ply && ply.IsValid() && ply.RPRank.SandboxAdmin;
	public static bool HasSandboxPermission( Connection connection, string permission ) => PlayerData.For( connection ) is { } ply && ply.IsValid() && ply.RPRank.Can( permission.Replace( "sandbox.", "" ) );
}
