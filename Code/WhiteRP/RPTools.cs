using Sandbox.Mapping;

/// <summary>
/// An object held in hand, created in tools.csx: keys, lockpick, baton... The actions run on the host.
/// </summary>
public class RPTool : RPDefinition
{
	/// <summary>Short unique name, to put in the Weapons of a job or in DefaultWeapons.</summary>
	public string Command { get; set; }
	/// <summary>Shown at the bottom of the screen when the object is taken out.</summary>
	public string Help { get; set; } = "";
	public string Model { get; set; }
	/// <summary>A white picture of 512 x 256, in an addon or in the game.</summary>
	public string Icon { get; set; } = "ui/weapons/crowbar_icon.png";
	public float Scale { get; set; } = 1;
	/// <summary>Place of the object in the hand, seen by yourself: forward, left, up.</summary>
	public Vector3 HandPosition { get; set; }
	public Angles HandAngles { get; set; }
	/// <summary>Place of the object in the hand, seen by the others.</summary>
	public Vector3 BodyPosition { get; set; }
	public Angles BodyAngles { get; set; }
	/// <summary>The pose of the body: melee, melee_two_handed, item, pistol, shotgun, rifle, shoulder. Empty = depends on Swing.</summary>
	public string Hold { get; set; }
	/// <summary>true = big swing, like a baton. false = small gesture, like a key.</summary>
	public bool Swing { get; set; }
	/// <summary>true = the hand goes forward and turns, like a key in a lock. Right click: the other way.</summary>
	public bool Turn { get; set; }
	/// <summary>true = carried by its handle, like a bag. In the model, the handle is at 0 0 0, along the left-right axis, and the rest hangs below.</summary>
	public bool Carried { get; set; }
	/// <summary>How far it reaches, in units.</summary>
	public float Range { get; set; } = 110;
	/// <summary>Seconds between two uses.</summary>
	public float Delay { get; set; } = 0.6f;
	/// <summary>Inventory slot, from 1 to 6.</summary>
	public int Slot { get; set; } = 6;

	/// <summary>Left click, right click and R key: ( ply, use ) => { ... }</summary>
	public Action<PlayerData, RPToolUse> OnPrimary { get; set; }
	public Action<PlayerData, RPToolUse> OnSecondary { get; set; }
	public Action<PlayerData, RPToolUse> OnReload { get; set; }
}

/// <summary>What the player was aiming at when using the object.</summary>
public class RPToolUse
{
	public RPTool Tool { get; init; }
	/// <summary>The player aimed at, or null.</summary>
	public PlayerData Target { get; init; }
	/// <summary>The door aimed at, or null.</summary>
	public Door Door { get; init; }
	/// <summary>The object hit, or null.</summary>
	public GameObject Object { get; init; }
	public Vector3 Position { get; init; }
}

/// <summary>
/// The weapon that carries an RPTool. The arms and the swing are those of the crowbar, the object is replaced.
/// </summary>
[Title( "WhiteRP tool" )]
public sealed class RPToolWeapon : MeleeWeapon
{
	public const string Prefab = "weapons/whiterp/tool.prefab";
	const float PokeTime = 0.28f, TurnTime = 0.5f;
	/// <summary>The middle of the closed fist, seen by yourself: forward, left, up from here.</summary>
	static readonly Transform Palm = new( new Vector3( -1.85f, 0.25f, 0.4f ), Rotation.FromYaw( -114 ) );

	[Sync( SyncFlags.FromHost )] public string Tool { get; set; }

	public RPTool Definition => WhiteRP.GetTool( Tool );
	public override string InventoryIconOverride => Definition?.Icon;

	/// <summary>How long the object has been in hand, for the help on screen.</summary>
	public RealTimeSince SinceEquipped { get; private set; }

	GameObject _handModel;
	string _shownModel;
	RealTimeSince _poke = 10;
	int _pokeButton;
	RealTimeUntil _hostNext;

	/// <summary>Two different tools have the same prefab: their name is what counts.</summary>
	protected override bool OnAdding( BaseInventoryComponent inventory ) =>
		!inventory.Items.OfType<RPToolWeapon>().Any( x => x != this && WhiteRP.Same( x.Tool, Tool ) );

	// ------------------------------------------------------------------ Giving

