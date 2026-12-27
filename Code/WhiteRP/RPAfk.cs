/// <summary>
/// Away mode: no salary and no hunger. Moving, typing or running a command ends it. Host only.
/// </summary>
public static class RPAfk
{
	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	/// <summary>/afk: you have to stand still for a few seconds, so that it cannot be used in the middle of a fight.</summary>
	internal static void Toggle( PlayerData ply )
	{
		if ( ply.RPAfk ) { Active( ply ); return; }
		if ( ply.RPArrested ) { RPActions.Refuse( ply, L( "in_jail" ) ); return; }
		RPWork.Start( ply, L( "Going AFK" ), WhiteRP.Config.AfkDelay, () => Set( ply, true ) );
	}

	internal static void Set( PlayerData ply, bool afk )
	{
		if ( ply.RPAfk == afk ) return;
		ply.RPAfk = afk;
		Remember( ply );
		if ( afk ) RPHits.Drop( ply );
		if ( !afk ) RPActions.Notify( ply, L( "Welcome back." ), "bedtime_off" );
		WhiteRP.HookRun( new RPEvent { Name = afk ? "PlayerAfk" : "PlayerBack", Player = ply } );
	}

	/// <summary>The player just did something.</summary>
	internal static void Active( PlayerData ply )
	{
		ply.RPActive = 0;
		Set( ply, false );
	}

	static void Remember( PlayerData ply )
	{
		if ( WhiteRP.Body( ply ) is not { } body ) return;
		ply.RPLastPlace = body.WorldPosition;
		ply.RPLastLook = body.EyeTransform.Rotation;
	}

	internal static void Tick( PlayerData ply )
	{
		if ( ply.RPArrested ) { Active( ply ); return; }
		if ( WhiteRP.Body( ply ) is { } body && (body.WorldPosition.Distance( ply.RPLastPlace ) > 40 || body.EyeTransform.Rotation.Distance( ply.RPLastLook ) > 15) )
		{
			Remember( ply );
			Active( ply );
		}

		var config = WhiteRP.Config;
		if ( !ply.RPAfk && config.AfkTime > 0 && ply.RPActive > config.AfkTime ) Set( ply, true );
		// A limited slot is given back to the others
		if ( !ply.RPAfk || config.AfkDemoteTime <= 0 || ply.RPActive < config.AfkDemoteTime ) return;
		var job = ply.RPJob;
		if ( job == WhiteRP.DefaultJob || !job.CanDemote || RPActions.Slots( job ) <= 0 ) return;
		if ( RPActions.ChangeJob( ply, WhiteRP.DefaultJob, true, out _ ) ) WhiteRP.NotifyAll( L( "{0} was away for too long and is no longer {1}.", ply.RPName, job.Label ), "bedtime" );
	}
}
