/// <summary>A lift of the map. Set in whiterpmodification/whiterp_config/maps.csx</summary>
public class RPElevator
{
	public string Name { get; set; } = "Elevator";
	/// <summary>The inside of the cabin: forward, left, up.</summary>
	public Vector3 Size { get; set; } = new( 120, 120, 128 );
	/// <summary>Seconds between two floors.</summary>
	public float Time { get; set; } = 3;
	/// <summary>Door groups that can use it. Empty = everybody.</summary>
	public List<string> Groups { get; set; } = new();
	/// <summary>Scenery models (file name, no folder) of the doors, the buttons and the cabin, looked for around each floor.</summary>
	public List<string> Doors { get; set; } = new();
	public List<string> Buttons { get; set; } = new();
	public List<string> Cabin { get; set; } = new();
	public List<RPFloor> Floors { get; set; } = new();

	internal BBox Box( int floor ) => new( Floors[floor].Position + new Vector3( -Size.x / 2, -Size.y / 2, -6 ), Floors[floor].Position + new Vector3( Size.x / 2, Size.y / 2, Size.z ) );
}

/// <summary>A stop of a lift.</summary>
public class RPFloor
{
	public string Name { get; set; }
	/// <summary>The middle of the floor of the cabin when it stops here.</summary>
	public Vector3 Position { get; set; }
}

/// <summary>A vault door that rolls aside. Set in whiterpmodification/whiterp_config/maps.csx</summary>
public class RPVault
{
	public string Name { get; set; } = "Vault";
	/// <summary>Scenery model of the round door, and of the control panel: the nearest one is used.</summary>
	public string Door { get; set; }
	public string Panel { get; set; }
	/// <summary>Where the door rolls to, from its place.</summary>
	public Vector3 Roll { get; set; }
	/// <summary>A steel plate over the groove of the door once it is open: the middle of its top, and its size. Zero = none.</summary>
	public Vector3 Plate { get; set; }
	public Vector3 PlateSize { get; set; } = new( 56, 52, 3 );
	/// <summary>Seconds the door takes to roll.</summary>
	public float Time { get; set; } = 6;
	/// <summary>Seconds before it closes by itself. 0 = never.</summary>
	public float OpenTime { get; set; } = 60;
	/// <summary>Door groups that open it with E. Empty = everybody.</summary>
	public List<string> Groups { get; set; } = new();
	/// <summary>Seconds the others need with the keypad cracker. 0 = impossible.</summary>
	public float CrackTime { get; set; } = 45;
	/// <summary>The police is warned when somebody forces it.</summary>
	public bool Alarm { get; set; } = true;
}

/// <summary>A part of a lift or of a vault that everybody sees: a door, a button, a cabin.</summary>
[Title( "WhiteRP machine" ), Icon( "elevator" )]
public sealed class RPMachinePart : Component, Component.IPressable
{
	[Sync( SyncFlags.FromHost )] public string Title { get; set; }
	[Sync( SyncFlags.FromHost )] public string Help { get; set; }

