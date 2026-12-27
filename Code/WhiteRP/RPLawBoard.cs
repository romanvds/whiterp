/// <summary>
/// The board of laws the mayor places in the city. It always shows the current laws.
/// </summary>
public sealed class RPLawBoard : Component
{
	const string BoardModel = "models/whiterp/law_board.vmdl";

	static List<RPLawBoard> All => Game.ActiveScene.GetAll<RPLawBoard>().Where( x => !x._gone ).ToList();
	bool _gone;

	/// <summary>Places a board in front of the player, facing them. Host only.</summary>
	public static RPLawBoard Place( PlayerData ply )
	{
		Assert.True( Networking.IsHost );
		if ( WhiteRP.Body( ply ) is not { } body ) return null;
		if ( All.Count >= WhiteRP.Config.MaxLawBoards ) { RPActions.Refuse( ply, RPLanguage.Get( "board_max", WhiteRP.Config.MaxLawBoards ) ); return null; }

		var forward = body.EyeTransform.Rotation.Angles().WithPitch( 0 ).Forward;
		var from = body.EyeTransform.Position;
		var wall = Game.SceneTrace.Ray( from, from + forward * 110 ).IgnoreGameObjectHierarchy( body.GameObject ).Run();
		var top = wall.EndPosition - forward * 18;
		var ground = Game.SceneTrace.Ray( top, top + Vector3.Down * 220 ).IgnoreGameObjectHierarchy( body.GameObject ).Run();
		if ( !ground.Hit || ground.StartedSolid || top.Distance( from ) < 40 ) { RPActions.Refuse( ply, RPLanguage.Get( "board_space" ) ); return null; }

		RPActions.Notify( ply, RPLanguage.Get( "board_placed" ), "gavel" );
		return Create( ground.EndPosition, Rotation.LookAt( -forward ) );
	}

	internal static RPLawBoard Create( Vector3 position, Rotation rotation )
	{
		var go = new GameObject( false, "WhiteRP - Laws" ) { WorldPosition = position, WorldRotation = rotation };
		var model = Model.Load( BoardModel );
		go.AddComponent<ModelRenderer>().Model = model;
		var collider = go.AddComponent<ModelCollider>();
		collider.Model = model;
		collider.Static = true;
		var board = go.AddComponent<RPLawBoard>();

		var face = new GameObject( go, true, "Text" ) { LocalPosition = new Vector3( 0.95f, 0, 50 ) };
		var panel = face.AddComponent<Sandbox.WorldPanel>();
		panel.PanelSize = new Vector2( 980, 1020 );
		panel.Lighting = true;
		face.AddComponent<WhiteRPUI.RPLawBoardText>();

		go.Enabled = true;
		go.NetworkSpawn( null );
		return board;
	}

	public static void RemoveAll()
	{
		foreach ( var board in All )
		{
			board._gone = true;
			board.GameObject.Destroy();
		}
	}
}
