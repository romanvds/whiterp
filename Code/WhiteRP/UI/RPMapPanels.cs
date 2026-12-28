using Sandbox.UI;

namespace WhiteRPUI;

/// <summary>Draws the picture of the city, the marks and the arrow of the player.</summary>
public abstract class RPMapPanel : Panel
{
	protected static RPSettings C => RPInterface.Config;
	protected static Color Accent => C.AccentColor;

	protected static Vector3 Here => Player.FindLocalPlayer() is { } body && body.IsValid() ? body.WorldPosition : Game.ActiveScene?.Camera?.WorldPosition ?? default;
	/// <summary>Where the player looks, clockwise from the north.</summary>
	protected static float Heading => 90 - (Game.ActiveScene?.Camera?.WorldRotation.Yaw() ?? 0);

	/// <summary>The marks, places and pictures all use this: a place of the world to a place of the panel.</summary>
	internal static Vector2 ToPanel( Vector2 world, Vector2 center, Vector2 middle, float unitsPerPixel, float turn )
	{
		var x = (world.x - center.x) / unitsPerPixel;
		var y = (center.y - world.y) / unitsPerPixel;
		var (sin, cos) = MathF.SinCos( turn.DegreeToRadian() );
		return middle + new Vector2( x * cos - y * sin, x * sin + y * cos );
	}

	protected static void DrawCity( Painter painter, Vector2 center, Vector2 middle, float unitsPerPixel, float turn )
	{
		using var scope = painter.Scope();
		painter.Translate( middle );
		painter.Rotate( turn );
		foreach ( var tile in RPCityMap.Tiles )
		{
			if ( !tile.Picture.IsValid() ) continue;
			// One pixel more, or the background shows between two pieces
			var rect = new Rect( (tile.Min.x - center.x) / unitsPerPixel, (center.y - tile.Min.y - tile.Size.y) / unitsPerPixel, tile.Size.x / unitsPerPixel, tile.Size.y / unitsPerPixel );
			painter.Texture( tile.Picture, rect.Grow( 0.5f ) );
		}
	}

	protected static void DrawArrow( Painter painter, Vector2 at, float turn, float size )
	{
		using var scope = painter.Scope();
		painter.Translate( at );
		painter.Rotate( turn );
		painter.Fill = Color.White;
		painter.Stroke = Stroke.Solid( new Color( 0.06f, 0.07f, 0.09f ), Math.Max( 1, size * 0.13f ) );
		painter.Polygon( [new Vector2( 0, -size ), new Vector2( size * 0.72f, size * 0.8f ), new Vector2( 0, size * 0.42f ), new Vector2( -size * 0.72f, size * 0.8f )] );
	}

	protected static void DrawMark( Painter painter, Vector2 at, RPCityMap.Mark mark, float size )
	{
		using var scope = painter.Scope();
		painter.Fill = mark.Color;
		painter.Stroke = Stroke.Solid( new Color( 0.06f, 0.07f, 0.09f ), Math.Max( 1, size * 0.09f ) );
		painter.Circle( at, size * 0.5f );
		painter.TextStyle = new TextStyle( "Material Symbols Outlined", size * 0.72f, new Color( 0.06f, 0.07f, 0.09f ) ) { Alignment = TextFlag.Center };
		painter.Text( mark.Icon, new Rect( at - size, size * 2 ) );
	}

	public override void Tick() => MarkRenderDirty();
}

/// <summary>The round map at the top right.</summary>
public sealed class RPMiniMap : RPMapPanel
{
	const float Margin = 32;
	float _zoom = 1;

	/// <summary>Room taken at the top right, in pixels of the interface. The messages go below. 0 = no mini-map.</summary>
	public static float Room { get; private set; }

	/// <summary>The zoom chosen by this player, in percent. Kept on this computer.</summary>
	[ConVar( "whiterp.minimap_zoom", ConVarFlags.Saved )]
	public static int PlayerZoom { get; set; } = 100;