	/// <summary>Host only.</summary>
	internal RPMachine Machine { get; set; }
	internal Transform Home { get; set; }

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) => !string.IsNullOrEmpty( Help );
	bool Component.IPressable.Pressing( Component.IPressable.Event e ) => false;
	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) =>
		string.IsNullOrEmpty( Help ) ? null : new( RPLanguage.Get( Title ), "touch_app", RPLanguage.Get( Help ) );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( string.IsNullOrEmpty( Help ) ) return false;
		RpcPress();
		return true;
	}

	[Rpc.Host]
	void RpcPress()
	{
		if ( PlayerData.For( Rpc.Caller ) is not { } ply || !ply.IsValid() || ply.RPArrested ) return;
		if ( WhiteRP.Body( ply ) is not { } body || GetComponent<ModelRenderer>() is not { } look ) return;
		var eyes = body.EyeTransform.Position;
		if ( look.Bounds.ClosestPoint( eyes ).Distance( eyes ) <= 160 ) Machine?.Press( ply, this );
	}

	/// <summary>Takes the place of an object of the scenery, which cannot move.</summary>
	internal static RPMachinePart From( ModelRenderer source, RPMachine machine )
	{
		var go = new GameObject( false, "WhiteRP - Machine" ) { WorldTransform = source.WorldTransform };
		var look = go.AddComponent<ModelRenderer>();
		look.Model = source.Model;
		look.Tint = source.Tint;
		look.MaterialOverride = source.MaterialOverride;
		look.MaterialGroup = source.MaterialGroup;
		look.BodyGroups = source.BodyGroups;
		var body = go.AddComponent<ModelCollider>();
		body.Model = source.Model;
		body.Static = false;
		var part = go.AddComponent<RPMachinePart>();
		part.Machine = machine;
		part.Home = go.WorldTransform;
		return part;
	}

	internal static RPMachinePart Plate( Vector3 top, Vector3 size, RPMachine machine )
	{
		var model = Model.Load( "models/dev/box.vmdl" );
		var scale = size / model.Bounds.Size;
		var go = new GameObject( false, "WhiteRP - Machine" ) { WorldPosition = top + Vector3.Down * size.z / 2 - model.Bounds.Center * scale, WorldScale = scale };
		var look = go.AddComponent<ModelRenderer>();
		look.Model = model;
		look.MaterialOverride = Material.Load( "materials/construction/steel/steel.vmat" );
		look.Tint = new Color( 0.45f, 0.45f, 0.45f );
		var body = go.AddComponent<BoxCollider>();
		body.Center = model.Bounds.Center;
		body.Scale = model.Bounds.Size;
		body.Static = false;
		var part = go.AddComponent<RPMachinePart>();
		part.Machine = machine;
		part.Home = go.WorldTransform;
		return part;
	}

	/// <summary>Goes there at once, without sliding on the screen of the others.</summary>
	internal void Jump( Transform place )
	{
		WorldTransform = place;
		Transform.ClearInterpolation();
		Network.ClearInterpolation();
	}
}

/// <summary>What moves in a map: the host decides, the parts are networked.</summary>
public abstract class RPMachine
{
	internal abstract void Tick();
	internal abstract void Press( PlayerData ply, RPMachinePart part );

	protected static float Ease( float x ) { x = x.Clamp( 0, 1 ); return x * x * (3 - 2 * x); }
	protected static void Play( string sound, Vector3 at, float volume = 1, float pitch = 1 ) => WhiteRP.PlaySound( $"sounds/whiterp/{sound}.vsnd", at, volume, pitch );
	protected static IEnumerable<Player> Bodies => PlayerData.All.Select( WhiteRP.Body ).Where( x => x.IsValid() );

	internal static bool Allowed( PlayerData ply, List<string> groups ) => groups.Count == 0
		|| WhiteRP.DoorGroups.Any( x => groups.Contains( x.Name, StringComparer.OrdinalIgnoreCase ) && x.Jobs.Contains( ply.RPJob.Command ) );

	static string FileOf( ModelRenderer look ) => look.Model is { } model ? System.IO.Path.GetFileNameWithoutExtension( model.ResourcePath ?? "" ) : "";

	/// <summary>The objects of the scenery that belong to the machines of this map. The same on every computer.</summary>
	internal static List<ModelRenderer> Scenery( RPMap map, GameObject root )
	{
		if ( map.Elevators.Count + map.Vaults.Count == 0 ) return new();
		var all = root.Components.GetAll<ModelRenderer>( FindMode.EnabledInSelfAndDescendants ).ToArray();
		var found = new List<ModelRenderer>();
		foreach ( var lift in map.Elevators )
			for ( var i = 0; i < lift.Floors.Count; i++ )
			{
				var near = lift.Box( i ).Grow( 28 );
				found.AddRange( all.Where( x => near.Contains( x.Bounds.Center ) && Has( lift, FileOf( x ) ) ) );
			}
		foreach ( var vault in map.Vaults )
			if ( Find( all, vault ) is var (door, panel) && door.IsValid() ) { found.Add( door ); if ( panel.IsValid() ) found.Add( panel ); }
		return found.Distinct().ToList();
	}

	static bool Has( RPElevator lift, string file ) => new[] { lift.Doors, lift.Buttons, lift.Cabin }.Any( x => x.Contains( file, StringComparer.OrdinalIgnoreCase ) );

