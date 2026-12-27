using Sandbox.Mapping;

public sealed partial class RPWorld
{
	public const float Reach = 130;

	/// <summary>Door identifier to the names of the owners, or of the group.</summary>
	[Sync( SyncFlags.FromHost )] public NetDictionary<Guid, string> DoorOwners { get; set; } = new();
	[Sync( SyncFlags.FromHost )] public NetDictionary<Guid, string> DoorTitles { get; set; } = new();
	/// <summary>Doors nobody can buy, with or without a group.</summary>
	[Sync( SyncFlags.FromHost )] public NetDictionary<Guid, bool> DoorReserved { get; set; } = new();

	// Host only. The first of the list bought the door, the next ones were added by them.
	readonly Dictionary<Guid, List<long>> _owners = new();
	readonly Dictionary<Guid, int> _paid = new();

	static IEnumerable<Door> Pair( Door door )
	{
		yield return door;
		if ( door.LinkedDoor.IsValid() && door.LinkedDoor != door ) yield return door.LinkedDoor;
	}

	/// <summary>A double door is stored under a single name.</summary>
	static Guid DoorId( Door door ) => door.GetComponent<RPMapDoor>() is { } made ? made.Pair : Pair( door ).Select( x => x.GameObject.Id ).Min();

	static string Key( Door door )
	{
		var main = Pair( door ).MinBy( x => x.GameObject.Id );
		var p = main.GetComponent<RPMapDoor>()?.Closed ?? main.GameObject.WorldPosition;
		return $"{MathF.Round( p.x )} {MathF.Round( p.y )} {MathF.Round( p.z )}";
	}

	/// <summary>What the player looks at from up close: a door, another player or an object.</summary>
	public static GameObject LookingAt( Player body, float radius = 0 )
	{
		if ( !body.IsValid() ) return null;
		var eyes = body.EyeTransform;
		return Game.SceneTrace.Ray( eyes.Position, eyes.Position + eyes.Forward * Reach ).Radius( radius ).IgnoreGameObjectHierarchy( body.GameObject ).Run().GameObject;
	}

	/// <summary>The second try is wider: on a gate, the look goes between the bars.</summary>
	public static Door DoorAimed( Player body ) => LookingAt( body )?.GetComponentInParent<Door>() ?? LookingAt( body, 5 )?.GetComponentInParent<Door>();
	public static RPItem ItemAimed( Player body ) => LookingAt( body )?.GetComponentInParent<RPItem>();
	public static Player PlayerAimed( Player body ) => LookingAt( body )?.Root.GetComponent<Player>();

	// Reading, for everybody
	public string OwnerText( Door door ) => DoorOwners.TryGetValue( DoorId( door ), out var names ) ? names : null;
	public string TitleOf( Door door ) => DoorTitles.TryGetValue( DoorId( door ), out var title ) ? title : null;
	public bool IsReserved( Door door ) => DoorReserved.TryGetValue( DoorId( door ), out _ );

	public long Owner( Door door ) => _owners.TryGetValue( DoorId( door ), out var owners ) ? owners[0] : 0;

	/// <summary>The group chosen in game, otherwise the one of the area in maps.csx. "sale" and "none" are not groups.</summary>
	string GroupName( Door door )
	{
		if ( _map.DoorGroups.TryGetValue( Key( door ), out var name ) ) return name;
		if ( _map.Unownable.Contains( Key( door ) ) ) return "none";
		// A double door at the edge of an area: a single leaf inside is enough
		var places = Pair( door ).Select( x => x.GetComponent<RPMapDoor>()?.Closed ?? x.WorldPosition ).ToArray();
		return RPMapSetup.Current?.DoorAreas.FirstOrDefault( x => places.Any( x.Contains ) )?.Group;
	}

	RPGroup GroupOf( Door door ) => GroupName( door ) is { } name ? WhiteRP.DoorGroups.FirstOrDefault( x => WhiteRP.Same( x.Name, name ) ) : null;

	/// <summary>Can lock this door. Host only.</summary>
	public bool HasKey( PlayerData ply, Door door ) => _owners.TryGetValue( DoorId( door ), out var owners ) && owners.Contains( ply.RPSteamId )
		|| GroupOf( door ) is { } group && group.Jobs.Contains( ply.RPJob.Command );

	static PlayerData FindPlayer( long steamId ) => PlayerData.All.FirstOrDefault( x => x.RPSteamId == steamId );

