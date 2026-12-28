/// <summary>
/// The bag: everyone can store a few objects and weapons found on the ground. The host keeps the content, the player only sees the names.
/// </summary>
public static class RPBag
{
	/// <summary>An object keeps its whole state: it is only disabled. A weapon is made again with the bullets it had.</summary>
	internal sealed class Entry
	{
		public string Name;
		public RPItem Item;
		public string Prefab;
		public int Clip;
		public bool Gone => Prefab is null && (!Item.IsValid() || Item.Gone);
	}

	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	/// <summary>A weapon on the ground is thin: take what lies very close to the point being looked at.</summary>
	static GameObject Near( Player body )
	{
		var eyes = body.EyeTransform;
		var point = Game.SceneTrace.Ray( eyes.Position, eyes.Position + eyes.Forward * 150 ).IgnoreGameObjectHierarchy( body.GameObject ).Run().EndPosition;
		return Game.ActiveScene.GetAll<RPItem>().Where( x => !x.Gone && x.CanStore ).Select( x => x.GameObject )
			.Concat( Game.ActiveScene.GetAll<BaseCombatWeapon>().Where( x => x.GameObject.Root == x.GameObject ).Select( x => x.GameObject ) )
			.Where( x => x.GetBounds().ClosestPoint( point ).Distance( point ) < 8 ).MinBy( x => x.WorldPosition.Distance( point ) );
	}

	static bool Fits( GameObject go ) => go.IsValid() && (go.GetComponentInParent<RPItem>() is not null || go.GetComponentInParent<BaseCombatWeapon>() is not null);

	/// <summary>Stores what the player aims at. Every rule is checked.</summary>
	public static bool Store( PlayerData ply, GameObject target )
	{
		if ( !Networking.IsHost || !ply.IsValid() ) return false;
		if ( ply.RPArrested ) return Refuse( "in_jail" );
		if ( WhiteRP.Config.BagSize <= 0 ) return Refuse( "not_allowed" );
		if ( WhiteRP.Body( ply ) is not { } body ) return Refuse( "dead" );

		if ( !Fits( target ) ) target = Near( body );
		var item = target.IsValid() ? target.GetComponentInParent<RPItem>() : null;
		var weapon = target.IsValid() && item is null ? target.GetComponentInParent<BaseCombatWeapon>() : null;
		var go = item?.GameObject ?? weapon?.GameObject;
		if ( !go.IsValid() || go.IsDestroyed ) return Refuse( "Look at an object up close." );
		if ( go.WorldPosition.Distance( body.EyeTransform.Position ) > 200 ) return Refuse( "Look at an object up close." );
		if ( item.IsValid() && (item.Gone || !item.CanStore) ) return Refuse( "This does not fit in the bag." );
		// A weapon carried by someone, or mounted on a build, cannot be picked up
		if ( weapon.IsValid() && (weapon is RPToolWeapon || go.Root != go || string.IsNullOrEmpty( go.PrefabInstanceSource )) ) return Refuse( "This does not fit in the bag." );
		if ( item.IsValid() && item.OwnerId != 0 && item.OwnerId != ply.RPSteamId && item.CanChangeOwner && !WhiteRP.Config.BagSteal ) return Refuse( "This object is not yours." );
		if ( ply.RPBagItems.Count >= WhiteRP.Config.BagSize ) return Refuse( "Your bag is full: {0} objects.", WhiteRP.Config.BagSize );

		var e = new RPEvent { Name = "PlayerCanStore", Player = ply, Target = item?.Owner, Object = go };
		if ( !WhiteRP.HookRun( e ) || !WhiteRP.HookRun( e = new RPEvent { Name = "PlayerCanPocket", Player = ply, Target = item?.Owner, Object = go } ) ) return Refuse( e.Reason ?? "not_allowed" ); // the second is its older name

		var name = item.IsValid() ? Put( ply, item ) : Put( ply, weapon );
		RPActions.Notify( ply, L( "In your bag: {0} ({1}/{2})", name, ply.RPBagItems.Count, WhiteRP.Config.BagSize ), "backpack" );
		return true;

		bool Refuse( string key, params object[] args )
		{
			RPActions.Refuse( ply, L( key, args ) );
			return false;
		}
	}

	internal static string Put( PlayerData ply, RPItem item )
	{
		if ( item.CanChangeOwner )
		{
			item.OwnerId = ply.RPSteamId;
			item.OwnerName = ply.RPName;
		}
		Show( item, false );
		return Add( ply, new() { Name = item.Count > 1 ? $"{item.Title} x{item.Count}" : item.Title, Item = item } );
	}

