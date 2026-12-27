/// <summary>
/// The WhiteRP tools for the tool gun: the keypad, the button and the fading door. The host checks everything.
/// </summary>
public abstract class RPBuildTool : ToolMode
{
	protected const float Reach = 250;
	/// <summary>Within this distance, a keypad or a button and a door of the same player link by themselves.</summary>
	protected const float AutoLink = 300;

	HighlightOutline _outline;

	protected static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	/// <summary>The calling player, if they are allowed to build. Host only.</summary>
	protected PlayerData Builder()
	{
		var ply = PlayerData.For( Rpc.Caller );
		return ply.IsValid() && !ply.RPArrested && WhiteRP.Body( ply ) is not null ? ply : null;
	}

	protected static bool Owns( Component thing ) => thing.IsValid() && (thing.GetComponent<Ownable>( true )?.Owner == Rpc.Caller || Permissions.Has( Rpc.Caller, Permissions.Admin ));
	protected static bool Near( PlayerData ply, Vector3 place ) => WhiteRP.Body( ply ).EyeTransform.Position.Distance( place ) < Reach;

	protected static IEnumerable<RPDoorControl> Controls( Connection owner ) => Game.ActiveScene.GetAll<RPDoorControl>().Where( x => x.Owner == owner );
	protected static IEnumerable<RPSecretDoor> SecretDoors( Connection owner ) => Game.ActiveScene.GetAll<RPSecretDoor>().Where( x => x.Owner == owner );

	protected static GameObject Root( GameObject go ) => go.IsValid() ? go.Network?.RootGameObject ?? go : null;

	/// <summary>The outlined object under the crosshair, for the player holding the tool.</summary>
	protected abstract GameObject Aimed( SelectionPoint point );

	public override void OnControl()
	{
		var target = Aimed( TraceSelect() );
		if ( target.IsValid() )
		{
			if ( !_outline.IsValid() ) _outline = ObjectHighlight.Create( GameObject );
			_outline.Show( target, HighlightStyle.Hovered );
		}
		else _outline.Hide();
		base.OnControl();
	}

	protected override void OnDisabled()
	{
		base.OnDisabled();
		_outline?.Destroy();
		_outline = null;
	}
}

/// <summary>What the keypad tool and the button tool share: place, link, remove.</summary>
public abstract class RPControlTool : RPBuildTool
{
	RPDoorControl _linking;

	protected abstract string ModelPath { get; }
	/// <summary>The one this tool can edit.</summary>
	protected abstract bool Edits( RPDoorControl control );
	/// <summary>The short name of the tool's texts in tools.json.</summary>
	protected abstract string Hints { get; }
	protected abstract void Send( SelectionPoint point );

	public override string Description => $"#tool.hint.{Hints}.description";

	protected override void OnStart()
	{
		base.OnStart();
		RegisterAction( ToolInput.Primary, () => Control( TraceSelect() ) is { } control && Edits( control ) ? $"#tool.hint.{Hints}.update" : "#tool.hint.keypad.place", OnPlace );
		RegisterAction( ToolInput.Secondary, () => _linking.IsValid() ? "#tool.hint.keypad.link_door" : $"#tool.hint.{Hints}.link", OnLink );
		RegisterAction( ToolInput.Reload, () => "#tool.hint.keypad.remove", OnRemove );
	}

	protected static RPDoorControl Control( SelectionPoint point ) => point.IsValid() ? point.GameObject.GetComponentInParent<RPDoorControl>() : null;
	static RPSecretDoor SecretDoor( SelectionPoint point ) => point.IsValid() ? Root( point.GameObject )?.GetComponent<RPSecretDoor>() : null;

	protected override GameObject Aimed( SelectionPoint point )
	{
		if ( Control( point ) is { } control ) return control.GameObject;
		if ( _linking.IsValid() ) return SecretDoor( point )?.GameObject;
		if ( point.IsValid() ) DebugOverlay.Model( Model.Load( ModelPath ), transform: Place( point ), color: Color.White.WithAlpha( 0.8f ), overlay: false );
		return null;
	}

	static Transform Place( SelectionPoint point ) => new( point.WorldPosition(), point.WorldTransform().Rotation );

	void OnPlace()
	{
		var point = TraceSelect();
		if ( !point.IsValid() ) return;
		Send( point );
		ShootEffects( point );
	}

