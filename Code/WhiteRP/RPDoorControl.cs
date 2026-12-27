/// <summary>
/// What opens fading doors: the keypad and the button. Stuck on an object or on a wall of the city.
/// </summary>
public abstract class RPDoorControl : Component
{
	/// <summary>At least one linked door is open.</summary>
	[Sync( SyncFlags.FromHost )] public bool DoorsOpen { get; private set; }

	/// <summary>Seconds it stays open. Host only, like what follows.</summary>
	public float OpenTime { get; set; } = 5;
	/// <summary>The door stays open until the next time, instead of closing by itself.</summary>
	public bool StayOpen { get; set; }
	public List<RPSecretDoor> Doors { get; } = new();
	public Connection Owner => GetComponent<Ownable>( true )?.Owner;

	protected bool Keeps => StayOpen && WhiteRP.Config.AllowStayOpen;

	/// <param name="holder">The object it is stuck on and follows, or null for a wall of the city.</param>
	protected static T Create<T>( string name, string model, Transform place, float openTime, bool stayOpen, GameObject holder ) where T : RPDoorControl, new()
	{
		var go = new GameObject( false, name ) { WorldPosition = place.Position, WorldRotation = place.Rotation };
		go.Tags.Add( "removable" );
		if ( holder.IsValid() ) go.SetParent( holder, true );
		go.AddComponent<ModelRenderer>().Model = Model.Load( model );
		var collider = go.AddComponent<ModelCollider>();
		collider.Model = Model.Load( model );
		collider.Static = !holder.IsValid();
		var control = go.AddComponent<T>();
		control.OpenTime = openTime;
		control.StayOpen = stayOpen;
		return control;
	}

	/// <summary>The one that was hit. Stuck on an object, it shares its physics body: only the collider tells which one is aimed at.</summary>
	public static RPDoorControl From( SceneTraceResult hit ) => (hit.Collider?.GameObject ?? hit.GameObject)?.GetComponentInParent<RPDoorControl>();

	/// <summary>Opens the doors, or closes them if they were open for good. Returns false if it closed them.</summary>
	protected bool Trigger( PlayerData ply, bool openOnly = false )
	{
		Doors.RemoveAll( x => !x.IsValid() );
		if ( Keeps && !openOnly && Doors.Any( x => x.IsOpen && !x.Closing ) )
		{
			foreach ( var door in Doors ) door.Close();
			return false;
		}
		foreach ( var door in Doors ) door.Open( Keeps ? 0 : Math.Max( 0.5f, OpenTime ), ply );
		return true;
	}

	protected override void OnFixedUpdate()
	{
		if ( Networking.IsHost ) DoorsOpen = Doors.Any( x => x.IsValid() && x.IsOpen );
	}

	/// <summary>The calling player, if they are free and close enough. Host only.</summary>
	protected PlayerData Presser()
	{
		if ( PlayerData.For( Rpc.Caller ) is not { } ply || !ply.IsValid() || ply.RPArrested ) return null;
		return WhiteRP.Body( ply ) is { } body && body.EyeTransform.Position.Distance( WorldPosition ) <= 160 ? ply : null;
	}
}

/// <summary>
/// The button: press E and the linked fading doors open, without a code. To place on the inside.
/// </summary>
[Title( "WhiteRP door button" ), Icon( "radio_button_checked" )]
public sealed class RPDoorButton : RPDoorControl, Component.IPressable
{
	public const string ModelPath = "models/whiterp/button.vmdl", CapPath = "models/whiterp/button_cap.vmdl";
	const float PressTime = 0.3f;

	static readonly Color Closed = new( 0.85f, 0.16f, 0.12f ), Opened = new( 0.2f, 0.8f, 0.35f );

	RealTimeSince _pressed = 10;
	ModelRenderer _cap;

	internal static RPDoorButton Create( Transform place, float openTime, bool stayOpen, GameObject holder = null )
	{
		var button = Create<RPDoorButton>( "WhiteRP - Button", ModelPath, place, openTime, stayOpen, holder );
		var cap = new GameObject( button.GameObject, true, "Cap" );
		cap.AddComponent<ModelRenderer>().Model = Model.Load( CapPath );
		button.GameObject.Enabled = true;
		return button;
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) => new( RPLanguage.Get( DoorsOpen && StayOpen ? "Close" : "Open" ), "touch_app", null );
	bool Component.IPressable.Pressing( Component.IPressable.Event e ) => false;

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		RpcPress();
		return true;
	}

	[Rpc.Host]
	void RpcPress()
	{
		if ( Presser() is { } ply ) Press( ply );
	}

	/// <summary>As if this player pressed it. Host only.</summary>
	public bool Press( PlayerData ply )
	{
		if ( !Networking.IsHost || _pressed < PressTime ) return false;
		_pressed = 0;
		RpcShow();
		WhiteRP.PlaySound( "sounds/whiterp/keypad_key.vsnd", WorldPosition, 0.9f, 0.7f );
		if ( Doors.Any( x => x.IsValid() && x.Cooling ) || !WhiteRP.HookRun( new RPEvent { Name = "ButtonPressed", Player = ply, Object = GameObject } ) )
		{
			WhiteRP.PlaySound( "sounds/whiterp/keypad_no.vsnd", WorldPosition );
			return false;
		}
		Trigger( ply );
		return true;
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	void RpcShow() => _pressed = 0;

	protected override void OnUpdate()
	{
		if ( Application.IsDedicatedServer ) return;
		if ( !_cap.IsValid() ) _cap = GameObject.Children.FirstOrDefault( x => x.Name == "Cap" )?.GetComponent<ModelRenderer>();
		if ( !_cap.IsValid() ) return;
		_cap.LocalPosition = Vector3.Backward * (_pressed < PressTime ? 0.45f * MathF.Sin( _pressed / PressTime * MathF.PI ) : 0);
		_cap.Tint = DoorsOpen ? Opened : Closed;
	}
}