	internal static RPToolWeapon Give( Player body, RPTool tool )
	{
		if ( !Networking.IsHost || body?.GetComponent<PlayerInventory>() is not { } inventory ) return null;
		if ( inventory.Weapons.OfType<RPToolWeapon>().FirstOrDefault( x => WhiteRP.Same( x.Tool, tool.Command ) ) is { } known ) return known;
		if ( GameObject.GetPrefab( Prefab ) is not { } prefab ) { Log.Warning( $"[WhiteRP] Missing: {Prefab}" ); return null; }

		var clone = prefab.Clone( new CloneConfig { Parent = inventory.GameObject, StartEnabled = false } );
		var item = clone.GetComponent<RPToolWeapon>( true );
		item.Tool = tool.Command;
		item.DisplayName = tool.Label;
		item.PreferredSlot = Math.Clamp( tool.Slot, 1, 6 ) - 1;
		item.SlotOrder = tool.SortOrder;
		clone.NetworkSpawn( false, body.Network.Owner );
		if ( inventory.Add( item ) ) return item;
		clone.Destroy();
		return null;
	}

	// ------------------------------------------------------------------ Using

	public override bool CanSecondaryAttack() => NextSecondaryFire <= 0;
	public override void PrimaryAttack() => Use( 0 );
	public override void SecondaryAttack() => Use( 1 );

	protected override void Think()
	{
		if ( Input.Pressed( "reload" ) && NextPrimaryFire <= 0 && Definition?.OnReload is not null ) Use( 2 );
	}

	void Use( int button )
	{
		if ( Definition is not { } tool || Pick( tool, button ) is null ) return;
		SetNextFire( tool.Delay );

		if ( tool.Swing && button != 2 )
		{
			var tr = Scene.Trace.Ray( AimRay, tool.Range ).IgnoreGameObjectHierarchy( AimIgnoreRoot ).WithoutTags( "playercontroller" ).UseHitboxes().Radius( 4 ).Run();
			SwingEffects( new ShotEffect( tr.HitPosition, tr.Hit, tr.Normal, tr.GameObject, tr.Surface ) );
			KickView();
		}
		else Poke( button );

		RpcUse( button );
	}

	static Action<PlayerData, RPToolUse> Pick( RPTool tool, int button ) => button switch { 0 => tool.OnPrimary, 1 => tool.OnSecondary, _ => tool.OnReload };

	[Rpc.Host( NetFlags.OwnerOnly )]
	void RpcUse( int button )
	{
		if ( PlayerData.For( Rpc.Caller ) is not { } ply || !ply.IsValid() || _hostNext > 0 ) return;
		if ( WhiteRP.Body( ply ) is not { } body || body.GetComponent<PlayerInventory>()?.ActiveWeapon != this ) return;
		if ( Definition is not { } tool ) return;
		_hostNext = tool.Delay * 0.7f; // a little margin for the network
		if ( (!tool.Swing || button == 2) && Pick( tool, button ) is not null ) RpcPoke( button );
		Run( ply, body, tool, button );
	}

	/// <summary>On the host: finds what is aimed at, then runs the action of tools.csx.</summary>
	internal static void Run( PlayerData ply, Player body, RPTool tool, int button )
	{
		if ( ply.RPArrested || Pick( tool, button ) is not { } action ) return;

		var eyes = body.EyeTransform;
		var trace = Game.SceneTrace.Ray( eyes.Position, eyes.Position + eyes.Forward * tool.Range ).IgnoreGameObjectHierarchy( body.GameObject );
		var tr = trace.Run();
		// Second, wider try: aiming at a player or a gate to the pixel would be painful
		if ( Find( tr.GameObject ) is (null, null) && !RPKeypad.From( tr ).IsValid() && trace.Radius( 8 ).Run() is var wide && Find( wide.GameObject ) is not (null, null) ) tr = wide;
		var (target, door) = Find( tr.GameObject );

		var use = new RPToolUse { Tool = tool, Target = target, Door = door, Object = RPKeypad.From( tr )?.GameObject ?? tr.GameObject, Position = tr.Hit ? tr.HitPosition : tr.EndPosition };
		if ( !WhiteRP.HookRun( new RPEvent { Name = "ToolUsed", Player = ply, Target = target, Object = tr.GameObject, Text = tool.Command } ) ) return;
		try { action( ply, use ); }
		catch ( Exception e ) { Log.Error( e, $"[WhiteRP] Error in the tool {tool.Name} ({tool.File})" ); }
	}

	static (PlayerData, Door) Find( GameObject go )
	{
		if ( !go.IsValid() ) return default;
		var other = go.Root.GetComponent<Player>()?.PlayerData;
		return (other.IsValid() ? other : null, go.GetComponentInParent<Door>());
	}

	// ------------------------------------------------------------------ Showing

	protected override void OnEquipped()
	{
		SinceEquipped = 0;
		base.OnEquipped();
	}