	static readonly int[] Zooms = { 20, 30, 40, 50, 65, 80, 100, 130, 170, 220 };
	static RealTimeSince _changed = 60;

	/// <summary>+1 = closer, -1 = more of the city. The mini-map shows itself for a moment, even over a menu.</summary>
	public static void ChangeZoom( int way )
	{
		var zoom = way > 0 ? Zooms.FirstOrDefault( x => x > PlayerZoom, Zooms[^1] ) : Zooms.LastOrDefault( x => x < PlayerZoom, Zooms[0] );
		ConsoleSystem.SetValue( "whiterp.minimap_zoom", $"{zoom}" );
		_changed = 0;
	}

	static bool Choosing => _changed < 4 && (RPInterface.MenuOpen || RPInterface.MapOpen);

	static bool Shown => C.MiniMap && C.HudEnabled && RPInterface.Me.IsValid() && (Choosing || Free);

	static bool Free => !RPInterface.MenuOpen && !RPInterface.MapOpen && !RPInterface.Letter.IsValid() && !SpawnMenuHost.IsOpen
		&& Game.ActiveScene?.Get<PhotoModeSystem>() is not { IsActive: true };

	public override void Tick()
	{
		base.Tick();
		var size = Math.Clamp( C.MiniMapSize, 100, 500 );
		var shown = Shown;
		Style.Width = Style.Height = size;
		Style.Top = Style.Right = Margin;
		SetClass( "hidden", !shown );
		SetClass( "choosing", Choosing );
		Room = shown ? Margin + size : 0;

		_zoom = _zoom.LerpTo( InVehicle ? 1.6f : 1, Math.Min( 1, RealTime.Delta * 3 ) );
	}

	/// <summary>Seated in a car, or in anything built by a player that is moving.</summary>
	internal static bool InVehicle => Player.FindLocalPlayer() is { } body && body.IsValid() && body.GetComponentInParent<BaseChair>( false ) is { } seat
		&& (seat.GetComponentInParent<FourWheelVehicle>() is not null || seat.GetComponentInParent<Rigidbody>() is { } mass && mass.Velocity.Length > 150);

	public override void OnDeleted()
	{
		base.OnDeleted();
		Room = 0;
	}

	public override void OnDraw( Painter painter )
	{
		if ( !Shown ) return;
		var size = painter.Bounds.Size;
		var middle = size / 2;
		var scale = ScaleToScreen;
		var radius = size.x / 2;
		var ring = 3 * scale;
		var inside = radius - ring;
		if ( inside <= 4 ) return;

		var here = Here;
		var heading = Heading;
		var turn = C.MiniMapRotate ? -heading : 0;
		var unitsPerPixel = Math.Max( 100, C.MiniMapZoom ) * 100 / Math.Clamp( PlayerZoom, Zooms[0], Zooms[^1] ) * _zoom / inside;

		painter.Fill = (Color)C.PanelLightColor;
		painter.Circle( middle, inside );
		using ( painter.Scope() )
		{
			painter.Clip( new Rect( middle - inside, inside * 2 ), inside );
			DrawCity( painter, here, middle, unitsPerPixel, turn );
		}
		using ( painter.Scope() )
		{
			painter.Fill = Fill.None;
			painter.Stroke = Stroke.Solid( ((Color)C.PanelColor).WithAlpha( 1 ), ring * 2 );
			painter.Circle( middle, radius - ring );
		}

		foreach ( var mark in RPCityMap.Marks )
		{
			var at = ToPanel( mark.Position, here, middle, unitsPerPixel, turn );
			var away = at - middle;
			var limit = inside - 12 * scale;
			if ( away.Length > limit )
			{
				if ( !mark.AlwaysVisible ) continue;
				at = middle + away.Normal * limit;
			}
			DrawMark( painter, at, mark, 24 * scale );
		}

		DrawArrow( painter, middle, heading + turn, 11 * scale );

		var north = ToPanel( new Vector2( 0, 1 ), Vector2.Zero, Vector2.Zero, 1, turn ) * (radius - ring);
		using ( painter.Scope() )
		{
			painter.Fill = ((Color)C.PanelColor).WithAlpha( 1 );
			painter.Circle( middle + north, 10 * scale );
			painter.TextStyle = new TextStyle( "Roboto", 13 * scale, (Color)C.TextColor ) { FontWeight = 700, Alignment = TextFlag.Center };
			painter.Text( "N", new Rect( middle + north - 12 * scale, 24 * scale ) );
		}
	}
}

