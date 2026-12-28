/// <summary>
/// Everything your whiterpmodification files can use.
/// </summary>
public static class WhiteRP
{
	public const string Version = "0.9.0";

	/// <summary>The settings of the server.</summary>
	public static RPSettings Config { get; private set; } = new();

	static readonly List<RPDefinition> _all = new();
	static readonly HashSet<string> _disabledCommands = new( StringComparer.OrdinalIgnoreCase );
	static readonly HashSet<string> _disabledTabs = new( StringComparer.OrdinalIgnoreCase );
	static readonly List<Hook> _hooks = new();
	static string _file;
	static int _batch;

	/// <summary>Changes at each reload, so that the interface redraws itself.</summary>
	public static int Revision { get; private set; }

	record Hook( string File, string Event, string Id, Action<RPEvent> Callback );

	// ------------------------------------------------------------------ Reading

	static IEnumerable<T> Get<T>() where T : RPDefinition => _all.OfType<T>().OrderBy( x => x.SortOrder );

	public static IEnumerable<RPJob> Jobs => Get<RPJob>();
	public static IEnumerable<RPShipment> Shipments => Get<RPShipment>();
	public static IEnumerable<RPEntity> Entities => Get<RPEntity>();
	public static IEnumerable<RPAmmo> Ammo => Get<RPAmmo>();
	public static IEnumerable<RPFood> Food => Get<RPFood>();
	public static IEnumerable<RPCategory> Categories => Get<RPCategory>();
	public static IEnumerable<RPAgenda> Agendas => Get<RPAgenda>();
	public static IEnumerable<RPRank> Ranks => Get<RPRank>();
	public static IEnumerable<RPTool> Tools => Get<RPTool>();
	public static IEnumerable<RPMap> Maps => Get<RPMap>();
	public static IEnumerable<RPTab> Tabs => Get<RPTab>().Where( x => IsTabEnabled( x.Name ) );
	public static IEnumerable<RPCommand> Commands => Get<RPCommand>().Where( x => !_disabledCommands.Contains( x.Name ) );
	public static IEnumerable<DoorGroup> DoorGroups => Get<DoorGroup>();
	public static IEnumerable<GroupChat> GroupChats => Get<GroupChat>();
	public static IEnumerable<DemoteGroup> DemoteGroups => Get<DemoteGroup>();

	public sealed class DoorGroup : RPGroup;
	public sealed class GroupChat : RPGroup;
	public sealed class DemoteGroup : RPGroup;

	static readonly RPJob _fallback = new() { Name = "Citizen", Command = "citizen" };

	/// <summary>The job by its command or its name. Null if it does not exist.</summary>
	public static RPJob GetJob( string command ) => string.IsNullOrEmpty( command ) ? null
		: _all.OfType<RPJob>().FirstOrDefault( x => Same( x.Command, command ) ) ?? _all.OfType<RPJob>().FirstOrDefault( x => Same( x.Name, command ) );

	/// <summary>The hand tool by its command. Null if it does not exist.</summary>
	public static RPTool GetTool( string command )
	{
		if ( string.IsNullOrEmpty( command ) ) return null;
		if ( _all.OfType<RPTool>().FirstOrDefault( x => Same( x.Command, command ) ) is { } tool ) return tool;
		return Same( command, "pocket" ) ? GetTool( "bag" ) : null; // its older name
	}

	public static RPJob DefaultJob => GetJob( Config.DefaultJob ) ?? Jobs.FirstOrDefault() ?? _fallback;

	public static bool IsTabEnabled( string name ) => !_disabledTabs.Contains( name );

	internal static bool Same( string a, string b ) => string.Equals( a, b, StringComparison.OrdinalIgnoreCase );

	// ------------------------------------------------------------------ Creating

	static void Add( RPDefinition definition, string name )
	{
		if ( definition is null ) throw new ArgumentNullException( nameof( definition ), $"'{name}' has no content" );
		if ( string.IsNullOrWhiteSpace( name ) ) throw new ArgumentException( "A name is missing" );
		definition.Name = name;
		definition.File = _file;
		_all.Add( definition );
	}

	/// <summary>The same name or the same command replaces the old one: handy to change something added by another file.</summary>
	static void Replace<T>( Func<T, bool> same ) where T : RPDefinition => _all.RemoveAll( x => x is T t && same( t ) );

	public static RPJob CreateJob( string name, RPJob job )
	{
		if ( job is not null )
		{
			job.Command = (string.IsNullOrWhiteSpace( job.Command ) ? name : job.Command).Trim().ToLowerInvariant().Replace( ' ', '_' );
			Replace<RPJob>( x => x.Command == job.Command );
		}
		Add( job, name );
		return job;
	}

