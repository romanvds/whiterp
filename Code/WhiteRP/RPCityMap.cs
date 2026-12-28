/// <summary>
/// The picture of the city for the mini-map and the large map. Made on each computer: nothing is sent by the host.
/// It is a photo from the sky, taken when the map is loaded, then kept. North (+Y) is up.
/// </summary>
public static class RPCityMap
{
	public record Tile( Texture Picture, Vector2 Min, Vector2 Size );

	/// <summary>Something to show on the maps, like the marker of the player.</summary>
	public class Mark
	{
		public Vector3 Position { get; set; }
		/// <summary>Icon, to pick on fonts.google.com/icons</summary>
		public string Icon { get; set; } = "location_on";
		public Color Color { get; set; } = Color.White;
		/// <summary>Stays on the edge of the mini-map when it is too far.</summary>
		public bool AlwaysVisible { get; set; }
	}

	/// <summary>The pieces of the picture. Empty while the photo is not ready, or if it failed.</summary>
	public static IReadOnlyList<Tile> Tiles => _tiles;
	static List<Tile> _tiles = new();

	/// <summary>The area of the picture, seen from above. Size zero = not known.</summary>
	public static Rect Area { get; private set; }

	/// <summary>The marker of this player. Nobody else sees it.</summary>
	public static Mark Waypoint { get; private set; }

	/// <summary>The marks to draw. Places, shops or a route can be added here later.</summary>
	public static IEnumerable<Mark> Marks { get { if ( Waypoint is not null ) yield return Waypoint; } }

	internal static string Key { get; private set; }

	public static void ToggleWaypoint( Vector3 position, float near )
	{
		if ( Waypoint is { } old && ((Vector2)old.Position).Distance( position ) <= near ) Waypoint = null;
		else Waypoint = new Mark { Position = position, Color = WhiteRP.Config.AccentColor, AlwaysVisible = true };
	}

	internal static void Start( string key )
	{
		Key = key;
		Waypoint = null;
		Area = default;
		Replace( new() );
	}

	internal static void Show( Rect area, List<Tile> tiles )
	{
		Area = area;
		Replace( tiles );
	}

	static void Replace( List<Tile> tiles )
	{
		var old = _tiles;
		_tiles = tiles;
		foreach ( var tile in old ) if ( !tiles.Contains( tile ) && tile.Picture.IsValid() && string.IsNullOrEmpty( tile.Picture.ResourcePath ) ) tile.Picture.Dispose();
	}
}

/// <summary>
/// Takes the photo of the map: finds its limits, goes under the ceiling if there is one, then photographs it in one or several pieces.
/// </summary>
[Title( "WhiteRP city photo" ), Icon( "map" )]
public sealed class RPCityPhoto : Component
{
	/// <summary>Widest area, in units, and most pixels on one side of the whole picture.</summary>
	const float MaxArea = 60000;
	const int TileSize = 2048, MaxTiles = 2;
	const string Hidden = "whiterp_photo_hidden";
	static readonly Color32 Empty = new( 255, 0, 255 );

	MapInstance _instance;
	string _key;
	int _turn;
	float? _light;

	/// <summary>What the last photo cost, for the tests.</summary>
	internal static string Report { get; private set; } = "";

	protected override void OnUpdate()
	{
		if ( !WhiteRP.Config.MiniMap && !WhiteRP.Config.BigMap ) return;
		if ( WhiteRP.Revision == 0 || Scene.Get<MapInstance>() is not { IsLoaded: true } instance ) return;
		if ( !Player.FindLocalPlayer().IsValid() || RPWorld.Current is not { City: not null } ) return;

		var map = RPMapSetup.Current;
		var key = $"{instance.MapName}|{map?.MapMin}|{map?.MapMax}|{map?.MapHeight}|{map?.MapPicture}|{string.Join( ",", map?.Hide ?? new() )}";
		if ( _instance == instance && _key == key ) return;
		_instance = instance;
		_key = key;
		if ( RPCityMap.Key == key && RPCityMap.Tiles.Count > 0 ) return; // the same map again: the photo is still good
		RPCityMap.Start( key );
		_light = null;
		_ = Take( map, ++_turn );
	}

