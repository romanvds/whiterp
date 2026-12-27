public enum RPKeypadState { Idle, Granted, Closed, Denied, Cracking }

/// <summary>
/// The keypad: aim at a key and press E. The right code opens the linked fading doors.
/// The code stays on the host: a player cannot read it from their client.
/// </summary>
[Title( "WhiteRP keypad" ), Icon( "dialpad" )]
public sealed class RPKeypad : RPDoorControl, Component.IPressable
{
	public const string ModelPath = "models/whiterp/keypad.vmdl";
	public const int MaxDigits = 8;
	/// <summary>The front face, in units.</summary>
	public const float Width = 5.2f, Height = 8, Front = 1.06f;
	/// <summary>Keys from top to bottom and left to right. 10 = clear, 11 = confirm.</summary>
	public static readonly int[] Keys = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 0, 11 };

	[Sync( SyncFlags.FromHost )] public RPKeypadState State { get; private set; }
	/// <summary>How many digits are typed. Only the host knows which ones.</summary>
	[Sync( SyncFlags.FromHost )] public int Typed { get; private set; }

	/// <summary>The key the local player is looking at, -1 if none.</summary>
	public int Hover { get; private set; } = -1;

	/// <summary>Host only.</summary>
	public string Code { get; set; } = "";

	string _typed = "";
	RealTimeUntil _back;

	// ------------------------------------------------------------------ Creating

	/// <summary>The keypad that was hit.</summary>
	public static new RPKeypad From( SceneTraceResult hit ) => RPDoorControl.From( hit ) as RPKeypad;

	internal static RPKeypad Create( Transform place, string code, float openTime, bool stayOpen = false, GameObject holder = null )
	{
		var keypad = Create<RPKeypad>( "WhiteRP - Keypad", ModelPath, place, openTime, stayOpen, holder );
		var go = keypad.GameObject;
		keypad.Code = code;

		var face = new GameObject( go, true, "Screen" ) { LocalPosition = new Vector3( Front, 0, 0 ), LocalScale = 0.125f };
		var panel = face.AddComponent<Sandbox.WorldPanel>();
		panel.PanelSize = new Vector2( Width, Height ) * 160;
		face.AddComponent<WhiteRPUI.RPKeypadScreen>();

		go.Enabled = true;
		return keypad;
	}

	// ------------------------------------------------------------------ Typing

	/// <summary>The key being looked at, or -1.</summary>
	int KeyAt( Ray ray )
	{
		var start = WorldTransform.PointToLocal( ray.Position );
		var way = WorldTransform.NormalToLocal( ray.Forward );
		if ( way.x >= -0.01f || start.x <= Front ) return -1;
		var hit = start + way * ((start.x - Front) / -way.x);
		var column = (hit.y / Width + 0.5f - 0.05f) / 0.3f;
		var row = (0.5f - hit.z / Height - 0.28f) / 0.17f;
		if ( column < 0 || column >= 3 || row < 0 || row >= 4 ) return -1;
		return Keys[(int)row * 3 + (int)column];
	}

	static Ray RayOf( Component.IPressable.Event e ) => e.Ray ?? e.Source?.GetComponent<Player>()?.EyeTransform.ForwardRay ?? default;

	void Component.IPressable.Look( Component.IPressable.Event e ) => Hover = KeyAt( RayOf( e ) );
	void Component.IPressable.Blur( Component.IPressable.Event e ) => Hover = -1;
	bool Component.IPressable.Pressing( Component.IPressable.Event e ) => false;

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		var key = KeyAt( RayOf( e ) );
		if ( key < 0 ) return false;
		RpcKey( key );
		return true;
	}

	[Rpc.Host]
	void RpcKey( int key )
	{
		if ( Presser() is { } ply ) Type( ply, key );
	}

	internal void Type( PlayerData ply, int key )
	{
		if ( State != RPKeypadState.Idle || key is < 0 or > 11 ) return;
		if ( key == 11 )
		{
			if ( _typed.Length == 0 ) return;
			if ( _typed == Code ) Grant( ply ); else Deny( ply );
			return;
		}
		if ( key == 10 ) _typed = "";
		else if ( _typed.Length < MaxDigits ) _typed += key.ToString();
		Typed = _typed.Length;
		WhiteRP.PlaySound( "sounds/whiterp/keypad_key.vsnd", WorldPosition, 0.7f, key == 10 ? 0.8f : 1 );
	}

	/// <summary>Same as the right code: opens the linked doors, or closes them if the keypad leaves them open. Host only.</summary>
	/// <param name="openOnly">Open without ever closing, like the keypad cracker.</param>
	public void Grant( PlayerData ply, bool openOnly = false )
	{
		if ( !Networking.IsHost ) return;
		if ( !WhiteRP.HookRun( new RPEvent { Name = "KeypadOpened", Player = ply, Object = GameObject } ) ) { Deny( ply ); return; }
		var opened = Trigger( ply, openOnly );
		Finish( opened ? RPKeypadState.Granted : RPKeypadState.Closed, Keeps ? 1.5f : OpenTime, "sounds/whiterp/keypad_ok.vsnd" );
	}

	void Deny( PlayerData ply )
	{
		WhiteRP.HookRun( new RPEvent { Name = "KeypadRefused", Player = ply, Object = GameObject } );
		Finish( RPKeypadState.Denied, 1.5f, "sounds/whiterp/keypad_no.vsnd" );
	}

	void Finish( RPKeypadState state, float seconds, string sound )
	{
		State = state;
		_typed = "";
		Typed = 0;
		_back = seconds;
		WhiteRP.PlaySound( sound, WorldPosition );
	}

	// ------------------------------------------------------------------ Cracking

	/// <summary>The keypad cracker: a bar on the screen, some noise, then the door opens. Host only.</summary>
	internal bool Crack( PlayerData ply )
	{
		if ( State != RPKeypadState.Idle ) return false;
		if ( !WhiteRP.HookRun( new RPEvent { Name = "KeypadCrack", Player = ply, Object = GameObject } ) ) { RPActions.Refuse( ply, RPLanguage.Get( "not_allowed" ) ); return false; }
		var time = WhiteRP.Config.KeypadCrackTime;
		if ( !RPWork.Start( ply, RPLanguage.Get( "Cracking the keypad" ), time, () => { if ( this.IsValid() ) Grant( ply, true ); },
			() => this.IsValid() && State == RPKeypadState.Cracking && WhiteRP.Body( ply ) is { } body && body.EyeTransform.Position.Distance( WorldPosition ) < 160,
			"sounds/whiterp/cracker.vsnd" ) ) return false;
		State = RPKeypadState.Cracking;
		_typed = "";
		Typed = 0;
		_back = time + 1;
		_cracker = ply;
		return true;
	}

	PlayerData _cracker;

	protected override void OnUpdate()
	{
		if ( !Networking.IsHost || State == RPKeypadState.Idle ) return;
		if ( State == RPKeypadState.Cracking && _back > 0.9f && _cracker.IsValid() && _cracker.RPWorking ) return;
		if ( State != RPKeypadState.Cracking && _back > 0 ) return;
		State = RPKeypadState.Idle;
	}
}