	static (ModelRenderer Door, ModelRenderer Panel) Find( IEnumerable<ModelRenderer> all, RPVault vault )
	{
		var door = all.FirstOrDefault( x => WhiteRP.Same( FileOf( x ), vault.Door ) );
		if ( !door.IsValid() ) return default;
		return (door, all.Where( x => WhiteRP.Same( FileOf( x ), vault.Panel ) ).MinBy( x => x.Bounds.Center.Distance( door.Bounds.Center ) ));
	}

	/// <summary>Host only.</summary>
	internal static List<RPMachine> Build( RPMap map, List<ModelRenderer> scenery )
	{
		var machines = new List<RPMachine>();
		foreach ( var lift in map.Elevators.Where( x => x.Floors.Count > 1 ) )
		{
			var parts = new List<(RPMachinePart, string)>();
			var machine = new RPElevatorMachine( lift );
			foreach ( var look in scenery.Where( x => Has( lift, FileOf( x ) ) && Enumerable.Range( 0, lift.Floors.Count ).Any( i => lift.Box( i ).Grow( 28 ).Contains( x.Bounds.Center ) ) ) )
				parts.Add( (RPMachinePart.From( look, machine ), FileOf( look )) );
			machine.Fill( parts );
			machines.Add( machine );
		}
		foreach ( var vault in map.Vaults )
			if ( Find( scenery, vault ) is var (door, panel) && door.IsValid() ) machines.Add( new RPVaultMachine( vault, door, panel ) );
		return machines;
	}

	protected static void Spawn( RPMachinePart part )
	{
		part.GameObject.Enabled = true;
		part.GameObject.NetworkSpawn( null );
	}
}

/// <summary>A lift: the doors close, whoever is inside changes floor, the doors open.</summary>
public sealed class RPElevatorMachine : RPMachine
{
	const float DoorTime = 0.9f, StayTime = 7;

	sealed class Leaf
	{
		public RPMachinePart Part;
		public int Floor;             // -1 = goes with the cabin
		public Vector3 Edge;          // the side that does not move
		public Vector3 Axis;          // along the width, in the space of the model
		public BBox Shut;
	}

	readonly RPElevator _lift;
	readonly List<Leaf> _leaves = new();
	readonly List<RPMachinePart> _cabin = new();
	readonly Dictionary<RPMachinePart, int> _buttons = new();
	RealTimeUntil _arrive, _close;
	bool _moved;

	public int Floor { get; private set; }
	public int Target { get; private set; }
	/// <summary>0 = doors closed, 1 = open.</summary>
	public float Open { get; private set; }
	public bool Moving { get; private set; }
	bool _wantOpen;

	internal RPElevatorMachine( RPElevator lift ) => _lift = lift;

	internal void Fill( List<(RPMachinePart Part, string File)> parts )
	{
		var doors = parts.Where( x => _lift.Doors.Contains( x.File, StringComparer.OrdinalIgnoreCase ) ).Select( x => x.Part ).ToList();
		foreach ( var (part, file) in parts )
		{
			var bounds = part.GetComponent<ModelRenderer>( true ).Model.Bounds.Transform( part.Home );
			var floor = Enumerable.Range( 0, _lift.Floors.Count ).MinBy( i => MathF.Abs( _lift.Floors[i].Position.z - bounds.Mins.z ) );
			var inside = _lift.Cabin.Count > 0 && _lift.Box( floor ).Contains( bounds.Center );
			if ( _lift.Cabin.Contains( file, StringComparer.OrdinalIgnoreCase ) || inside ) _cabin.Add( part );
			if ( inside ) Floor = Target = floor;
			if ( _lift.Buttons.Contains( file, StringComparer.OrdinalIgnoreCase ) )
			{
				_buttons[part] = inside ? -1 : _lift.Box( floor ).Grow( 1 ).Contains( bounds.Center ) ? -1 : floor;
				part.Title = _lift.Name;
				part.Help = _buttons[part] < 0 ? "Change floor" : "Call the elevator";
			}
			if ( !doors.Contains( part ) ) continue;

			var model = part.GetComponent<ModelRenderer>( true ).Model.Bounds;
			var axis = model.Size.x > model.Size.y ? Vector3.Forward : Vector3.Left;
			var world = (part.Home.Rotation * axis).Normal;
			var width = MathF.Abs( Vector3.Dot( bounds.Size, world.Abs() ) );
			// A leaf next to another one opens away from it, a single leaf opens towards the middle of the cabin
			var other = doors.FirstOrDefault( x => x != part && x.Home.Position.Distance( part.Home.Position ) < width + 8 && MathF.Abs( Vector3.Dot( x.Home.Position - part.Home.Position, world ) ) > width * 0.5f );
			var way = other.IsValid() ? Vector3.Dot( bounds.Center - other.GetComponent<ModelRenderer>( true ).Model.Bounds.Transform( other.Home ).Center, world )
				: Vector3.Dot( _lift.Floors[floor].Position - bounds.Center, world );
			_leaves.Add( new() { Part = part, Floor = inside ? -1 : floor, Axis = axis, Edge = bounds.Center + world * (way < 0 ? -width / 2 : width / 2), Shut = bounds } );
		}
		_first = Floor;
		foreach ( var (part, _) in parts ) Spawn( part );
	}