	void OnLink()
	{
		var point = TraceSelect();
		if ( Control( point ) is { } control ) _linking = control;
		else if ( _linking.IsValid() && SecretDoor( point ) is { } door ) { RpcLink( _linking, door ); _linking = null; }
		else { _linking = null; return; }
		ShootEffects( point );
	}

	void OnRemove()
	{
		var point = TraceSelect();
		if ( Control( point ) is not { } control ) return;
		RpcRemove( control );
		ShootEffects( point );
	}

	// ------------------------------------------------------------------ Host

	protected static float Seconds( float time ) => Math.Clamp( time, WhiteRP.Config.KeypadMinTime, Math.Max( WhiteRP.Config.KeypadMinTime, WhiteRP.Config.KeypadMaxTime ) );

	/// <summary>The one aimed at, if it must be edited instead of placing a new one. refused = the player is not allowed.</summary>
	protected RPDoorControl ToUpdate( PlayerData ply, SelectionPoint point, out bool refused )
	{
		refused = false;
		if ( Control( point ) is not { } known || !Edits( known ) ) return null;
		refused = !Owns( known ) || !FireToolAction( ToolInput.Primary, updatingExisting: true );
		if ( refused ) RPActions.Refuse( ply, L( "not_allowed" ) );
		return known;
	}

	/// <summary>Checks, creates, gives to the player and links to the nearest door. Returns null if refused.</summary>
	protected void Spawn( PlayerData ply, SelectionPoint point, int max, string limit, string linked, string placed, Func<Transform, GameObject, RPDoorControl> create )
	{
		var place = Place( point );
		if ( !Near( ply, place.Position ) ) { RPActions.Refuse( ply, L( "Too far away." ) ); return; }
		if ( Controls( Rpc.Caller ).Count( Edits ) >= max ) { RPActions.Refuse( ply, L( limit, max ) ); return; }
		if ( !CanTarget( point ) || !FireToolAction( ToolInput.Primary ) ) { RPActions.Refuse( ply, L( "not_allowed" ) ); return; }

		var holder = !point.IsWorld && Root( point.GameObject ) is { Network.Active: true } root ? root : null;
		var control = create( place, holder );
		var go = control.GameObject;
		SetOwner( go );
		go.NetworkSpawn( null );
		Track( go );
		AddUndoObject( go, $"#tool.name.{Hints}" );

		var door = SecretDoors( Rpc.Caller ).Where( x => x.WorldPosition.Distance( place.Position ) < AutoLink ).MinBy( x => x.WorldPosition.Distance( place.Position ) );
		if ( door.IsValid() ) control.Doors.Add( door );
		RPActions.Notify( ply, L( door.IsValid() ? linked : placed ), "dialpad" );
		WarnStayOpen( ply, control );
		FirePostToolAction( ToolInput.Primary );
	}

	protected static void WarnStayOpen( PlayerData ply, RPDoorControl control )
	{
		if ( control.StayOpen && !WhiteRP.Config.AllowStayOpen ) RPActions.Refuse( ply, L( "Doors that stay open are turned off on this server." ) );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void RpcLink( RPDoorControl control, RPSecretDoor door )
	{
		if ( Builder() is not { } ply || !Owns( control ) || !Owns( door ) ) return;
		if ( !FireToolAction( ToolInput.Secondary ) ) return;
		if ( control.Doors.Remove( door ) ) { RPActions.Notify( ply, L( "Link removed." ), "link_off" ); return; }
		control.Doors.Add( door );
		RPActions.Notify( ply, L( LinkedText( control ) ), "link" );
	}

	internal static string LinkedText( RPDoorControl control ) => control is RPDoorButton ? "Button linked to your fading door." : "Keypad linked to your fading door.";

	[Rpc.Host( NetFlags.OwnerOnly )]
	void RpcRemove( RPDoorControl control )
	{
		if ( Builder() is not null && Owns( control ) && FireToolAction( ToolInput.Reload ) ) control.GameObject.Destroy();
	}
}

[Title( "#tool.name.keypad" ), Icon( "dialpad" ), ClassName( "keypad" ), Group( "#tool.group.building" )]
public sealed class KeypadTool : RPControlTool
{
	/// <summary>From 1 to 8 digits.</summary>
	[Property, Title( "#tool.setting.keypad_code" ), Order( 0 )]
	public string Code { get; set; } = "1234";

