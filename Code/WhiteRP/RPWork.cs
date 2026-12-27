/// <summary>
/// The actions that take time: lockpicking, ramming, confiscating. Moving or changing item cancels them. Host only.
/// </summary>
public static class RPWork
{
	sealed class Work
	{
		public PlayerData Player;
		public Vector3 From;
		public BaseCombatWeapon Held;
		public Func<bool> Still;
		public Action Done;
		public string Sound;
		public RealTimeUntil NextSound;
	}

	static readonly List<Work> _all = new();

	static BaseCombatWeapon Held( Player body ) => body.GetComponent<PlayerInventory>()?.ActiveWeapon;

	internal static bool Start( PlayerData ply, string label, float seconds, Action done, Func<bool> still = null, string sound = null )
	{
		if ( !Networking.IsHost || done is null || WhiteRP.Body( ply ) is not { } body || ply.RPWorking ) return false;
		_all.RemoveAll( x => x.Player == ply );
		_all.Add( new() { Player = ply, From = body.WorldPosition, Held = Held( body ), Still = still, Done = done, Sound = sound, NextSound = 0.3f } );
		ply.RPWorkLabel = label;
		ply.RPWorkTime = Math.Max( 0.05f, seconds );
		ply.RPWorkLeft = ply.RPWorkTime;
		return true;
	}

	static bool Continues( Work work )
	{
		if ( work.Player.RPArrested || WhiteRP.Body( work.Player ) is not { } body ) return false;
		return body.WorldPosition.Distance( work.From ) <= 40 && Held( body ) == work.Held && work.Still?.Invoke() != false;
	}

	internal static void Tick()
	{
		_all.RemoveAll( x => !x.Player.IsValid() );
		foreach ( var work in _all.ToArray() )
		{
			try
			{
				var ok = Continues( work );
				if ( ok && work.Player.RPWorkLeft > 0 )
				{
					if ( work.Sound is null || work.NextSound > 0 ) continue;
					work.NextSound = Game.Random.Float( 0.7f, 1.3f );
					WhiteRP.PlaySound( work.Sound, WhiteRP.Body( work.Player ).EyeTransform.Position, 0.6f, Game.Random.Float( 0.85f, 1.2f ) );
					continue;
				}

				_all.Remove( work );
				work.Player.RPWorkLabel = null;
				if ( ok ) work.Done();
				else RPActions.Refuse( work.Player, RPLanguage.Get( "work_failed" ) );
			}
			catch ( Exception e )
			{
				_all.Remove( work );
				work.Player.RPWorkLabel = null;
				Log.Error( e, "[WhiteRP] Error at the end of a timed action" );
			}
		}
	}

	internal static void Reset() => _all.Clear();
}