	bool Shown( Leaf leaf ) => leaf.Floor < 0 || leaf.Floor == Floor;

	Vector3 Shift( int floor ) => _lift.Floors[floor].Position - _lift.Floors[_first].Position;
	int _first;

	/// <summary>Somebody stands in the doorway.</summary>
	bool Blocked()
	{
		foreach ( var leaf in _leaves.Where( Shown ) )
		{
			var box = leaf.Shut.Translate( leaf.Floor < 0 ? Shift( Floor ) : 0 ).Grow( 14 );
			if ( Bodies.Any( x => box.Contains( x.WorldPosition + Vector3.Up * 36 ) ) ) return true;
		}
		return false;
	}

	internal override void Press( PlayerData ply, RPMachinePart part )
	{
		if ( !_buttons.TryGetValue( part, out var floor ) ) return;
		if ( !Allowed( ply, _lift.Groups ) ) { RPActions.Refuse( ply, RPLanguage.Get( "not_allowed" ) ); return; }
		Play( "keypad_key", part.WorldPosition, 0.8f, 0.8f );
		Go( floor < 0 ? (Floor + 1) % _lift.Floors.Count : floor );
	}

	/// <summary>Sends the cabin to a floor. Host only.</summary>
	public void Go( int floor )
	{
		if ( Moving || floor < 0 || floor >= _lift.Floors.Count ) return;

		Target = floor;
		if ( floor == Floor ) { Welcome(); return; }
		_wantOpen = false;
	}

	void Welcome()
	{
		if ( !_wantOpen && Open <= 0 ) Play( "lift_door", _lift.Floors[Floor].Position + Vector3.Up * 60, 0.7f );
		_wantOpen = true;
		_close = StayTime;
	}

	internal override void Tick()
	{
		if ( Moving )
		{
			if ( !_moved && _arrive < Math.Max( 0.1f, _lift.Time ) / 2 ) { _moved = true; Carry(); }
			if ( _arrive > 0 ) return;
			Moving = false;
			Play( "lift_ding", _lift.Floors[Floor].Position + Vector3.Up * 90, 0.7f );
			Welcome();
			return;
		}

		if ( _wantOpen && _close <= 0 ) { if ( Blocked() ) _close = 1; else { _wantOpen = false; Play( "lift_door", _lift.Floors[Floor].Position + Vector3.Up * 60, 0.7f, 0.95f ); } }
		var goal = _wantOpen || (Open > 0 && Blocked()) ? 1f : 0f;
		if ( Open != goal )
		{
			Open = Open.Approach( goal, Time.Delta / DoorTime );
			Place();
			return;
		}
		if ( Open > 0 || Target == Floor ) return;
		Moving = true;
		_moved = false;
		_arrive = Math.Max( 0.1f, _lift.Time );
		Play( "lift_move", _lift.Floors[Floor].Position + Vector3.Up * 60, 0.8f );
	}