	/// <summary>Stays open until the code is typed again.</summary>
	[Property, Title( "#tool.setting.stay_open" ), Order( 1 )]
	public bool StayOpen { get; set; }

	[Property, Title( "#tool.setting.keypad_time" ), Range( 1, 30 ), Step( 1 ), HideIf( nameof( StayOpen ), true ), Order( 2 )]
	public float OpenTime { get; set; } = 5;

	protected override string ModelPath => RPKeypad.ModelPath;
	protected override string Hints => "keypad";
	protected override bool Edits( RPDoorControl control ) => control is RPKeypad;
	protected override void Send( SelectionPoint point ) => RpcPlace( point, Code, OpenTime, StayOpen );

	[Rpc.Host( NetFlags.OwnerOnly )]
	void RpcPlace( SelectionPoint point, string code, float time, bool stayOpen )
	{
		if ( Builder() is not { } ply || !point.IsValid() || point.IsPlayer ) return;
		code = (code ?? "").Trim();
		if ( code.Length is 0 or > RPKeypad.MaxDigits || !code.All( char.IsAsciiDigit ) ) { RPActions.Refuse( ply, L( "The code is made of 1 to {0} digits.", RPKeypad.MaxDigits ) ); return; }
		time = Seconds( time );

		var known = ToUpdate( ply, point, out var refused ) as RPKeypad;
		if ( refused ) return;
		if ( known.IsValid() )
		{
			known.Code = code;
			known.OpenTime = time;
			known.StayOpen = stayOpen;
			RPActions.Notify( ply, L( "Keypad updated." ), "dialpad" );
			WarnStayOpen( ply, known );
			return;
		}
		Spawn( ply, point, WhiteRP.Config.MaxKeypads, "You already have {0} keypads.", "Keypad linked to your fading door.", "Keypad placed. Now make a fading door next to it.",
			( place, holder ) => RPKeypad.Create( place, code, time, stayOpen, holder ) );
	}
}

[Title( "#tool.name.doorbutton" ), Icon( "radio_button_checked" ), ClassName( "doorbutton" ), Group( "#tool.group.building" )]
public sealed class DoorButtonTool : RPControlTool
{
	/// <summary>Stays open until it is pressed again.</summary>
	[Property, Title( "#tool.setting.stay_open" ), Order( 0 )]
	public bool StayOpen { get; set; }

	[Property, Title( "#tool.setting.keypad_time" ), Range( 1, 30 ), Step( 1 ), HideIf( nameof( StayOpen ), true ), Order( 1 )]
	public float OpenTime { get; set; } = 5;

	protected override string ModelPath => RPDoorButton.ModelPath;
	protected override string Hints => "doorbutton";
	protected override bool Edits( RPDoorControl control ) => control is RPDoorButton;
	protected override void Send( SelectionPoint point ) => RpcPlace( point, OpenTime, StayOpen );

	[Rpc.Host( NetFlags.OwnerOnly )]
	void RpcPlace( SelectionPoint point, float time, bool stayOpen )
	{
		if ( Builder() is not { } ply || !point.IsValid() || point.IsPlayer ) return;
		time = Seconds( time );

		var known = ToUpdate( ply, point, out var refused );
		if ( refused ) return;
		if ( known.IsValid() )
		{
			known.OpenTime = time;
			known.StayOpen = stayOpen;
			RPActions.Notify( ply, L( "Button updated." ), "radio_button_checked" );
			WarnStayOpen( ply, known );
			return;
		}
		Spawn( ply, point, WhiteRP.Config.MaxDoorButtons, "You already have {0} buttons.", "Button linked to your fading door.", "Button placed. Now make a fading door next to it.",
			( place, holder ) => RPDoorButton.Create( place, time, stayOpen, holder ) );
	}
}

[Title( "#tool.name.secretdoor" ), Icon( "door_sliding" ), ClassName( "secretdoor" ), Group( "#tool.group.building" )]
public sealed class SecretDoorTool : RPBuildTool
{
	/// <summary>What the open door looks like.</summary>
	[Property, Title( "#tool.setting.fading_look" ), Order( 0 )]
	public RPFadingLook Look { get; set; }

	[Property, Title( "#tool.setting.fading_key" ), Order( 1 )]
	public ClientInput Key { get; set; }

