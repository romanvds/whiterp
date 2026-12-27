/// <summary>
/// What is kept of a player between two games. Host only.
/// </summary>
public class RPProfile
{
	const string Folder = "whiterp/players";

	public string SteamName { get; set; }
	public string RPName { get; set; }
	public long Money { get; set; }
	/// <summary>Seconds of jail left: disconnecting does not set you free.</summary>
	public float JailLeft { get; set; }

	internal static string PathFor( long steamId ) => $"{Folder}/{steamId}.json";

	/// <summary>
	/// A new player gives null without an error. An unreadable profile gives null with failed = true.
	/// </summary>
	public static RPProfile Read( long steamId, out bool failed )
	{
		failed = false;
		var path = PathFor( steamId );
		if ( !FileSystem.Data.FileExists( path ) && !FileSystem.Data.FileExists( path + ".copie" ) ) return null;

		// The copy is written first: if the server stopped while writing, one of the two is good
		foreach ( var file in new[] { path, path + ".copie" } )
		{
			try
			{
				if ( !FileSystem.Data.FileExists( file ) ) continue;
				var profile = Json.Deserialize<RPProfile>( FileSystem.Data.ReadAllText( file ) );
				if ( profile is not null && profile.Money >= 0 ) return profile;
			}
			catch ( Exception e )
			{
				Log.Warning( $"[WhiteRP] {file} could not be read: {e.Message}" );
			}
		}

		failed = true;
		return null;
	}

	public void Write( long steamId )
	{
		FileSystem.Data.CreateDirectory( Folder );
		var json = Json.Serialize( this );
		FileSystem.Data.WriteAllText( PathFor( steamId ) + ".copie", json );
		FileSystem.Data.WriteAllText( PathFor( steamId ), json );
	}

	internal static void Delete( long steamId )
	{
		foreach ( var file in new[] { PathFor( steamId ), PathFor( steamId ) + ".copie" } )
			if ( FileSystem.Data.FileExists( file ) ) FileSystem.Data.DeleteFile( file );
	}
}