	void UpdateNames( Guid id )
	{
		if ( _owners.TryGetValue( id, out var owners ) )
			DoorOwners[id] = string.Join( ", ", owners.Select( FindPlayer ).Where( x => x.IsValid() ).Select( x => x.RPName ) );
		else DoorOwners.Remove( id );
	}

	internal void RefreshOwner( PlayerData ply )
	{
		foreach ( var id in _owners.Where( x => x.Value.Contains( ply.RPSteamId ) ).Select( x => x.Key ).ToArray() ) UpdateNames( id );
	}

	/// <summary>Applies the groups and the reserved doors of the map.</summary>
	internal void ApplyDoorSettings()
	{
		foreach ( var door in Scene.GetAll<Door>().ToArray() )
		{
			var id = DoorId( door );
			var group = GroupOf( door );
			if ( group is null && !WhiteRP.Same( GroupName( door ), "none" ) ) { DoorReserved.Remove( id ); continue; }
			DoorReserved[id] = true;
			if ( group is not null ) DoorTitles[id] = group.Label;
		}
	}

	internal bool SetGroup( Door door, string name )
	{
		var key = Key( door );
		_map.DoorGroups.Remove( key );
		_map.Unownable.Remove( key );
		DoorTitles.Remove( DoorId( door ) );

		if ( WhiteRP.Same( name, "none" ) ) _map.Unownable.Add( key );
		else if ( !string.IsNullOrWhiteSpace( name ) && !WhiteRP.Same( name, "sale" ) )
		{
			if ( WhiteRP.DoorGroups.FirstOrDefault( x => WhiteRP.Same( x.Name, name ) ) is not { } group ) return false;
			_map.DoorGroups[key] = group.Name;
		}
		else _map.DoorGroups[key] = "sale";

		if ( _owners.ContainsKey( DoorId( door ) ) ) Free( door );
		SaveMap();
		ApplyDoorSettings();
		return true;
	}

	void Free( Door door )
	{
		foreach ( var leaf in Pair( door ) ) leaf.IsLocked = false;
		var id = DoorId( door );
		_owners.Remove( id );
		_paid.Remove( id );
		DoorOwners.Remove( id );
		DoorTitles.Remove( id );
	}

	/// <summary>Gives back all the doors of a player. A roommate keeps theirs.</summary>
	internal void FreeAll( long steamId )
	{
		foreach ( var door in Scene.GetAll<Door>().ToArray() )
		{
			var id = DoorId( door );
			if ( !_owners.TryGetValue( id, out var owners ) || !owners.Remove( steamId ) ) continue;
			if ( owners.Count == 0 ) Free( door );
			else UpdateNames( id );
		}
	}

	internal int CountDoors( long steamId ) => _owners.Values.Count( x => x[0] == steamId );

	internal void Buy( PlayerData ply, Door door )
	{
		var id = DoorId( door );
		var price = WhiteRP.Config.DoorCost;
		if ( IsReserved( door ) ) { RPActions.Refuse( ply, L( "door_reserved" ) ); return; }
		if ( _owners.ContainsKey( id ) ) { RPActions.Refuse( ply, L( "door_taken" ) ); return; }
		if ( CountDoors( ply.RPSteamId ) >= WhiteRP.Config.MaxDoors ) { RPActions.Refuse( ply, L( "door_max", WhiteRP.Config.MaxDoors ) ); return; }
		if ( !WhiteRP.HookRun( new RPEvent { Name = "DoorBought", Player = ply, Object = door.GameObject, Amount = price } ) ) { RPActions.Refuse( ply, L( "not_allowed" ) ); return; }
		if ( !RPActions.Take( ply, price ) ) { RPActions.Refuse( ply, L( "need_money", WhiteRP.FormatMoney( price ) ) ); return; }

		_owners[id] = new() { ply.RPSteamId };
		_paid[id] = price;
		UpdateNames( id );
		RPActions.Notify( ply, L( "door_bought", WhiteRP.FormatMoney( price ) ), "door_front" );
	}

	internal void Sell( PlayerData ply, Door door )
	{
		if ( Owner( door ) != ply.RPSteamId ) { RPActions.Refuse( ply, L( "door_not_yours" ) ); return; }
		var refund = _paid.GetValueOrDefault( DoorId( door ) ) * Math.Clamp( WhiteRP.Config.DoorSellPercent, 0, 100 ) / 100;
		Free( door );
		RPActions.Give( ply, refund );
		WhiteRP.HookRun( new RPEvent { Name = "DoorSold", Player = ply, Object = door.GameObject, Amount = refund } );
		RPActions.Notify( ply, L( "door_sold", WhiteRP.FormatMoney( refund ) ), "door_front" );
	}

