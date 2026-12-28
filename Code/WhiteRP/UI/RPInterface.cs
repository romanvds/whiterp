using Sandbox.UI;

namespace WhiteRPUI;

/// <summary>
/// What is open on the screen, and small helpers shared by the menus.
/// </summary>
public static class RPInterface
{
	/// <summary>A question with a text to type, or a list of choices.</summary>
	public class Prompt
	{
		public string Title { get; init; }
		public string Placeholder { get; init; } = "";
		public Action<string> Done { get; init; }
		/// <summary>Text shown and value returned. Null = free text.</summary>
		public List<(string Label, string Value)> Choices { get; init; }
		/// <summary>A large field, to write several lines.</summary>
		public bool Long { get; init; }
	}

	public static bool MenuOpen { get; private set; }
	public static string Tab { get; set; } = "jobs";
	public static bool ScoreboardOpen { get; internal set; }
	public static bool ActionsOpen { get; private set; }
	public static bool MapOpen { get; private set; }
	public static Prompt Question { get; private set; }
	/// <summary>The player or the door aimed at when the action menu was opened.</summary>
	public static GameObject ActionTarget { get; private set; }

	/// <summary>The open letter.</summary>
	public static RPLetter Letter { get; private set; }

	public static RPSettings Config => WhiteRP.Config;
	public static PlayerData Me => PlayerData.For( Connection.Local );
	public static string L( string key, params object[] args ) => RPLanguage.Get( key, args );
	/// <summary>s&amp;box keeps F1 to F12 for itself: the keys are in ProjectSettings/Input.config</summary>
	public static string Key( string action ) => Input.GetButtonOrigin( action == "RpMap" ? MapAction : action )?.ToUpperInvariant() ?? "?";
	/// <summary>s&amp;box counts the place of a key, not its letter. On an AZERTY keyboard, the key marked M is elsewhere.</summary>
	public static string MapAction => Input.GetButtonOrigin( "RpMap" ) == "," && string.Equals( Input.GetButtonOrigin( "RpMapAzerty" ), "M", StringComparison.OrdinalIgnoreCase ) ? "RpMapAzerty" : "RpMap";

	public static void OpenMenu( string tab = null )
	{
		if ( tab is not null ) Tab = tab;
		CloseAll();
		MenuOpen = true;
	}

	public static void OpenActions( GameObject target )
	{
		CloseAll();
		ActionTarget = target;
		ActionsOpen = true;
	}

	public static void ToggleMap()
	{
		var open = !MapOpen && Config.BigMap;
		CloseAll();
		MapOpen = open;
	}

	public static void CloseAll()
	{
		MenuOpen = ActionsOpen = ScoreboardOpen = MapOpen = false;
		ActionTarget = null;
		Question = null;
		Letter = null;
	}

	public static void Read( RPLetter letter )
	{
		CloseAll();
		Letter = letter;
	}

	/// <summary>The list of the bag: a click takes the object out.</summary>
	public static void OpenBag()
	{
		if ( Me is not { } me ) return;
		if ( me.RPBag.Count == 0 ) { Run( "/takeout" ); return; } // the host answers that it is empty
		CloseAll();
		Choose( L( "My bag ({0}/{1})", me.RPBag.Count, Config.BagSize ), me.RPBag.Select( ( x, i ) => (x, $"{i + 1}") ), x => Run( $"/takeout {x}" ) );
	}

	public static void Run( string command ) => RPCommands.Request( command );

	public static void Ask( string title, string placeholder, Action<string> done, bool longText = false ) => Question = new() { Title = L( title ), Placeholder = L( placeholder ), Done = done, Long = longText };
	public static void Choose( string title, IEnumerable<(string, string)> choices, Action<string> done ) => Question = new() { Title = L( title ), Choices = choices.ToList(), Done = done };
	public static void CloseQuestion() => Question = null;

	/// <summary>A screen that takes the keyboard: the game must not react to the keys of the menus.</summary>
	public static bool Typing => InputFocus.Current is TextEntry;

	static readonly Dictionary<string, (string Name, Texture Icon, string Model)> _weapons = new();

