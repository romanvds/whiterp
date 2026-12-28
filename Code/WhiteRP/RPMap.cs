using Sandbox.Mapping;

/// <summary>
/// A map and what WhiteRP must change in it. Set in whiterpmodification/whiterp_config/maps.csx
/// </summary>
public class RPMap : RPDefinition
{
	/// <summary>The number of the map on the Steam Workshop. s&box gives this number instead of the ident when the map comes from there.</summary>
	public ulong WorkshopId { get; set; }
	/// <summary>Scenery models (file name, no folder) that become hinged doors.</summary>
	public List<string> RotatingDoors { get; set; } = new();
	/// <summary>Scenery models that become sliding doors.</summary>
	public List<string> SlidingDoors { get; set; } = new();
	/// <summary>A sliding door wider than this goes up instead of sideways.</summary>
	public float GarageWidth { get; set; } = 100;
	/// <summary>Names of map objects to hide.</summary>
	public List<string> Hide { get; set; } = new();
	/// <summary>Jail places. Those set in game with /jailpos come first.</summary>
	public List<Vector3> Jail { get; set; } = new();
	/// <summary>Where each job spawns. /setspawn comes first.</summary>
	public Dictionary<string, Vector3> Spawns { get; set; } = new();
	/// <summary>Areas whose doors belong to a group. /doorgroup comes first.</summary>
	public List<RPDoorArea> DoorAreas { get; set; } = new();
	/// <summary>The lifts, made from the scenery like the doors.</summary>
	public List<RPElevator> Elevators { get; set; } = new();
	/// <summary>The vault doors.</summary>
	public List<RPVault> Vaults { get; set; } = new();
	/// <summary>Mini-map and large map: two corners of the area to show. The same corner twice = found automatically.</summary>
	public Vector3 MapMin { get; set; }
	public Vector3 MapMax { get; set; }
	/// <summary>Height the photo is taken from: only what is below is shown. 0 = automatic.</summary>
	public float MapHeight { get; set; }
	/// <summary>A ready-made picture instead of the photo, north up, exactly between MapMin and MapMax.</summary>
	public string MapPicture { get; set; }

	internal string Signature => $"{Name}|{string.Join( ",", RotatingDoors )}|{string.Join( ",", SlidingDoors )}|{GarageWidth}|{string.Join( ",", Hide )}|{string.Join( ",", DoorAreas.Where( x => x.Locked ).Select( x => $"{x.From} {x.To}" ) )}|{Json.Serialize( Elevators )}|{Json.Serialize( Vaults )}";
}

/// <summary>A box between two corners: every door inside belongs to the group.</summary>
public class RPDoorArea
{
	/// <summary>Name of a CreateDoorGroup, or "none" for doors that are never for sale.</summary>
	public string Group { get; set; }
	/// <summary>Locked at the start, like a cell.</summary>
	public bool Locked { get; set; }
	public Vector3 From { get; set; }
	public Vector3 To { get; set; }

	public bool Contains( Vector3 p )
	{
		var a = Vector3.Min( From, To );
		var b = Vector3.Max( From, To );
		return p.x >= a.x && p.y >= a.y && p.z >= a.z && p.x <= b.x && p.y <= b.y && p.z <= b.z;
	}
}

/// <summary>A door that WhiteRP made from the scenery.</summary>
public sealed class RPMapDoor : Component
{
	/// <summary>The same identifier for both leaves of a double door.</summary>
	[Sync( SyncFlags.FromHost )] public Guid Pair { get; set; }
	/// <summary>Where it is when closed, to recognise it from one game to the next. Host only.</summary>
	internal Vector3 Closed { get; set; }
}

/// <summary>
/// Prepares the map: each client hides the scenery doors, the host places real ones instead.
/// </summary>
sealed class RPMapSetup
{
	readonly List<GameObject> _hidden = new();
	string _applied;
	int _revision = -1;
	string _name;
	MapInstance _instance;

	/// <summary>The lifts and the vaults of the map. Host only.</summary>
	internal static List<RPMachine> Machines { get; private set; } = new();

	/// <summary>The players use the answer of the host.</summary>
	public static RPMap Current => Find( MapName );
	static string MapName => Networking.IsHost ? Networking.MapName : RPWorld.Current?.City;