/// <summary>The picture inside the large map: wheel to zoom, drag to move, right click for the marker.</summary>
public sealed class RPMapCanvas : RPMapPanel
{
	Vector2 _center;
	float _unitsPerPixel; // screen pixels
	bool _following = true, _dragging;
	Vector2 _last;

	public void BackToMe()
	{
		_following = true;
		_unitsPerPixel = 0;
	}

	Vector2 Size => Box.Rect.Size;

	(float Min, float Max) Zooms()
	{
		var area = RPCityMap.Area;
		var whole = area.Width > 1 ? Math.Max( area.Width / Math.Max( 1, Size.x ), area.Height / Math.Max( 1, Size.y ) ) * 1.1f : 20;
		return (Math.Min( 1.2f, whole ), Math.Max( 2, whole ));
	}

	Vector2 ToWorld( Vector2 at ) => _center + new Vector2( at.x - Size.x / 2, Size.y / 2 - at.y ) * _unitsPerPixel;

	public override void Tick()
	{
		base.Tick();
		if ( Size.x < 2 ) return;
		var (min, max) = Zooms();
		if ( _unitsPerPixel <= 0 ) _unitsPerPixel = Math.Clamp( 6000 / Size.y, min, max );
		_unitsPerPixel = Math.Clamp( _unitsPerPixel, min, max );
		if ( _following ) _center = Here;

		if ( _dragging )
		{
			var moved = MousePosition - _last;
			_last = MousePosition;
			if ( moved.Length > 0 ) { _following = false; _center += new Vector2( -moved.x, moved.y ) * _unitsPerPixel; }
		}
		if ( _following || RPCityMap.Area is not { Width: > 1 } area ) return;
		_center = new Vector2( Math.Clamp( _center.x, area.Left, area.Right ), Math.Clamp( _center.y, area.Top, area.Bottom ) );
	}

	public override void OnMouseWheel( Vector2 value )
	{
		var (min, max) = Zooms();
		var under = ToWorld( MousePosition );
		_unitsPerPixel = Math.Clamp( _unitsPerPixel * MathF.Pow( 1.2f, value.y ), min, max );
		// What is under the mouse stays there
		if ( !_following ) _center += under - ToWorld( MousePosition );
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton == MouseButtons.Left ) { _dragging = true; _last = MousePosition; }
		if ( e.MouseButton == MouseButtons.Right ) RPCityMap.ToggleWaypoint( ToWorld( MousePosition ), 16 * ScaleToScreen * _unitsPerPixel );
		e.StopPropagation();
	}

	protected override void OnMouseUp( MousePanelEvent e )
	{
		base.OnMouseUp( e );
		_dragging = false;
	}

	public override void OnDraw( Painter painter )
	{
		if ( _unitsPerPixel <= 0 ) return;
		var middle = painter.Bounds.Size / 2;
		var scale = ScaleToScreen;
		painter.Clip( painter.Bounds, 0 );
		DrawCity( painter, _center, middle, _unitsPerPixel, 0 );
		foreach ( var mark in RPCityMap.Marks ) DrawMark( painter, ToPanel( mark.Position, _center, middle, _unitsPerPixel, 0 ), mark, 34 * scale );
		DrawArrow( painter, ToPanel( Here, _center, middle, _unitsPerPixel, 0 ), Heading, 13 * scale );
	}
}