	/// <summary>The leaves fold against their edge: they never go through the wall next to them.</summary>
	void Place()
	{
		var open = Ease( Open );
		foreach ( var leaf in _leaves.Where( x => x.Part.IsValid() ) )
		{
			var size = Shown( leaf ) ? 1 - 0.95f * open : 1;
			var home = leaf.Part.Home;
			var world = (home.Rotation * leaf.Axis).Normal;
			var gap = Vector3.Dot( home.Position - leaf.Edge, world );
			var scale = home.Scale * (Vector3.One - leaf.Axis.Abs() * (1 - size));
			var place = new Transform( home.Position - world * gap * (1 - size) + (leaf.Floor < 0 ? Shift( Floor ) : 0), home.Rotation, scale );
			leaf.Part.WorldTransform = place;
			var solid = leaf.Part.GetComponent<ModelCollider>();
			if ( solid.IsValid() ) solid.Enabled = size > 0.35f;
		}
	}

	/// <summary>Behind closed doors, everything in the cabin goes to the other floor.</summary>
	void Carry()
	{
		var box = _lift.Box( Floor );
		var delta = _lift.Floors[Target].Position - _lift.Floors[Floor].Position;
		var riders = PlayerData.All.Where( x => WhiteRP.Body( x ) is { } body && box.Contains( body.WorldPosition + Vector3.Up * 4 ) ).ToArray();
		var things = Game.ActiveScene.GetAll<Rigidbody>().Select( x => x.GameObject.Root ).Distinct()
			.Where( x => !x.IsProxy && !x.GetComponent<Player>().IsValid() && box.Contains( x.WorldPosition + Vector3.Up * 4 ) ).ToArray();

		Floor = Target;
		foreach ( var part in _cabin.Where( x => x.IsValid() ) ) part.Jump( part.Home.WithPosition( part.Home.Position + Shift( Floor ) ) );
		foreach ( var thing in things ) { thing.WorldPosition += delta; thing.Transform.ClearInterpolation(); thing.Network.ClearInterpolation(); }
		foreach ( var ply in riders ) RPActions.Teleport( ply, WhiteRP.Body( ply ).WorldPosition + delta + Vector3.Up );
		Play( "lift_move", _lift.Floors[Floor].Position + Vector3.Up * 60, 0.8f );
	}
}

/// <summary>The round door of a bank: it rolls aside like a wheel.</summary>
public sealed class RPVaultMachine : RPMachine
{
	readonly RPVault _vault;
	readonly RPMachinePart _door, _panel, _plate;
	readonly Vector3 _center;
	readonly BBox _shut;
	readonly float _radius;
	RealTimeUntil _close, _ring;
	bool _wantOpen;
	PlayerData _cracker;

	/// <summary>0 = closed, 1 = open.</summary>
	public float Open { get; private set; }
	internal RPMachinePart Panel => _panel;

	internal RPVaultMachine( RPVault vault, ModelRenderer door, ModelRenderer panel )
	{
		_vault = vault;
		_shut = door.Bounds;
		_center = door.Bounds.Center;
		_radius = Math.Max( 1, door.Model.Bounds.Size.z * door.WorldScale.z / 2 * 0.88f );
		_door = RPMachinePart.From( door, this );
		if ( panel.IsValid() ) _panel = RPMachinePart.From( panel, this );
		foreach ( var part in new[] { _door, _panel } )
		{
			if ( !part.IsValid() ) continue;
			part.Title = vault.Name;
			part.Help = "Open the vault";
			Spawn( part );
		}
		if ( vault.Plate != Vector3.Zero ) Spawn( _plate = RPMachinePart.Plate( vault.Plate, vault.PlateSize, this ) );
		ShowPlate( false );
	}

	/// <summary>Under the floor while the door is in the way.</summary>
	void ShowPlate( bool shown )
	{
		if ( _plate.IsValid() ) _plate.Jump( shown ? _plate.Home : _plate.Home.WithPosition( _plate.Home.Position + Vector3.Down * 400 ) );
	}