	/// <summary>Name, icon and model of a weapon, read from its prefab.</summary>
	public static (string Name, Texture Icon, string Model) Weapon( string path )
	{
		if ( WhiteRP.GetTool( path ) is { } tool ) return (tool.Label, Texture.Load( tool.Icon ), tool.Model);
		if ( _weapons.TryGetValue( path, out var known ) ) return known;
		var prefab = GameObject.GetPrefab( path );
		var weapon = prefab?.GetComponent<BaseCombatWeapon>( true );
		var renderer = prefab?.GetComponentsInChildren<ModelRenderer>( true ).FirstOrDefault( x => x.Model is not null );
		return _weapons[path] = (weapon?.DisplayName ?? path.Split( '/' ).Last().Replace( ".prefab", "" ), weapon?.DisplayIcon, renderer?.Model?.ResourcePath);
	}

	public static string ModelOf( RPBuyable item ) => item.Model ?? (item is RPShipment shipment ? Weapon( shipment.Weapon ).Model : null) ?? (item is RPAmmo ? "weapons/ammo/ammobox_pistol/ammobox_pistol.vmdl" : null);

	/// <summary>What the local player can ask of another one, depending on their job and rank.</summary>
	public static List<(string Icon, string Label, Action Run, bool Admin)> PlayerActions( PlayerData target, bool near )
	{
		var list = new List<(string, string, Action, bool)>();
		var me = Me;
		if ( !me.IsValid() || !target.IsValid() ) return list;
		var id = $"id:{target.RPSteamId}";
		var self = target == me;
		void Add( string icon, string label, Action run, bool admin = false ) => list.Add( (icon, label, run, admin) );

		if ( !self )
		{
			Add( "chat", "Private message", () => Ask( L( "Message to {0}", target.RPName ), "Your message", x => Run( $"/pm {id} {x}" ) ) );
			if ( near ) Add( "payments", "Give money", () => Ask( L( "Give to {0}", target.RPName ), "Amount", x => Run( $"/give {id} {x}" ) ) );
			if ( Config.MaxCheques > 0 ) Add( "request_quote", "Write a cheque", () => Ask( L( "Cheque for {0}", target.RPName ), "Amount", x => Run( $"/cheque {id} {x}" ) ) );
			if ( near && target.RPJob.Hitman ) Add( "my_location", L( "Order a contract ({0})", WhiteRP.FormatMoney( RPHits.PriceOf( target ) ) ), () => Choose( "Who is the target?", PlayerData.All.Where( x => x != me && x != target ).Select( x => (x.RPName, $"id:{x.RPSteamId}") ), x => Run( $"/hit {id} {x}" ) ) );
			if ( near && me.RPJob.Medic ) Add( "healing", "Heal", () => Run( $"/heal {id}" ) );
			if ( target.RPJob.CanDemote && target.RPJob != WhiteRP.DefaultJob ) Add( "person_remove", "Ask to demote", () => Ask( L( "Demote {0}", target.RPName ), "Reason", x => Run( $"/demote {id} {x}" ) ) );
		}

		if ( me.RPIsCop && !self )
		{
			if ( near && !target.RPArrested ) Add( "gavel", "Arrest", () => Run( $"/arrest {id}" ) );
			if ( near && target.RPArrested ) Add( "lock_open", "Release", () => Run( $"/unarrest {id}" ) );
			if ( target.RPWanted ) Add( "search_off", "Cancel the search", () => Run( $"/unwanted {id}" ) );
			else if ( !target.RPArrested ) Add( "person_search", "Wanted notice", () => Ask( L( "Search for {0}", target.RPName ), "Reason", x => Run( $"/wanted {id} {x}" ) ) );
			Add( "home_work", "Ask for a warrant", () => Ask( L( "Warrant against {0}", target.RPName ), "Reason", x => Run( $"/warrant {id} {x}" ) ) );
			if ( near ) Add( "badge", target.RPLicense ? "Take the licence" : "Give the licence", () => Run( $"/{(target.RPLicense ? "revokelicense" : "givelicense")} {id}" ) );
		}

		if ( !RPAdmin.CanTarget( me, target ) ) return list;
		void Admin( string permission, string icon, string label, Action run ) { if ( RPAdmin.Can( me, permission ) ) Add( icon, label, run, true ); }

		if ( !self )
		{
			Admin( "goto", "directions_run", "Go to player", () => Run( $"/goto {id}" ) );
			Admin( "bring", "move_down", "Bring here", () => Run( $"/bring {id}" ) );
			Admin( "bring", "undo", "Send back", () => Run( $"/return {id}" ) );
			Admin( "freeze", "ac_unit", target.RPFrozen ? "Unfreeze" : "Freeze", () => Run( $"/freeze {id}" ) );
		}
		Admin( "heal", "favorite", "Restore health", () => Run( $"/sethealth {id}" ) );
		Admin( "god", "shield", target.IsGodMode ? "Remove god mode" : "God mode", () => Run( $"/god {id}" ) );
		Admin( "slay", "skull", "Kill", () => Run( $"/slay {id}" ) );
		Admin( "setjob", "work", "Change job", () => Choose( L( "Job of {0}", target.RPName ), WhiteRP.Jobs.Select( x => (x.Label, x.Command) ), x => Run( $"/setjob {id} {x}" ) ) );
		Admin( "setmoney", "account_balance_wallet", "Set money", () => Ask( L( "Money of {0}", target.RPName ), "Amount", x => Run( $"/setmoney {id} {x}" ) ) );
		Admin( "setname", "edit", "Rename", () => Ask( L( "Name of {0}", target.RPName ), "New name", x => Run( $"/setname {id} {x}" ) ) );
		if ( target.RPArrested ) Admin( "arrest", "lock_open", "Take out of jail", () => Run( $"/unjail {id}" ) );
		else Admin( "arrest", "lock", "Put in jail", () => Ask( L( "Jail for {0}", target.RPName ), "Seconds", x => Run( $"/jail {id} {x}" ) ) );
		if ( self ) return list;
		Admin( "setrank", "shield_person", "Change rank", () => Choose( L( "Rank of {0}", target.RPName ), WhiteRP.Ranks.Select( x => (L( x.Title ), x.Name) ), x => Run( $"/setrank {id} {x}" ) ) );
		Admin( "kick", "logout", "Kick", () => Ask( L( "Kick {0}", target.RPName ), "Reason", x => Run( $"/kick {id} {x}" ) ) );
		Admin( "ban", "block", "Ban", () => Ask( L( "Ban {0}", target.RPName ), "Reason", x => Run( $"/ban {id} {x}" ) ) );
		return list;
	}
}