	internal void SellAll( PlayerData ply )
	{
		foreach ( var door in Scene.GetAll<Door>().Where( x => Owner( x ) == ply.RPSteamId ).ToArray() )
			if ( Owner( door ) == ply.RPSteamId ) Sell( ply, door );
	}

	internal void SetTitle( PlayerData ply, Door door, string title )
	{
		if ( Owner( door ) != ply.RPSteamId ) { RPActions.Refuse( ply, L( "door_not_yours" ) ); return; }
		if ( string.IsNullOrWhiteSpace( title ) ) DoorTitles.Remove( DoorId( door ) );
		else DoorTitles[DoorId( door )] = title.Truncate( 40 );
	}

	internal void SetCoOwner( PlayerData ply, Door door, PlayerData target, bool add )
	{
		if ( Owner( door ) != ply.RPSteamId ) { RPActions.Refuse( ply, L( "door_not_yours" ) ); return; }
		if ( target == ply ) return;
		var id = DoorId( door );
		_owners[id].Remove( target.RPSteamId );
		if ( add ) _owners[id].Add( target.RPSteamId );
		UpdateNames( id );
		RPActions.Notify( ply, L( add ? "door_added" : "door_removed", target.RPName ), "key" );
	}

	internal void ToggleLock( PlayerData ply, Door door )
	{
		if ( !HasKey( ply, door ) ) { RPActions.Refuse( ply, L( "door_no_key" ) ); return; }
		var locked = !door.IsLocked;
		foreach ( var leaf in Pair( door ) ) leaf.IsLocked = locked;
		RPActions.Notify( ply, L( locked ? "door_locked" : "door_unlocked" ), locked ? "lock" : "lock_open" );
	}

	/// <summary>The keys in hand: lock or unlock. Without the key, the player knocks on the door.</summary>
	internal void SetLock( PlayerData ply, Door door, bool locked )
	{
		if ( !HasKey( ply, door ) ) { Knock( door ); return; }
		if ( door.IsLocked == locked ) return;
		ToggleLock( ply, door );
	}

	static Vector3 Middle( Door door ) => door.GetComponentInChildren<ModelRenderer>()?.Bounds.Center ?? door.WorldPosition;

	static async void Knock( Door door )
	{
		for ( var i = 0; i < 3 && door.IsValid(); i++ )
		{
			WhiteRP.PlaySound( "sounds/physics/phys-impact-wood-1.vsnd", Middle( door ), 1, 1.1f );
			await GameTask.DelaySeconds( 0.18f );
		}
	}

	// ------------------------------------------------------------------ Lockpicking and ramming

	/// <summary>tool = with the object in hand: whoever has a lockpick can use it, whatever their job.</summary>
	internal void Force( PlayerData ply, Door door, bool ram, bool tool = false )
	{
		if ( !door.IsLocked ) { RPActions.Refuse( ply, L( "door_open_already" ) ); return; }
		if ( ply.RPWorking ) return;

		if ( ram )
		{
			var owners = _owners.GetValueOrDefault( DoorId( door ) ) ?? new();
			if ( !ply.RPIsCop ) { RPActions.Refuse( ply, L( "not_allowed" ) ); return; }
			if ( !owners.Select( FindPlayer ).Any( x => x.IsValid() && (x.RPWarrantEnd > 0 || x.RPWanted) ) ) { RPActions.Refuse( ply, L( "need_warrant" ) ); return; }
		}
		else if ( !tool && !ply.RPJob.Lockpick ) { RPActions.Refuse( ply, L( "not_allowed" ) ); return; }

		var time = ram ? WhiteRP.Config.DoorRamTime : WhiteRP.Config.LockpickTime;
		var sound = ram ? "sounds/physics/phys-impact-wood-2.vsnd" : "sounds/physics/phys-impact-tool-1.vsnd";
		if ( !RPWork.Start( ply, L( ram ? "Breaking the door" : "Picking the lock" ), time, () =>
		{
			foreach ( var leaf in Pair( door ) ) leaf.IsLocked = false;
			door.Open( WhiteRP.Body( ply )?.GameObject );
			if ( ram ) WhiteRP.PlaySound( "sounds/impacts/buildings/wood_gib-1.vsnd", Middle( door ) );
			RPActions.Notify( ply, L( "door_forced" ), "lock_open" );
		}, () => door.IsValid() && door.IsLocked, sound ) ) return;
		RPActions.Notify( ply, L( ram ? "ram_start" : "lockpick_start", MathF.Ceiling( time ) ), "lock_reset" );
	}
}