	[Property, Title( "#tool.setting.fading_key_mode" ), Order( 2 )]
	public ButtonMode KeyMode { get; set; } = ButtonMode.Toggle;

	public override string Description => "#tool.hint.secretdoor.description";

	protected override void OnStart()
	{
		base.OnStart();
		RegisterAction( ToolInput.Primary, () => Prop( TraceSelect() )?.GetComponent<RPSecretDoor>().IsValid() == true ? "#tool.hint.update_settings" : "#tool.hint.secretdoor.make", () => Click( true ) );
		RegisterAction( ToolInput.Secondary, () => "#tool.hint.secretdoor.undo", () => Click( false ) );
	}

	static GameObject Prop( SelectionPoint point )
	{
		if ( !point.IsValid() || point.IsWorld || point.GameObject.GetComponentInParent<RPDoorControl>().IsValid() || Root( point.GameObject ) is not { } root ) return null;
		return root.GetComponent<Prop>().IsValid() || root.GetComponent<BuilderProp>().IsValid() ? root : null;
	}

	protected override GameObject Aimed( SelectionPoint point ) => Prop( point );

	void Click( bool make )
	{
		var point = TraceSelect();
		IsValidState = Prop( point ).IsValid();
		if ( !IsValidState ) return;
		RpcSet( point, make, Look, Key.Key, Key.Action, KeyMode );
		ShootEffects( point );
	}

	[Rpc.Host( NetFlags.OwnerOnly )]
	void RpcSet( SelectionPoint point, bool make, RPFadingLook look, string key, string action, ButtonMode mode )
	{
		if ( Builder() is not { } ply || Prop( point ) is not { } prop ) return;
		if ( !Owns( prop.GetComponent<Ownable>( true ) ) ) { RPActions.Refuse( ply, L( "This object is not yours." ) ); return; }
		if ( !Near( ply, point.WorldPosition() ) ) { RPActions.Refuse( ply, L( "Too far away." ) ); return; }
		var door = prop.GetComponent<RPSecretDoor>();
		if ( !make )
		{
			if ( !door.IsValid() || !FireToolAction( ToolInput.Secondary ) ) return;
			door.RemoveDoor();
			RPActions.Notify( ply, L( "This is a normal object again." ), "door_sliding" );
			return;
		}

		var known = door.IsValid();
		var max = WhiteRP.Config.MaxSecretDoors;
		if ( !known && SecretDoors( Rpc.Caller ).Count() >= max ) { RPActions.Refuse( ply, L( "You already have {0} fading doors.", max ) ); return; }
		if ( !FireToolAction( ToolInput.Primary, updatingExisting: known ) ) return;

		if ( !known ) door = prop.AddComponent<RPSecretDoor>();
		door.Look = Enum.IsDefined( look ) ? look : RPFadingLook.Ghost;
		door.KeyMode = mode;
		door.Key = Bind( key, action );
		if ( door.Key.IsEnabled && !WhiteRP.Config.AllowFadingDoorKeys ) RPActions.Refuse( ply, L( "Keys for fading doors are turned off on this server." ) );
		if ( known ) { RPActions.Notify( ply, L( "Fading door updated." ), "door_sliding" ); return; }

		prop.Network.Refresh();
		RPDoorControl linked = null;
		foreach ( var control in Controls( Rpc.Caller ).Where( x => !x.Doors.Any( y => y.IsValid() ) && x.WorldPosition.Distance( prop.WorldPosition ) < AutoLink ) ) { control.Doors.Add( door ); linked = control; }
		RPActions.Notify( ply, L( linked is not null ? RPControlTool.LinkedText( linked )
			: door.Key.IsEnabled && WhiteRP.Config.AllowFadingDoorKeys ? "Fading door ready. Your key opens it." : "Fading door ready. Now place a keypad next to it." ), "door_sliding" );
		FirePostToolAction( ToolInput.Primary );
	}

	/// <summary>A key sent by a player: always their own, and never a huge text.</summary>
	static ClientInput Bind( string key, string action )
	{
		var input = new ClientInput { Source = InputSource.Creator };
		if ( !string.IsNullOrWhiteSpace( key ) && key.Length <= 64 ) input.Key = key;
		else if ( !string.IsNullOrWhiteSpace( action ) && action.Length <= 64 ) input.Action = action;
		return input;
	}
}