	async Task Take( RPMap map, int turn )
	{
		try
		{
			// The scenery is still arriving on the graphics card
			await Task.DelayRealtimeSeconds( 1.5f );
			if ( turn != _turn || !_instance.IsValid() ) return;

			var clock = System.Diagnostics.Stopwatch.StartNew();
			var box = Limits( map );
			if ( box.Size.x < 1 || box.Size.y < 1 ) { Report = "nothing to photograph"; return; }
			var ground = Ground( box );
			var top = map?.MapHeight > 0 ? map.MapHeight : FindHeight( box, ground );
			var bottom = Math.Min( box.Mins.z, ground - 100 ) - 50;
			var given = map is not null && map.MapMax != map.MapMin;

			if ( given && !string.IsNullOrWhiteSpace( map.MapPicture ) && Texture.Load( map.MapPicture, false ) is { IsValid: true, IsError: false } picture )
			{
				var ready = Area( box );
				RPCityMap.Show( ready, new() { new( picture, ready.Position, ready.Size ) } );
				Report = "ready-made picture";
				return;
			}

			var area = Area( box );
			if ( !given )
				for ( var pass = 0; pass < 2; pass++ )
				{
					var smaller = await Trim( area, top, bottom );
					if ( turn != _turn || !IsValid ) return;
					var enough = smaller.Width > area.Width * 0.6f && smaller.Height > area.Height * 0.6f;
					area = smaller;
					if ( enough ) break;
				}
			var measured = clock.ElapsedMilliseconds;

			// First a quick picture, then a second one when the textures arrived in full quality
			await Photograph( area, top, bottom, turn );
			var first = clock.ElapsedMilliseconds;
			await Task.DelayRealtimeSeconds( 8 );
			if ( turn != _turn || !IsValid ) return;
			clock.Restart();
			await Photograph( area, top, bottom, turn );
			Report = $"area {area.Width:0} x {area.Height:0}, height {top:0}, ground {ground:0}, {RPCityMap.Tiles.Count} pieces, limits {measured} ms, first photo {first - measured} ms, second {clock.ElapsedMilliseconds} ms, longest freeze {_worst} ms";
			Log.Info( $"[WhiteRP] City map: {Report}" );
		}
		catch ( TaskCanceledException ) { }
		catch ( Exception e )
		{
			// The maps keep a plain background, the arrow and the marker
			Report = $"failed: {e.Message}";
			Log.Info( $"[WhiteRP] City map: no picture ({e.Message})" );
		}
	}

	static Rect Area( BBox box ) => new( box.Mins.x, box.Mins.y, box.Size.x, box.Size.y );

	// ------------------------------------------------------------------ What to photograph

	/// <summary>Around everything visible in the map, except the sky.</summary>
	BBox Limits( RPMap map )
	{
		if ( map is not null && map.MapMax != map.MapMin ) return new BBox( Vector3.Min( map.MapMin, map.MapMax ), Vector3.Max( map.MapMin, map.MapMax ) );

		BBox? all = null;
		void Add( BBox box )
		{
			var size = box.Size;
			if ( !float.IsFinite( size.Length ) || size.Length < 1 || size.Length > 1_000_000 ) return;
			all = all is { } sum ? sum.AddBBox( box ) : box;
		}

		foreach ( var part in _instance.GameObject.Components.GetAll<Component>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( part is ModelRenderer { Model: not null } look && !Sky( look.Model.ResourcePath ) && !Sky( look.GameObject ) ) Add( look.Bounds );
			else if ( part is Collider { IsTrigger: false } body && !Sky( body.GameObject ) ) Add( body.GetWorldBounds() );
		}
		if ( all is null || _instance.Bounds.Size.Length > 1 ) Add( _instance.Bounds );
		if ( all is not { } found ) return default;

		// A huge map: only the part around the spawns
		var center = Middle( found );
		for ( var i = 0; i < 2; i++ )
		{
			if ( found.Size[i] <= MaxArea ) continue;
			var from = Math.Clamp( center[i] - MaxArea / 2, found.Mins[i], found.Maxs[i] - MaxArea );
			found.Mins[i] = from;
			found.Maxs[i] = from + MaxArea;
		}
		return found;
	}

	static bool Sky( string name ) => name is not null && name.Contains( "sky", StringComparison.OrdinalIgnoreCase );

	/// <summary>Part of the far scenery (the "3D Skybox" of a map).</summary>
	bool Sky( GameObject part )
	{
		for ( ; part.IsValid() && part != _instance.GameObject; part = part.Parent ) if ( Sky( part.Name ) ) return true;
		return false;
	}

	List<Vector3> Spawns() => Scene.GetAll<SpawnPoint>().Select( x => x.WorldPosition ).ToList();

	Vector3 Middle( BBox box )
	{
		var spawns = Spawns();
		if ( Player.FindLocalPlayer() is { } body && body.IsValid() ) spawns.Add( body.WorldPosition );
		return spawns.Count == 0 ? box.Center : new Vector3( spawns.Average( x => x.x ), spawns.Average( x => x.y ), spawns.Average( x => x.z ) );
	}