	internal static string Put( PlayerData ply, BaseCombatWeapon weapon )
	{
		var entry = new Entry { Name = RPActions.NameOf( weapon ), Prefab = weapon.GameObject.PrefabInstanceSource, Clip = weapon.Clip1 };
		weapon.GameObject.Enabled = false; // nobody picks it up before it disappears
		weapon.DestroyGameObject();
		return Add( ply, entry );
	}

	static string Add( PlayerData ply, Entry entry )
	{
		ply.RPBagItems.Add( entry );
		Refresh( ply );
		return entry.Name;
	}

	static void Show( RPItem item, bool visible )
	{
		if ( item.Network.Active ) item.Network.DropOwnership();
		item.GameObject.Enabled = visible;
		if ( item.Network.Active ) item.Network.Refresh();
	}

	/// <summary>Takes an object out in front of the player. Without a number: the last one stored.</summary>
	public static bool TakeOut( PlayerData ply, int index = -1 )
	{
		if ( !Networking.IsHost || !ply.IsValid() || ply.RPArrested ) return false;
		Clean( ply );
		if ( WhiteRP.Body( ply ) is not { } body ) { RPActions.Refuse( ply, L( "dead" ) ); return false; }
		if ( ply.RPBagItems.Count == 0 ) { RPActions.Refuse( ply, L( "Your bag is empty." ) ); return false; }
		if ( index < 0 ) index = ply.RPBagItems.Count - 1;
		return index < ply.RPBagItems.Count && TakeOut( ply, index, RPShop.Place( body ) );
	}

	internal static bool TakeOut( PlayerData ply, int index, Vector3 position )
	{
		var entry = ply.RPBagItems[index];
		if ( entry.Prefab is not null )
		{
			if ( RPShop.SpawnWeapon( entry.Prefab, position ) is not { } go ) return false;
			if ( entry.Clip >= 0 && go.GetComponent<BaseCombatWeapon>( true ) is { } weapon ) weapon.Clip1 = entry.Clip;
		}
		else if ( !entry.Gone )
		{
			entry.Item.WorldPosition = position;
			entry.Item.Transform.ClearInterpolation();
			Show( entry.Item, true );
			if ( entry.Item.GetComponent<Rigidbody>() is { } body ) body.Velocity = body.AngularVelocity = Vector3.Zero;
		}
		ply.RPBagItems.RemoveAt( index );
		Refresh( ply );
		return true;
	}

	/// <summary>Everything falls on the ground: on death, or when the player leaves.</summary>
	internal static void Empty( PlayerData ply, Vector3 position )
	{
		Clean( ply );
		for ( var i = ply.RPBagItems.Count - 1; i >= 0; i-- )
			TakeOut( ply, i, position + new Vector3( Game.Random.Float( -18, 18 ), Game.Random.Float( -18, 18 ), 20 + i * 4 ) );
		ply.RPBagItems.Clear();
		Refresh( ply );
	}

	/// <summary>Forgets the objects that no longer exist.</summary>
	internal static void Clean( PlayerData ply )
	{
		if ( ply.RPBagItems.RemoveAll( x => x.Gone ) > 0 ) Refresh( ply );
	}

	static void Refresh( PlayerData ply )
	{
		ply.RPBag.Clear();
		foreach ( var entry in ply.RPBagItems ) ply.RPBag.Add( entry.Name );
	}

	// ------------------------------------------------------------------ Police

	/// <summary>What a search finds in the bag: weapons, crates of weapons and illegal objects.</summary>
	internal static IEnumerable<string> Suspicious( PlayerData ply ) =>
		ply.RPBagItems.Where( x => !x.Gone && (x.Prefab is not null || x.Item is RPCrate || x.Item.Definition?.Illegal == true) ).Select( x => x.Name );

	/// <summary>Takes the weapons, to give back later, and destroys the illegal objects. Returns the number of objects taken.</summary>
	internal static int Seize( PlayerData ply )
	{
		var taken = ply.RPBagItems.Where( x => !x.Gone && (x.Prefab is not null || x.Item.Definition?.Illegal == true) ).ToList();
		foreach ( var entry in taken )
		{
			ply.RPBagItems.Remove( entry );
			if ( entry.Prefab is not null ) ply.RPConfiscated.Add( (entry.Prefab, entry.Clip) );
			else entry.Item.Remove();
		}
		Refresh( ply );
		return taken.Count;
	}

	// ------------------------------------------------------------------ On the client

	/// <summary>Shows the player the list of what is in their bag.</summary>
	public static void Open( PlayerData ply )
	{
		if ( ply?.Network.Owner is not { } owner ) return;
		using ( Rpc.FilterInclude( owner ) ) RpcOpen();
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void RpcOpen() => WhiteRPUI.RPInterface.OpenBag();
}
