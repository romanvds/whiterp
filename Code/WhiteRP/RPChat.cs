/// <summary>
/// The RP chat: only players close enough can read a normal message.
/// </summary>
public static class RPChat
{
	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	public static void SendAll( string text ) => RpcLine( default, text );

	public static void SendTo( IEnumerable<PlayerData> players, string text, PlayerData sender = null )
	{
		var connections = players.Where( x => x.IsValid() ).Select( x => x.Network.Owner ).Where( x => x is not null ).Distinct().ToList();
		if ( connections.Count == 0 ) return;
		using ( Rpc.FilterInclude( connections ) ) RpcLine( sender.IsValid() ? sender.Network.OwnerId : default, text );
	}

	/// <summary>Sends to those within voice range. Modules check the message first.</summary>
	public static void Say( PlayerData ply, string text, string phrase, float distance )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return;
		var e = new RPEvent { Name = "PlayerSay", Player = ply, Text = text };
		if ( !WhiteRP.HookRun( e ) ) return;

		var line = L( phrase, ply.RPName, e.Text );
		if ( distance <= 0 ) { SendTo( PlayerData.All, line, ply ); return; }

		// Dead or not spawned yet: nobody is nearby
		var from = WhiteRP.Body( ply )?.WorldPosition;
		SendTo( PlayerData.All.Where( x => x == ply || from is { } here && WhiteRP.Body( x ) is { } body && body.WorldPosition.Distance( here ) <= distance ), line, ply );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void RpcLine( Guid sender, string text )
	{
		if ( Application.IsDedicatedServer ) { Log.Info( $"[Tchat] {text}" ); return; }
		if ( sender != default && Connection.Find( sender ) is { } from && Sandbox.Platform.VoiceChat.IsMuted( from ) ) return;
		Sandbox.Platform.Chat.AddText( text );
	}
}