	protected override void CreateViewModel()
	{
		base.CreateViewModel();
		_shownModel = null;
		ShowModel();
	}

	protected override void CreateWorldModel()
	{
		base.CreateWorldModel();
		_shownModel = null;
		ShowModel();
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		ShowModel();
		if ( !Application.IsDedicatedServer ) { TurnKey(); ReachBody(); HangBody(); }
	}

	/// <summary>The small gesture of objects without a swing: the hand goes forward then back. With Turn, it goes further and turns at the end.</summary>
	void Poke( int button )
	{
		_poke = 0;
		_pokeButton = button;
	}

	/// <summary>The other players see the arm move forward.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	void RpcPoke( int button )
	{
		if ( IsProxy ) Poke( button ); // the owner already did it
	}

	/// <summary>Where the gesture is: reach = moved forward from 0 to 1, turn = turned from -1 to 1.</summary>
	bool Gesture( out float reach, out float turn )
	{
		reach = turn = 0;
		var turns = Definition?.Turn == true;
		var t = _poke / (turns ? TurnTime : PokeTime);
		if ( t >= 1 ) return false;
		if ( !turns ) { reach = MathF.Sin( t * MathF.PI ); return true; }
		static float Ease( float x ) { x = x.Clamp( 0, 1 ); return x * x * (3 - 2 * x); }
		reach = Ease( t / 0.32f ) * Ease( (1 - t) / 0.32f );
		turn = Ease( (t - 0.28f) / 0.26f ) * Ease( (1 - t) / 0.25f ) * (_pokeButton == 1 ? -1 : 1);
		return true;
	}

	/// <summary>The rest of the time, the hand is a bit higher than the crowbar's.</summary>
	protected override Vector3 ViewModelOffset
	{
		get
		{
			var rest = Definition?.Carried == true ? CarriedPlace : new Vector3( 1, 1, 3.5f );
			if ( !Gesture( out var reach, out _ ) ) return rest;
			return rest + (Definition.Turn ? new Vector3( 9, 2.5f, 1.2f ) : new Vector3( 5, 0, 0.6f )) * reach;
		}
	}

	// ------------------------------------------------------------------ Carried by the handle

	/// <summary>Where the hand is on the screen, and how much the wrist turns, thumb inwards: around the forearm, then with the whole arm.</summary>
	static readonly Vector3 CarriedPlace = new( 7, -1, 6.8f );
	const float CarriedTurn = 60, CarriedLift = 35;

	/// <summary>The hand turns to hold a handle, the object hangs straight below.</summary>
	protected override void PlaceViewModel( CameraComponent camera, in CameraView view )
	{
		base.PlaceViewModel( camera, view );
		if ( Definition is not { Carried: true } tool || !_handModel.IsValid() || ViewModel?.GetComponentInChildren<ViewModel>( true ) is not { } arms ) return;
		var hand = _handModel.Parent;
		var elbow = hand.Parent?.Parent;
		if ( !elbow.IsValid() ) return;
		var turn = Rotation.FromAxis( view.Rotation.Forward, -CarriedLift ) * Rotation.FromAxis( (hand.WorldPosition - elbow.WorldPosition).Normal, -CarriedTurn );
		var fist = hand.WorldTransform.PointToWorld( Palm.Position );
		arms.WorldPosition = fist + turn * (arms.WorldPosition - fist);
		arms.WorldRotation = turn * arms.WorldRotation;
		Hang( _handModel, hand.WorldTransform.PointToWorld( Palm.Position ), hand.WorldRotation * Palm.Rotation, tool.HandPosition, tool.HandAngles );
	}

	/// <summary>The handle stays in the fist, the weight stays below it.</summary>
	static void Hang( GameObject model, Vector3 fist, Rotation grip, Vector3 offset, Angles angles )
	{
		var along = grip.Up;
		var front = along.Cross( Vector3.Up );
		if ( front.Length < 0.1f ) return;
		var rotation = Rotation.LookAt( front.Normal, front.Normal.Cross( along ) );
		model.WorldRotation = rotation * angles.ToRotation();
		model.WorldPosition = fist + rotation * offset;
	}

	/// <summary>The same thing in the hand of the character.</summary>
	void HangBody()
	{
		if ( Definition is not { Carried: true } tool || !WorldModel.IsValid() || WorldModel.GetComponentInChildren<SkinnedModelRenderer>( true ) is not { } body ) return;
		var hand = body.GameObject.Parent;
		Hang( body.GameObject, hand.WorldPosition, hand.WorldRotation, tool.BodyPosition, tool.BodyAngles );
	}