	/// <summary>The height where the players usually are.</summary>
	float Ground( BBox box )
	{
		var heights = Spawns().Select( x => x.z ).OrderBy( x => x ).ToList();
		if ( heights.Count == 0 && Player.FindLocalPlayer() is { } body && body.IsValid() ) heights.Add( body.WorldPosition.z );
		return heights.Count == 0 ? box.Mins.z : heights[heights.Count / 2];
	}

	SceneTraceResult Ray( Vector3 from, Vector3 to ) => Scene.Trace.Ray( from, to ).WithoutTags( "player", "playercontroller", "trigger" ).Run();

	/// <summary>From where the photo is taken: above the roofs, but under the lid of the sky or the ceiling of an indoor map.</summary>
	float FindHeight( BBox box, float ground )
	{
		const int steps = 40;
		var top = box.Maxs.z + 10;
		var hits = new List<float>();

		for ( var lid = 0; lid < 3; lid++ )
		{
			hits.Clear();
			for ( var x = 0; x < steps; x++ )
				for ( var y = 0; y < steps; y++ )
				{
					var at = new Vector3( box.Mins.x + box.Size.x * (x + 0.5f) / steps, box.Mins.y + box.Size.y * (y + 0.5f) / steps, 0 );
					var tr = Ray( at.WithZ( top ), at.WithZ( box.Mins.z - 10 ) );
					if ( tr.Hit && !tr.StartedSolid ) hits.Add( tr.EndPosition.z );
				}
			if ( hits.Count == 0 ) return top;

			// Most of the map covered at the same height, above the heads: it is a lid
			var level = hits.Where( x => x > ground + 100 ).GroupBy( x => MathF.Round( x / 16 ) ).OrderByDescending( x => x.Count() ).FirstOrDefault();
			if ( level is null || level.Count() < hits.Count * 0.7f ) break;
			top = level.Min() - 40;
		}

		// The ceiling of the rooms where the players appear
		var places = Spawns();
		if ( Player.FindLocalPlayer() is { } body && body.IsValid() ) places.Add( body.WorldPosition );
		var ceilings = places.Select( x => Ray( x + Vector3.Up * 40, x + Vector3.Up * 1000 ) ).Where( x => x.Hit ).Select( x => x.EndPosition.z ).OrderBy( x => x ).ToList();
		if ( ceilings.Count == 0 ) return top;
		var ceiling = ceilings[ceilings.Count / 2];

		// Under it if everything has a roof. Some ceilings stop nothing from above: then, nothing is much higher than the rooms
		var closed = top < box.Maxs.z || hits.Count( x => x > ground + 90 ) >= hits.Count * 0.9f || (ceilings.Count >= places.Count * 0.8f && box.Maxs.z < ceiling + 200);
		if ( !closed ) return top;
		return Math.Min( top, Math.Max( ground + 80, ceiling - Math.Max( 6, (ceiling - ground) * 0.25f ) ) ); // lower than the lamps
	}

	// ------------------------------------------------------------------ The camera

	CameraComponent _camera;
	long _worst;

	CameraComponent Camera()
	{
		if ( _camera.IsValid() ) return _camera;
		var go = new GameObject( false, "WhiteRP - City photo" );
		go.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		_camera = go.AddComponent<CameraComponent>();
		_camera.IsMainCamera = false;
		_camera.Priority = -1000;
		_camera.Orthographic = true;
		_camera.EnablePostProcessing = false;
		_camera.ZNear = 1;
		_camera.DebugMode = SceneCameraDebugMode.Albedo; // the colors only: the same by night or in the fog
		_camera.RenderExcludeTags.Add( Hidden );
		_camera.RenderExcludeTags.Add( "skybox" );
		_camera.WorldRotation = Rotation.LookAt( Vector3.Down, Vector3.Left );
		go.Enabled = true;
		_camera.Enabled = false; // it never films, it only takes photos
		return _camera;
	}

	/// <summary>One photo of a square area, at once.</summary>
	Texture Shoot( Vector2 min, float side, float top, float bottom, int pixels, Color background )
	{
		var clock = System.Diagnostics.Stopwatch.StartNew();
		var picture = Texture.CreateRenderTarget().WithSize( pixels, pixels ).WithFormat( ImageFormat.RGBA8888 ).Create();
		var camera = Camera();
		camera.OrthographicHeight = side;
		camera.ZFar = top - bottom;
		camera.BackgroundColor = background;
		camera.WorldPosition = new Vector3( min.x + side / 2, min.y + side / 2, top );

		// Players, vehicles and placed objects are not part of the map
		var hidden = Scene.GetAll<ModelRenderer>().Where( x => x.SceneObject.IsValid() && (!_instance.GameObject.IsDescendant( x.GameObject ) || Sky( x.GameObject )) ).Select( x => x.SceneObject ).ToList();
		foreach ( var look in hidden ) look.Tags.Add( Hidden );
		try
		{
			if ( !camera.RenderToTexture( picture, new Sandbox.Rendering.ViewSetup { EnableUI = false, EnablePostprocessing = false, EnableDebugOverlays = false } ) ) throw new Exception( "the camera gave nothing" );
		}
		catch { picture.Dispose(); throw; }
		finally { foreach ( var look in hidden ) if ( look.IsValid() ) look.Tags.Remove( Hidden ); }
		_worst = Math.Max( _worst, clock.ElapsedMilliseconds );
		return picture;
	}