	/// <summary>The menu says "workshop://123", a server "123": both give 123. 0 = not a Workshop map.</summary>
	internal static ulong WorkshopNumber( string map )
	{
		const string prefix = "workshop://";
		if ( map is null ) return 0;
		if ( map.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) ) map = map[prefix.Length..].TrimEnd( '/' );
		return ulong.TryParse( map, out var id ) ? id : 0;
	}

	/// <summary>The settings of a map, by its ident or its Workshop number.</summary>
	internal static RPMap Find( string map )
	{
		var id = WorkshopNumber( map );
		return WhiteRP.Maps.FirstOrDefault( x => WhiteRP.Same( x.Name, map ) || (id != 0 && x.WorkshopId == id) );
	}

	public void Tick( Scene scene )
	{
		if ( Networking.IsHost && _instance.IsValid() ) foreach ( var machine in Machines ) machine.Tick();
		if ( (_revision == WhiteRP.Revision && _name == MapName && _instance.IsValid()) || WhiteRP.Revision == 0 || scene.Get<MapInstance>() is not { IsLoaded: true } instance ) return;
		if ( RPWorld.Current is not { } world || (!Networking.IsHost && world.City is null) ) return;
		_revision = WhiteRP.Revision;
		_name = MapName;
		if ( _instance != instance )
		{
			// Another map: what was hidden and the doors went away with the old one
			_instance = instance;
			_hidden.Clear();
			_applied = null;
		}

		// The name of the map is only known now: read its jail, spawns and door groups
		if ( Networking.IsHost )
		{
			RPWorld.Current.LoadMap();
			RPWorld.Current.ApplyDoorSettings();
		}

		var map = Current;
		if ( Networking.IsHost ) world.City = map?.Name ?? "";
		var signature = map?.Signature ?? "";
		if ( signature == (_applied ?? "") ) return;
		_applied = signature;

		foreach ( var go in _hidden ) if ( go.IsValid() ) go.Enabled = true;
		_hidden.Clear();
		if ( Networking.IsHost ) foreach ( var door in scene.GetAll<RPMapDoor>().ToArray() ) door.GameObject.Destroy();
		if ( Networking.IsHost ) foreach ( var part in scene.GetAll<RPMachinePart>().ToArray() ) part.GameObject.Destroy();
		Machines = new();
		if ( map is null ) return;

		foreach ( var go in instance.GameObject.GetAllObjects( true ).Where( x => map.Hide.Contains( x.Name, StringComparer.OrdinalIgnoreCase ) ).ToArray() ) Hide( go );

		var doors = new List<(Door Door, RPMapDoor Info, Vector3 Edge, float Width)>();
		foreach ( var renderer in instance.GameObject.Components.GetAll<ModelRenderer>( FindMode.EnabledInSelfAndDescendants ).ToArray() )
		{
			var name = renderer.Model is { } model ? System.IO.Path.GetFileNameWithoutExtension( model.ResourcePath ?? "" ) : "";
			var sliding = map.SlidingDoors.Contains( name, StringComparer.OrdinalIgnoreCase );
			if ( !sliding && !map.RotatingDoors.Contains( name, StringComparer.OrdinalIgnoreCase ) ) continue;
			if ( Networking.IsHost ) doors.Add( Build( renderer, sliding, map ) );
			Hide( renderer.GameObject );
		}
		var scenery = RPMachine.Scenery( map, instance.GameObject );
		if ( Networking.IsHost ) Machines = RPMachine.Build( map, scenery );
		foreach ( var look in scenery ) Hide( look.GameObject );
		if ( !Networking.IsHost ) return;

		// Two leaves that touch make a single door
		foreach ( var a in doors )
		{
			if ( a.Door.LinkedDoor.IsValid() ) continue;
			var b = doors.Where( x => x.Door != a.Door && !x.Door.LinkedDoor.IsValid() && x.Door.Mode == a.Door.Mode
				&& x.Edge.Distance( a.Edge ) < 14 && MathF.Abs( Vector3.Dot( x.Door.WorldRotation.Forward, a.Door.WorldRotation.Forward ) ) > 0.95f )
				.OrderBy( x => x.Edge.Distance( a.Edge ) ).FirstOrDefault();
			if ( b.Door is null ) continue;
			a.Door.LinkedDoor = b.Door;
			b.Door.LinkedDoor = a.Door;
		}

		foreach ( var x in doors )
		{
			x.Info.Pair = x.Door.LinkedDoor.IsValid() && x.Door.LinkedDoor.GameObject.Id.CompareTo( x.Door.GameObject.Id ) < 0 ? x.Door.LinkedDoor.GameObject.Id : x.Door.GameObject.Id;
			x.Door.IsLocked = map.DoorAreas.Any( area => area.Locked && area.Contains( x.Info.Closed ) );
			x.Door.GameObject.Enabled = true;
			x.Door.GameObject.NetworkSpawn( null );
		}
		RPWorld.Current.ApplyDoorSettings();
		Log.Info( $"[WhiteRP] Map {map.Name}: {doors.Count} doors made from the scenery, {doors.Count( x => x.Door.LinkedDoor.IsValid() ) / 2} of them double. {Machines.Count} lifts and vaults." );
	}

	void Hide( GameObject go )
	{
		if ( !go.Enabled ) return;
		go.Enabled = false;
		_hidden.Add( go );
	}

	static (Door, RPMapDoor, Vector3, float) Build( ModelRenderer source, bool sliding, RPMap map )
	{
		var bounds = source.Model.Bounds;
		var at = source.WorldTransform;
		var alongX = bounds.Size.x > bounds.Size.y;
		var axis = alongX ? Vector3.Forward : Vector3.Left;
		var min = alongX ? bounds.Mins.x : bounds.Mins.y;
		var max = alongX ? bounds.Maxs.x : bounds.Maxs.y;
		var width = max - min;
		var center = (min + max) / 2;

		// The hinge is at the origin of the model, unless the origin is in the middle: then it is an edge
		var hinge = MathF.Abs( center ) > width * 0.25f ? 0 : min;
		var far = MathF.Abs( max - hinge ) >= MathF.Abs( min - hinge ) ? max : min;
		var origin = sliding ? 0 : hinge;

		// Forward = the face of the door, so that it opens away from the player
		var rotation = alongX ? at.Rotation * Rotation.FromYaw( 90 ) : at.Rotation;
		var go = new GameObject( false, "WhiteRP - Door" ) { WorldPosition = at.PointToWorld( axis * origin ), WorldRotation = rotation };
		var leaf = new GameObject( go, true, source.Model.Name ) { WorldTransform = at };

		var look = leaf.AddComponent<ModelRenderer>();
		look.Model = source.Model;
		look.Tint = source.Tint;
		look.MaterialOverride = source.MaterialOverride;
		look.MaterialGroup = source.MaterialGroup;
		look.BodyGroups = source.BodyGroups;
		var body = leaf.AddComponent<ModelCollider>();
		body.Model = source.Model;
		body.Static = false;

		var door = go.AddComponent<Door>();
		door.OpenSound = ResourceLibrary.Get<SoundEvent>( "sounds/sbox/doors/door-open-wood.sound" );
		door.CloseSound = ResourceLibrary.Get<SoundEvent>( "sounds/sbox/doors/door-wood-close-start.sound" );
		door.CloseFinishedSound = ResourceLibrary.Get<SoundEvent>( "sounds/sbox/doors/door-wood-close-end.sound" );
		door.Speed = 140;
		door.OpenTooltipTitle = RPLanguage.Get( "Open" );
		door.CloseTooltipTitle = RPLanguage.Get( "Close" );
		door.LockedTooltipTitle = RPLanguage.Get( "Locked" );

		var worldAxis = at.PointToWorld( axis ) - at.Position;
		if ( sliding )
		{
			door.Mode = Door.DoorMode.Sliding;
			var side = center < -1 ? -1 : 1;
			door.SlideOffset = width > map.GarageWidth ? Vector3.Up * bounds.Size.z * at.Scale.z * 0.95f : worldAxis * width * side * 0.95f;
			// The edge touching the other leaf is on the side opposite to the slide
			far = side > 0 ? min : max;
		}

		var info = go.AddComponent<RPMapDoor>();
		info.Closed = go.WorldPosition;
		return (door, info, at.PointToWorld( axis * far ).WithZ( at.Position.z ), width);
	}
}