/// <summary>
/// The player in 3D with the outfit of a job. Turned with the mouse.
/// </summary>
public sealed class RPOutfitPreview : ScenePanel
{
	[Parameter] public string Job { get; set; }

	SkinnedModelRenderer _body;
	string _shown;
	float _yaw = 20;

	public override void Tick()
	{
		base.Tick();
		if ( !_body.IsValid() ) Build();
		if ( HasActive ) _yaw += Mouse.Delta.x * 0.5f;
		_body.WorldRotation = Rotation.FromYaw( _yaw );

		var key = $"{Job}/{WhiteRP.Revision}";
		if ( _shown == key || WhiteRP.GetJob( Job ) is not { } job ) return;
		_shown = key;
		_ = Dresser.GetOrCreate( _body ).ApplyAsync( RPActions.Outfit( ClothingContainer.CreateFromLocalUser(), job ) );
	}

	void Build()
	{
		using var scope = RenderScene.Push();
		var camera = new GameObject( true, "Camera" ).AddComponent<CameraComponent>();
		camera.BackgroundColor = Color.Transparent;
		camera.FieldOfView = 24;
		camera.WorldPosition = new Vector3( 205, 0, 44 );
		camera.WorldRotation = Rotation.LookAt( new Vector3( -1, 0, -0.03f ) );

		new GameObject( true, "Ambiance" ).AddComponent<AmbientLight>().Color = new Color( 0.42f, 0.45f, 0.5f );
		Light( new Vector3( -1, 0.5f, -0.6f ), new Color( 1f, 0.95f, 0.88f ) * 2.4f );
		Light( new Vector3( 0.7f, -1, -0.2f ), new Color( 0.6f, 0.72f, 0.9f ) * 1.6f );

		_body = new GameObject( true, "Corps" ).AddComponent<SkinnedModelRenderer>();
		_body.Model = Model.Load( "models/citizen_human/human.vmdl" );
		_body.BodyGroups = 2363393; // same as the player's body
	}

	static void Light( Vector3 direction, Color color )
	{
		var light = new GameObject( true, "Light" ).AddComponent<DirectionalLight>();
		light.WorldRotation = Rotation.LookAt( direction );
		light.LightColor = color;
		light.Shadows = false;
	}
}