	async Task<Bitmap> Read( Texture picture )
	{
		Bitmap copy = null;
		picture.GetBitmapAsync( x => copy = x );
		for ( RealTimeSince time = 0; copy is null && time < 10; ) await Task.Frame();
		picture.Dispose();
		return copy ?? throw new Exception( "the photo could not be read" );
	}

	/// <summary>Cuts the empty borders and the objects lost far away.</summary>
	async Task<Rect> Trim( Rect area, float top, float bottom )
	{
		const int size = 512;
		var side = Math.Max( area.Width, area.Height );
		using var photo = await Read( Shoot( area.Position, side, top, bottom, size, Empty ) );
		_light = Light( photo, Empty );
		var pixels = photo.GetPixels32();
		var columns = new int[size];
		var rows = new int[size];
		for ( var y = 0; y < size; y++ )
			for ( var x = 0; x < size; x++ )
			{
				var p = pixels[y * size + x];
				if ( p.r > 235 && p.g < 20 && p.b > 235 ) continue;
				columns[x]++;
				rows[y]++;
			}

		var cell = side / size;
		var (left, right) = Used( columns );
		var (up, down) = Used( rows );
		return new Rect( area.Left + (left - 1) * cell, area.Top + (size - down - 2) * cell, (right - left + 3) * cell, (down - up + 3) * cell );
	}

	/// <summary>The first and the last line that really show something.</summary>
	internal static (int From, int To) Used( int[] counts )
	{
		var least = Math.Max( 1, counts.Max() * 0.03f );
		var from = Array.FindIndex( counts, x => x >= least );
		return from < 0 ? (0, counts.Length - 1) : (from, Array.FindLastIndex( counts, x => x >= least ));
	}

	/// <summary>A dark map gets brighter and a white one darker, so that the arrow and the marks stay easy to see.</summary>
	static float Light( Bitmap photo, Color32 background )
	{
		var pixels = photo.GetPixels32();
		long sum = 0, count = 0;
		for ( var i = 0; i < pixels.Length; i += 97 )
		{
			var p = pixels[i];
			if ( p.r == background.r && p.g == background.g && p.b == background.b ) continue;
			sum += p.r + p.g + p.b;
			count += 3;
		}
		return count == 0 ? 1 : Math.Clamp( 105f / Math.Max( 1, sum / (float)count ), 0.6f, 1.8f );
	}

	async Task Photograph( Rect area, float top, float bottom, int turn )
	{
		var longest = Math.Max( area.Width, area.Height );
		var pieces = longest / TileSize > 3 ? MaxTiles : 1;
		var side = longest / pieces;
		var background = Color.Parse( WhiteRP.Config.PanelLightColor ) ?? Color.Black;
		var tiles = new List<RPCityMap.Tile>();
		// The empty places get the same brightness change as the rest, and must end with the color of the panel
		var light = _light ?? 1;
		var paint = new Color( Math.Min( 1, background.r / light ), Math.Min( 1, background.g / light ), Math.Min( 1, background.b / light ) );

		for ( var x = 0; x * side < area.Width - 1; x++ )
			for ( var y = 0; y * side < area.Height - 1; y++ )
			{
				var min = area.Position + new Vector2( x, y ) * side;
				using var photo = await Read( Shoot( min, side, top, bottom, TileSize, paint ) );
				if ( turn != _turn || !IsValid ) return;
				_light ??= Light( photo, paint );
				// Adjust adds brightness and turns the contrast around the middle grey: together, they multiply the colors
				photo.Adjust( 0.5f + _light.Value / 2, _light.Value, 1, 0 );
				tiles.Add( new( photo.ToTexture( true ), min, side ) );
				await Task.Frame();
			}
		if ( turn == _turn && IsValid ) RPCityMap.Show( area, tiles );
	}

	protected override void OnDestroy()
	{
		_turn++;
		if ( _camera.IsValid() ) _camera.GameObject.Destroy();
	}
}