	SkinnedModelRenderer _reaching;
	Transform _handRest;

	/// <summary>The arm of the character follows the same gesture.</summary>
	void ReachBody()
	{
		var body = (Holder as PlayerController)?.Renderer;
		if ( !Gesture( out var reach, out var turn ) || !body.IsValid() || Definition?.Turn != true )
		{
			if ( _reaching.IsValid() ) _reaching.Animation.Parameters.TrySet( "ik.hand_right.enabled", false );
			_reaching = null;
			return;
		}
		if ( _reaching != body )
		{
			if ( !body.TryGetBoneTransform( "hand_R", out var hand ) ) return;
			_reaching = body;
			_handRest = body.WorldTransform.ToLocal( hand );
		}
		var rest = body.WorldTransform.ToWorld( _handRest );
		var ahead = AimRay.Forward;
		var end = AimRay.Position + ahead * 25 + Vector3.Down * 13 + body.WorldRotation.Right * 4;
		var target = new Transform( Vector3.Lerp( rest.Position, end, reach ), Rotation.FromAxis( ahead, turn * 50 ) * rest.Rotation );
		body.Animation.Parameters.TrySet( "ik.hand_right", body.WorldTransform.ToLocal( target ) );
		body.Animation.Parameters.TrySet( "ik.hand_right.enabled", true );
	}

	protected override void OnDisabled()
	{
		if ( _reaching.IsValid() ) _reaching.Animation.Parameters.TrySet( "ik.hand_right.enabled", false );
		_reaching = null;
		base.OnDisabled();
	}

	/// <summary>Follows tools.csx: changing a model or its place shows right away.</summary>
	void ShowModel()
	{
		if ( Application.IsDedicatedServer || Definition is not { } tool || !(ViewModel.IsValid() || WorldModel.IsValid()) ) return;
		var state = $"{tool.Model} {tool.Hold} {tool.Scale} {tool.HandPosition} {tool.HandAngles} {tool.BodyPosition} {tool.BodyAngles} {ViewModel.IsValid()} {WorldModel.IsValid()}";
		if ( state == _shownModel ) return;
		_shownModel = state;
		HoldType = !string.IsNullOrEmpty( tool.Hold ) ? tool.Hold : tool.Swing ? WeaponHolds.Melee : tool.Carried ? WeaponHolds.None : WeaponHolds.Item;
		var model = Model.Load( tool.Model ?? "models/dev/box.vmdl" );

		if ( WorldModel.IsValid() && WorldModel.GetComponentInChildren<SkinnedModelRenderer>( true ) is { } body )
		{
			body.Model = model;
			body.LocalPosition = tool.BodyPosition;
			body.LocalRotation = tool.BodyAngles;
			body.LocalScale = tool.Scale;
		}

		if ( !ViewModel.IsValid() || ViewModel.GetComponentInChildren<ViewModel>( true )?.Renderer is not { } arms ) return;
		arms.RenderType = ModelRenderer.ShadowRenderType.ShadowsOnly; // the crowbar, hidden
		arms.RenderOptions.Game = arms.RenderOptions.Overlay = false;
		if ( !_handModel.IsValid() )
		{
			var hand = arms.GameObject.GetAllObjects( true ).FirstOrDefault( x => x.Name == "hold_R" );
			if ( !hand.IsValid() ) return;
			_handModel = new GameObject( hand, true, "WhiteRP tool" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked };
			var renderer = _handModel.AddComponent<ModelRenderer>();
			renderer.RenderType = ModelRenderer.ShadowRenderType.Off;
			renderer.RenderOptions.Game = false;
			renderer.RenderOptions.Overlay = true;
		}
		_handModel.GetComponent<ModelRenderer>().Model = model;
		_handModel.LocalTransform = Palm.ToWorld( new Transform( tool.HandPosition, tool.HandAngles, tool.Scale ) );
	}

	bool _turned;

	/// <summary>The object tilts forward while the hand moves, then turns on itself.</summary>
	void TurnKey()
	{
		if ( !_handModel.IsValid() || Definition is not { Turn: true } tool ) return;
		var moving = Gesture( out var reach, out var turn );
		if ( !moving && !_turned ) return;
		_turned = moving;
		var place = Palm.ToWorld( new Transform( tool.HandPosition, tool.HandAngles, tool.Scale ) );
		_handModel.LocalTransform = place.WithRotation( place.Rotation * Rotation.FromPitch( reach * 65 ) * Rotation.FromYaw( turn * 80 ) );
	}
}
