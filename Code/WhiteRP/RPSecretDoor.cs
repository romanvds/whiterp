/// <summary>What a fading door looks like when it is open.</summary>
public enum RPFadingLook
{
	[Title( "#tool.look.ghost" )] Ghost,
	[Title( "#tool.look.invisible" )] Invisible,
	[Title( "#tool.look.glass" )] Glass,
	[Title( "#tool.look.hologram" )] Hologram,
	[Title( "#tool.look.grid" )] Grid,
	[Title( "#tool.look.smoke" )] Smoke
}

/// <summary>
/// The fading door: an object placed by a player, that lets people through when a keypad, a button or its key opens it.
/// </summary>
[Title( "WhiteRP fading door" ), Icon( "door_sliding" )]
public sealed class RPSecretDoor : Component, IPlayerControllable
{
	[Sync( SyncFlags.FromHost )] public bool IsOpen { get; private set; }
	[Sync( SyncFlags.FromHost )] public RPFadingLook Look { get; set; }

	/// <summary>The key of its owner. Host only, like what follows.</summary>
	public ClientInput Key { get; set; }
	/// <summary>Hold the key, or press once to open and once to close.</summary>
	public ButtonMode KeyMode { get; set; } = ButtonMode.Toggle;

	/// <summary>The player who placed the object.</summary>
	public Connection Owner => GetComponent<Ownable>( true )?.Owner;

	/// <summary>It must close, but someone is still inside.</summary>
	public bool Closing => IsOpen && !_kept && !_held && _close <= 0;
	/// <summary>It just closed: keys and buttons wait FadingDoorDelay seconds.</summary>
	public bool Cooling => !IsOpen && _closed < WhiteRP.Config.FadingDoorDelay;

	RealTimeUntil _close;
	RealTimeSince _closed = 1000;
	bool _kept, _held, _wasDown, _wanted;
	bool _froze;
	RPFadingLook? _shown;
	readonly Dictionary<ModelRenderer, Material> _looks = new();
	readonly List<ModelRenderer> _hidden = new();

	// ------------------------------------------------------------------ Opening and closing

	/// <summary>Opens for this number of seconds. 0 = until Close. Host only.</summary>
	public bool Open( float seconds = 0, PlayerData by = null )
	{
		if ( !Networking.IsHost || !WhiteRP.HookRun( new RPEvent { Name = "SecretDoorOpened", Player = by ?? PlayerData.For( Owner ), Object = GameObject } ) ) return false;
		if ( seconds <= 0 ) _kept = true;
		else if ( _close < seconds ) _close = seconds;
		if ( IsOpen ) return true;
		IsOpen = true;
		// Without collision, a loose object would fall through the ground
		if ( GetComponent<Rigidbody>() is { MotionEnabled: true } body ) { body.MotionEnabled = false; _froze = true; }
		return true;
	}

	/// <summary>Closes as soon as nobody is inside. Host only.</summary>
	public void Close()
	{
		_kept = _held = false;
		_close = 0;
	}

	void CloseNow()
	{
		Close();
		if ( !Networking.IsHost || !IsOpen ) return;
		IsOpen = false;
		_closed = 0;
		if ( _froze && GetComponent<Rigidbody>() is { } body ) body.MotionEnabled = true;
		_froze = false;
	}

	/// <summary>Becomes a normal object again, for everybody.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	public void RemoveDoor()
	{
		CloseNow();
		Destroy();
	}

	protected override void OnUpdate()
	{
		RPFadingLook? look = IsOpen ? Look : null;
		if ( _shown != look ) Show( look );
		if ( Networking.IsHost && Closing && !SomeoneInside() ) CloseNow();
	}

	protected override void OnDestroy()
	{
		if ( _shown is not null && GameObject.IsValid() && !GameObject.IsDestroyed ) Show( null );
	}

	// ------------------------------------------------------------------ The key

	/// <summary>Only the owner's key counts, never the one of a driver.</summary>
	bool IPlayerControllable.CanControl( Player player ) => false;
	bool IPlayerControllable.HasCreatorInput => Key.IsEnabled;
	void IPlayerControllable.OnControl() => UseKey( Key.Down() );

	/// <summary>Runs on the host while the owner is alive, then one last time with down = false.</summary>
	internal void UseKey( bool down )
	{
		var config = WhiteRP.Config;
		down &= config.AllowFadingDoorKeys;
		var pressed = down && !_wasDown;
		_wasDown = down;
		if ( !down ) { _held = _wanted = false; return; }
		if ( !pressed && !_wanted && !_held ) return;

		var ply = PlayerData.For( Owner );
		var near = ply.IsValid() && !ply.RPArrested && WhiteRP.Body( ply ) is { } body
			&& (config.FadingDoorKeyDistance <= 0 || body.WorldPosition.Distance( WorldPosition ) <= config.FadingDoorKeyDistance);
		if ( !near )
		{
			if ( pressed && ply.IsValid() && !ply.RPArrested ) RPActions.Refuse( ply, RPLanguage.Get( "You are too far from your fading door." ) );
			_held = _wanted = false;
			return;
		}
		if ( _held ) return;

		if ( KeyMode == ButtonMode.Toggle )
		{
			if ( IsOpen && !Closing ) Close();
			else if ( !Cooling ) Open( 0, ply );
			return;
		}
		// Key held: if the door just closed, it opens at the end of the delay
		_wanted = Cooling;
		if ( !_wanted ) _held = Open( 0.1f, ply );
	}

	// ------------------------------------------------------------------ The look

	/// <summary>A keypad or a button stuck on the door keeps its look and its collision.</summary>
	bool Mine( Component part ) => !part.GetComponentInParent<RPDoorControl>( true ).IsValid() && !part.GameObject.FindPlayer().IsValid();

	void Show( RPFadingLook? look )
	{
		foreach ( var (renderer, material) in _looks ) if ( renderer.IsValid() ) renderer.MaterialOverride = material;
		foreach ( var renderer in _hidden ) if ( renderer.IsValid() ) renderer.Enabled = true;
		_looks.Clear();
		_hidden.Clear();
		_shown = look;

		foreach ( var collider in GetComponentsInChildren<Collider>( true ) )
			if ( Mine( collider ) ) collider.Enabled = look is null;
		if ( look is null ) return;

		var ghost = look == RPFadingLook.Invisible ? null : Material.Load( look == RPFadingLook.Ghost ? "models/whiterp/secret_open.vmat" : $"models/whiterp/fading_{look.ToString().ToLowerInvariant()}.vmat" );
		foreach ( var renderer in GetComponentsInChildren<ModelRenderer>( true ) )
		{
			if ( !renderer.Enabled || !Mine( renderer ) ) continue;
			if ( ghost is null ) { renderer.Enabled = false; _hidden.Add( renderer ); continue; }
			_looks[renderer] = renderer.MaterialOverride;
			renderer.MaterialOverride = ghost;
		}
	}

	/// <summary>The door waits until people are out: it never closes on someone.</summary>
	bool SomeoneInside()
	{
		foreach ( var player in Scene.GetAll<Player>() )
			foreach ( var renderer in GetComponentsInChildren<ModelRenderer>( true ) )
			{
				if ( !Mine( renderer ) || renderer.Model is not { } model ) continue;
				for ( var height = 8; height <= 68; height += 20 )
				{
					var point = player.WorldPosition + Vector3.Up * height;
					var near = renderer.WorldTransform.PointToWorld( model.Bounds.ClosestPoint( renderer.WorldTransform.PointToLocal( point ) ) );
					if ( near.Distance( point ) < 18 ) return true;
				}
			}
		return false;
	}
}