	public static void CreateShipment( string name, RPShipment shipment ) { Replace<RPShipment>( x => Same( x.Name, name ) ); Add( shipment, name ); }

	public static void CreateEntity( string name, RPEntity entity )
	{
		if ( entity is not null )
		{
			entity.Command = (string.IsNullOrWhiteSpace( entity.Command ) ? name : entity.Command).Trim().ToLowerInvariant().Replace( ' ', '_' );
			Replace<RPEntity>( x => x.Command == entity.Command );
		}
		Add( entity, name );
	}

	/// <summary>An object held in hand. Its command goes in the Weapons of a job, or in DefaultWeapons.</summary>
	public static RPTool CreateTool( string name, RPTool tool )
	{
		if ( tool is not null )
		{
			// The pocket of the servers made before 0.9.0 is now a bag
			if ( Same( tool.Model, "models/whiterp/pocket.vmdl" ) )
			{
				(tool.Model, tool.Icon, tool.Carried, tool.HandAngles) = ("models/whiterp/bag.vmdl", "ui/weapons/whiterp/bag.png", true, default);
				if ( Same( name, "Pocket" ) ) (name, tool.Help) = ("Bag", "Left click: put away. Right click: take out the last one. R: open the bag.");
			}
			tool.Command = (string.IsNullOrWhiteSpace( tool.Command ) ? name : tool.Command).Trim().ToLowerInvariant().Replace( ' ', '_' );
			Replace<RPTool>( x => x.Command == tool.Command );
		}
		Add( tool, name );
		return tool;
	}

	public static void CreateAmmo( string name, RPAmmo ammo ) { Replace<RPAmmo>( x => Same( x.Name, name ) ); Add( ammo, name ); }
	public static void CreateFood( string name, RPFood food ) { Replace<RPFood>( x => Same( x.Name, name ) ); Add( food, name ); }
	public static void CreateCategory( string name, RPCategory category ) { Replace<RPCategory>( x => Same( x.Name, name ) && x.Categorises == category?.Categorises ); Add( category, name ); }
	public static void CreateAgenda( string name, RPAgenda agenda ) { Replace<RPAgenda>( x => Same( x.Name, name ) ); Add( agenda, name ); }
	public static void CreateRank( string name, RPRank rank ) { Replace<RPRank>( x => Same( x.Name, name ) ); Add( rank, name ); }

	/// <summary>What WhiteRP changes on a map: doors, jail, hidden objects. The name is the ident of the map.</summary>
	public static void CreateMap( string ident, RPMap map ) { Replace<RPMap>( x => Same( x.Name, ident ) ); Add( map, ident ); }

	/// <summary>Doors that a whole group of jobs can lock and unlock.</summary>
	public static void CreateDoorGroup( string name, params string[] jobs ) { Replace<DoorGroup>( x => Same( x.Name, name ) ); Add( new DoorGroup { Jobs = jobs.ToList() }, name ); }
	/// <summary>The jobs that talk together with /g</summary>
	public static void CreateGroupChat( string name, params string[] jobs ) { Replace<GroupChat>( x => Same( x.Name, name ) ); Add( new GroupChat { Jobs = jobs.ToList() }, name ); }
	/// <summary>Being demoted from one of these jobs also bans the others.</summary>
	public static void CreateDemoteGroup( string name, params string[] jobs ) { Replace<DemoteGroup>( x => Same( x.Name, name ) ); Add( new DemoteGroup { Jobs = jobs.ToList() }, name ); }

	/// <summary>
	/// Adds a chat command: WhiteRP.AddChatCommand( "roll", "Roll a die", ( ply, args ) => { ... } );
	/// </summary>
	public static void AddChatCommand( string name, string help, Action<PlayerData, string> action, string usage = "", string category = "Server", string permission = null )
	{
		Replace<RPCommand>( x => Same( x.Name, name ) );
		Add( new RPCommand { Help = help, Action = action, Usage = usage, Category = category, Permission = permission }, name );
	}

	/// <summary>Adds a tab to the main menu.</summary>
	public static void AddF4Tab( string name, string icon, Action<Sandbox.UI.Panel> build, int sortOrder = 100 )
	{
		Replace<RPTab>( x => Same( x.Name, name ) );
		Add( new RPTab { Icon = icon, Build = build, SortOrder = sortOrder }, name );
	}