	/// <summary>Behind the door: nobody stays locked in.</summary>
	bool Inside( Player body )
	{
		var side = MathF.Abs( _shut.Size.x ) < MathF.Abs( _shut.Size.y ) ? Vector3.Forward : Vector3.Left;
		if ( !_panel.IsValid() ) return true;
		return Vector3.Dot( body.WorldPosition - _center, side ) * Vector3.Dot( _panel.GetComponent<ModelRenderer>().Bounds.Center - _center, side ) < 0;
	}

	internal override void Press( PlayerData ply, RPMachinePart part )
	{
		if ( ply.RPWorking ) return;
		if ( !Allowed( ply, _vault.Groups ) && !(WhiteRP.Body( ply ) is { } body && Inside( body )) )
		{
			RPActions.Refuse( ply, RPLanguage.Get( _vault.CrackTime > 0 ? "You need a keypad cracker to force this vault." : "not_allowed" ) );
			return;
		}
		if ( _wantOpen ) Shut();
		else Unlock( ply );
	}

	internal void Unlock( PlayerData ply )
	{
		if ( _wantOpen || !WhiteRP.HookRun( new RPEvent { Name = "VaultOpened", Player = ply, Object = _door.GameObject, Text = _vault.Name } ) ) return;
		_wantOpen = true;
		_close = _vault.Time + _vault.OpenTime;
		_door.Help = "Close the vault";
		if ( _panel.IsValid() ) _panel.Help = "Close the vault";
		Play( "vault_roll", _center );
	}

	void Shut()
	{
		_wantOpen = false;
		_door.Help = "Open the vault";
		if ( _panel.IsValid() ) _panel.Help = "Open the vault";
		Play( "vault_roll", _center, 1, 0.95f );
	}

	/// <summary>The keypad cracker on the control panel. Host only.</summary>
	internal bool Crack( PlayerData ply )
	{
		if ( _wantOpen || Open > 0 || _vault.CrackTime <= 0 || !_panel.IsValid() ) return false;
		if ( _cracker.IsValid() && _cracker.RPWorking ) return false;
		if ( !WhiteRP.HookRun( new RPEvent { Name = "VaultCrack", Player = ply, Object = _panel.GameObject, Text = _vault.Name } ) ) { RPActions.Refuse( ply, RPLanguage.Get( "not_allowed" ) ); return false; }
		if ( !RPWork.Start( ply, RPLanguage.Get( "Forcing the vault" ), _vault.CrackTime, () => { if ( _door.IsValid() ) Unlock( ply ); },
			() => _door.IsValid() && !_wantOpen, "sounds/whiterp/cracker.vsnd" ) ) return false;
		_cracker = ply;
		_ring = 0;
		if ( _vault.Alarm )
			foreach ( var cop in PlayerData.All.Where( x => x.RPIsCop && x != ply ).ToArray() ) RPActions.Refuse( cop, RPLanguage.Get( "Alarm: somebody is forcing this vault: {0}", RPLanguage.Get( _vault.Name ) ) );
		return true;
	}

	internal override void Tick()
	{
		if ( !_door.IsValid() ) return;
		if ( _vault.Alarm && _cracker.IsValid() && _cracker.RPWorking && _ring <= 0 ) { _ring = 2; Play( "vault_alarm", _center, 1.4f ); }
		if ( _wantOpen && _vault.OpenTime > 0 && _close <= 0 ) Shut();

		// It waits for whoever is in the way
		var goal = _wantOpen ? 1f : 0f;
		if ( Open == goal ) return;
		if ( goal == 0 && Bodies.Any( x => _shut.Grow( 12 ).Contains( x.WorldPosition + Vector3.Up * 36 ) ) ) return;
		if ( Open == 1 ) ShowPlate( false );
		Open = Open.Approach( goal, Time.Delta / Math.Max( 0.1f, _vault.Time ) );
		if ( Open == 1 ) ShowPlate( true );

		var move = _vault.Roll * Ease( Open );
		var turn = Rotation.FromAxis( Vector3.Cross( Vector3.Up, _vault.Roll ).Normal, (move.Length / _radius).RadianToDegree() );
		var home = _door.Home;
		_door.WorldTransform = new Transform( _center + move + turn * (home.Position - _center), turn * home.Rotation, home.Scale );
	}
}