	public static void DisableCommand( params string[] names ) { foreach ( var name in names ) _disabledCommands.Add( name ); }
	/// <summary>jobs, entities, weapons, shipments, ammo, food, city, players or help</summary>
	public static void DisableF4Tab( params string[] names ) { foreach ( var name in names ) _disabledTabs.Add( name ); }
	/// <summary>Changes a single text, whatever the language.</summary>
	public static void AddPhrase( string key, string text ) => RPLanguage.Set( key, text );
	/// <summary>A whole language. A missing text stays in English.</summary>
	public static void AddLanguage( string name, Dictionary<string, string> texts ) => RPLanguage.SetLanguage( texts );
	/// <summary>A text in the language of the server: WhiteRP.L( "{0} rolls a die", ply.RPName )</summary>
	public static string L( string text, params object[] args ) => RPLanguage.Get( text, args );
	/// <summary>Gives a rank to a SteamID. To use in admins.server.csx</summary>
	public static void SetRank( string steamId, string rank ) => RPAdmin.SetFromFile( steamId, rank );

	// ------------------------------------------------------------------ Events

	/// <summary>
	/// Reacts to what happens: WhiteRP.HookAdd( "PlayerSalary", "bonus", e => { e.Amount *= 2; } );
	/// </summary>
	public static void HookAdd( string eventName, string id, Action<RPEvent> callback )
	{
		HookRemove( eventName, id );
		_hooks.Add( new( _file, eventName, id, callback ) );
	}

	public static void HookRemove( string eventName, string id ) => _hooks.RemoveAll( x => x.Event == eventName && x.Id == id );

	/// <summary>Runs an event. Returns false if a module cancelled it.</summary>
	public static bool HookRun( RPEvent e )
	{
		foreach ( var hook in _hooks.Where( x => x.Event == e.Name ).ToArray() )
		{
			try { hook.Callback( e ); }
			catch ( Exception ex ) { Log.Error( ex, $"[WhiteRP] Error in the hook {hook.Event}/{hook.Id} ({hook.File})" ); }
		}
		return !e.Cancel;
	}

	// ------------------------------------------------------------------ Useful actions for modules (host)

	public static bool AddMoney( PlayerData ply, long amount ) => amount >= 0 ? RPActions.Give( ply, amount ) : RPActions.Take( ply, -amount );
	public static bool CanAfford( PlayerData ply, long amount ) => ply.IsValid() && ply.RPMoney >= amount;
	public static void Notify( PlayerData ply, string text, string icon = "info" ) => RPActions.Notify( ply, text, icon );
	public static void NotifyAll( string text, string icon = "campaign" ) { foreach ( var ply in PlayerData.All.ToArray() ) RPActions.Notify( ply, text, icon ); }
	public static void Chat( string text ) => RPChat.SendAll( text );
	public static bool ChangeJob( PlayerData ply, string job, bool force = false ) => RPActions.ChangeJob( ply, GetJob( job ), force, out _ );
	public static void StartVote( string question, Action<bool> result, float seconds = 0 ) => RPVotes.Start( question, PlayerData.All, result, seconds );
	/// <summary>The body of the player in the world. Null if dead.</summary>
	public static Player Body( PlayerData ply ) => ply.IsValid() && ply.Network.Owner is { } owner ? Player.FindForConnection( owner ) : null;

	// ------------------------------------------------------------------ For the objects held in hand (host)

	/// <summary>Locks or unlocks a door. Without the key, the player knocks on the door.</summary>
	public static void LockDoor( PlayerData ply, RPToolUse use, bool locked ) { if ( use.Door.IsValid() ) RPWorld.Current?.SetLock( ply, use.Door, locked ); }
	/// <summary>Lockpicks the door aimed at (LockpickTime seconds).</summary>
	public static void PickLock( PlayerData ply, RPToolUse use ) { if ( use.Door.IsValid() ) RPWorld.Current?.Force( ply, use.Door, false, true ); }
	/// <summary>Rams the door aimed at: police, with a warrant or a wanted owner.</summary>
	public static void RamDoor( PlayerData ply, RPToolUse use ) { if ( use.Door.IsValid() ) RPWorld.Current?.Force( ply, use.Door, true, true ); }
	/// <summary>Cracks the keypad aimed at (KeypadCrackTime seconds), or the control panel of a vault.</summary>
	public static bool CrackKeypad( PlayerData ply, RPToolUse use )
	{
		if ( use.Object?.GetComponentInParent<RPKeypad>() is { } keypad ) return keypad.Crack( ply );
		if ( use.Object?.GetComponentInParent<RPMachinePart>()?.Machine is RPVaultMachine vault ) return vault.Crack( ply );
		return false;
	}
	public static bool Arrest( PlayerData cop, PlayerData target ) => RPActions.TryArrest( cop, target );
	public static void Release( PlayerData cop, PlayerData target ) { if ( target.IsValid() && cop.RPIsCop ) RPActions.Release( target ); }
	/// <summary>Dazzles and slows down a player.</summary>
	public static void Stun( PlayerData target, float seconds = 5 ) { if ( target.IsValid() ) RPActions.Stun( target, seconds ); }
	public static void Damage( PlayerData target, float amount, PlayerData from = null ) { if ( Body( target ) is { } body ) body.OnDamage( new DamageInfo( amount, Body( from )?.GameObject, null ) ); }
	public static bool Heal( PlayerData medic, PlayerData target ) => target.IsValid() && RPActions.Heal( medic, target );
	public static void SearchPlayer( PlayerData cop, PlayerData target ) { if ( target.IsValid() ) RPActions.Search( cop, target ); }
	public static void TakeWeapons( PlayerData cop, PlayerData target ) { if ( target.IsValid() ) RPActions.Confiscate( cop, target ); }
	public static void GiveWeaponsBack( PlayerData cop, PlayerData target ) { if ( target.IsValid() ) RPActions.GiveBack( cop, target ); }

	/// <summary>Puts what the player aims at in their bag.</summary>
	public static bool StoreInBag( PlayerData ply, RPToolUse use ) => RPBag.Store( ply, use.Object );
	/// <summary>Takes out the last object stored.</summary>
	public static bool TakeFromBag( PlayerData ply ) => RPBag.TakeOut( ply );
	/// <summary>Shows the player what is in their bag.</summary>
	public static void OpenBag( PlayerData ply ) => RPBag.Open( ply );
	// The older names, for the servers made before 0.9.0
	public static bool StoreInPocket( PlayerData ply, RPToolUse use ) => StoreInBag( ply, use );
	public static bool TakeFromPocket( PlayerData ply ) => TakeFromBag( ply );
	public static void OpenPocket( PlayerData ply ) => OpenBag( ply );
	/// <summary>
	/// Faster and tougher, then tired. Taking more before the end hurts.
	/// WhiteRP.TakeDrug( ply, 60, 1.2f, 0.25f, 20 ): 60 seconds, 20 % faster, 25 % less damage, 20 seconds of tiredness.
	/// </summary>
	public static bool TakeDrug( PlayerData ply, float seconds, float speed = 1.2f, float guard = 0.25f, float tired = 20 ) => RPDrugs.Take( ply, seconds, speed, guard, tired );

	/// <summary>Puts a hand tool in the inventory of a player.</summary>
	public static bool GiveTool( PlayerData ply, string command ) => GetTool( command ) is { } tool && Body( ply ) is { } body && RPToolWeapon.Give( body, tool ).IsValid();
	/// <summary>Switches the player to another of their items.</summary>
	public static void SwitchTool( PlayerData ply, string command )
	{
		if ( Body( ply )?.GetComponent<PlayerInventory>() is not { } inventory ) return;
		if ( inventory.Weapons.OfType<RPToolWeapon>().FirstOrDefault( x => Same( x.Tool, command ) ) is { } tool ) inventory.SwitchWeapon( tool );
	}

	/// <summary>
	/// An action that takes time, with a bar on the screen. Moving or changing item cancels it.
	/// WhiteRP.StartWork( ply, "Digging", 5, () => WhiteRP.AddMoney( ply, 50 ) );
	/// </summary>
	public static bool StartWork( PlayerData ply, string label, float seconds, Action done, Func<bool> still = null, string sound = null ) => RPWork.Start( ply, L( label ), seconds, done, still, sound );

	/// <summary>A sound everybody hears around a place.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly )]
	public static void PlaySound( string file, Vector3 position, float volume = 1, float pitch = 1 )
	{
		if ( Application.IsDedicatedServer || Application.IsHeadless ) return;
		if ( Sound.Play( new SoundEvent( file, volume ), position ) is { } sound && sound.IsValid() ) sound.Pitch = pitch;
	}

	/// <summary>Writes an amount with the currency of the server.</summary>
	public static string FormatMoney( long amount )
	{
		var number = amount.ToString( "N0", System.Globalization.CultureInfo.InvariantCulture ).Replace( ',', '\u00a0' ); // spaces that do not wrap to the next line
		return Config.CurrencyLeft ? $"{Config.Currency}{number}" : $"{number}\u00a0{Config.Currency}";
	}

	// ------------------------------------------------------------------ Loading

	/// <summary>
	/// Added by itself at the start of each file. All the files are run again together: the first one starts from zero.
	/// </summary>
	public static void BeginFile( string file, int revision )
	{
		Revision++;
		if ( revision != _batch )
		{
			_batch = revision;
			_file = null;
			_all.Clear();
			_hooks.Clear();
			_disabledCommands.Clear();
			_disabledTabs.Clear();
			Config = new();
			RPLanguage.Reset();
			RPAdmin.ClearFromFile();
			RPCommands.AddBase();
		}
		_file = file;
	}

	internal static void EndFiles()
	{
		_file = null;
		Revision++;
	}
}
