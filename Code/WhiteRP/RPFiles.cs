/// <summary>
/// Reads the whiterpmodification folder of the host. s&amp;box then sends the files to the players, except the .server.csx ones.
/// </summary>
public static class RPFiles
{
	public const string Root = "whiterpmodification";
	public const string Settings = "whiterp_config/settings.csx";
	public const string LanguageFolder = "whiterp_language/";

	static readonly Dictionary<string, string> _loaded = new();
	static RealTimeUntil _nextCheck;
	static string _pendingSignature;
	static string _signature;
	static int _revision;

	/// <summary>The problems of the last load, with the file and the line.</summary>
	public static List<string> Errors { get; private set; } = new();

	/// <summary>
	/// On first start, copies the base files. An existing folder is never changed.
	/// </summary>
	static void Install()
	{
		if ( FileSystem.Data.DirectoryExists( Root ) && FileSystem.Data.FindFile( Root, "*", true ).Any() ) return;

		foreach ( var file in FileSystem.Mounted.FindFile( Root, "*.txt", true ) )
		{
			var path = file.Replace( '\\', '/' );
			var target = $"{Root}/{path[..^4]}";
			FileSystem.Data.CreateDirectory( target[..target.LastIndexOf( '/' )] );
			FileSystem.Data.WriteAllText( target, FileSystem.Mounted.ReadAllText( $"{Root}/{path}" ) );
		}
		Log.Info( $"[WhiteRP] Folder {Root} created." );
	}

	static SortedDictionary<string, string> ReadAll()
	{
		var files = new SortedDictionary<string, string>( StringComparer.Ordinal );
		if ( !FileSystem.Data.DirectoryExists( Root ) ) return files;
		foreach ( var file in FileSystem.Data.FindFile( Root, "*.csx", true ) )
		{
			var path = file.Replace( '\\', '/' );
			files[path] = FileSystem.Data.ReadAllText( $"{Root}/{path}" ) ?? "";
		}
		return files;
	}

	static string Sign( SortedDictionary<string, string> files ) => string.Join( "|", files.Select( x => $"{x.Key}:{x.Value.Length}:{x.Value.FastHash64()}" ) );

	internal static void Start()
	{
		_loaded.Clear();
		Install();
		Load();
	}

	/// <summary>
	/// Reloads every file. A file with an error keeps its previous version.
	/// Everything goes in a single batch: loading one more file expires the functions (OnUse, HookAdd...) of the previous ones.
	/// </summary>
	public static bool Load()
	{
		Assert.True( Networking.IsHost );
		var all = ReadAll();
		_signature = _pendingSignature = Sign( all );
		_revision = Math.Max( _revision + 1, (int)(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 1_700_000_000) );

		var errors = new List<string>();
		var files = PickLanguage( all, errors );
		var broken = new HashSet<string>();
		Dictionary<string, string> sources = null;

		for ( var attempt = 0; attempt <= files.Count; attempt++ )
		{
			sources = new();
			foreach ( var (path, source) in files )
			{
				if ( !broken.Contains( path ) ) sources[path] = source;
				else if ( _loaded.TryGetValue( path, out var before ) && before != source ) sources[path] = before;
			}

			// On the same line as the start of the file, to keep the right line numbers
			var result = Game.Scripting.LoadFiles( sources.ToDictionary( x => $"{Root}/{x.Key}", x => $"WhiteRP.BeginFile( \"{x.Key}\", {_revision} ); {x.Value}" ) );
			var problems = result.Diagnostics.Select( x => x.ToString() ).ToList();
			var guilty = files.Keys.Where( x => !broken.Contains( x ) && problems.Any( p => p.Contains( x ) ) ).ToList();
			errors.AddRange( problems.Where( x => guilty.Any( x.Contains ) ) );
			if ( result.Success ) break;
			if ( guilty.Count == 0 )
			{
				errors.AddRange( problems.Count > 0 ? problems : ["The files were refused"] );
				break;
			}
			foreach ( var path in guilty ) broken.Add( path );
			_revision++;
		}

		_loaded.Clear();
		foreach ( var (path, source) in sources ) _loaded[path] = source;

		WhiteRP.EndFiles();
		Check( errors );
		Errors = errors.Distinct().ToList();

		foreach ( var error in Errors ) Log.Warning( $"[WhiteRP] {error}" );
		Log.Info( $"[WhiteRP] {sources.Count} files loaded, {WhiteRP.Jobs.Count()} jobs, language {WhiteRP.Config.Language}, {Errors.Count} errors." );
		RPSystem.Current?.OnFilesLoaded();
		return Errors.Count == 0;
	}

	/// <summary>
	/// Only keeps the language chosen in settings.csx. A file with a longer name, such as my_texts.csx, is always read.
	/// </summary>
	static SortedDictionary<string, string> PickLanguage( SortedDictionary<string, string> all, List<string> errors )
	{
		var language = "en";
		foreach ( var line in all.GetValueOrDefault( Settings, "" ).Split( '\n' ) )
		{
			var match = System.Text.RegularExpressions.Regex.Match( line, "^\\s*[^/]*\\.Language\\s*=\\s*\"([^\"]+)\"" );
			if ( match.Success ) language = match.Groups[1].Value.Trim().ToLowerInvariant();
		}

		var files = new SortedDictionary<string, string>( StringComparer.Ordinal );
		foreach ( var (path, source) in all )
		{
			var name = path.StartsWith( LanguageFolder ) ? path[LanguageFolder.Length..].Replace( ".csx", "" ) : null;
			if ( name is null || name.Length > 5 || WhiteRP.Same( name, language ) ) files[path] = source;
		}
		if ( language != "en" && !all.Keys.Any( x => WhiteRP.Same( x, $"{LanguageFolder}{language}.csx" ) ) ) errors.Add( $"{Settings}: there is no file {LanguageFolder}{language}.csx, English is used" );
		return files;
	}

	/// <summary>Finds the mistakes the language does not see: missing prefab or model, unknown job...</summary>
	static void Check( List<string> errors )
	{
		void Jobs( RPDefinition from, IEnumerable<string> jobs )
		{
			foreach ( var job in jobs ?? [] )
				if ( WhiteRP.GetJob( job ) is null ) errors.Add( $"{from.File}: '{from.Name}' uses the unknown job '{job}'" );
		}

		void Prefab( RPDefinition from, string path )
		{
			if ( GameObject.GetPrefab( path ) is null ) errors.Add( $"{from.File}: '{from.Name}' uses a weapon that does not exist: '{path}'" );
		}

		if ( !WhiteRP.Jobs.Any() ) errors.Add( "There are no jobs: a fallback job is used." );
		foreach ( var job in WhiteRP.Jobs )
		{
			Jobs( job, job.NeedToChangeFrom );
			foreach ( var weapon in job.Weapons ) if ( WhiteRP.GetTool( weapon ) is null ) Prefab( job, weapon );
			foreach ( var cloth in job.Clothes )
				if ( ResourceLibrary.Get<Clothing>( cloth ) is null ) errors.Add( $"{job.File}: '{job.Name}' wears clothing that does not exist: '{cloth}'" );
			foreach ( var ammo in job.Ammo.Keys )
				if ( ResourceLibrary.Get<BaseAmmoResource>( ammo ) is null ) errors.Add( $"{job.File}: '{job.Name}' uses ammo that does not exist: '{ammo}'" );
		}
		foreach ( var weapon in WhiteRP.Config.DefaultWeapons )
			if ( WhiteRP.GetTool( weapon ) is null && GameObject.GetPrefab( weapon ) is null ) errors.Add( $"{Settings}: DefaultWeapons uses a weapon or a tool that does not exist: '{weapon}'" );
		foreach ( var tool in WhiteRP.Tools )
			if ( string.IsNullOrEmpty( tool.Model ) || Model.Load( tool.Model ) is not { IsError: false } ) errors.Add( $"{tool.File}: '{tool.Name}' uses a model that does not exist: '{tool.Model}'" );
		foreach ( var item in WhiteRP.Shipments ) { Jobs( item, item.Allowed ); Prefab( item, item.Weapon ); }
		foreach ( var item in WhiteRP.Entities ) Jobs( item, item.Allowed );
		foreach ( var item in WhiteRP.Food ) Jobs( item, item.Allowed );
		foreach ( var item in WhiteRP.Ammo )
		{
			Jobs( item, item.Allowed );
			if ( ResourceLibrary.Get<BaseAmmoResource>( item.Type ) is null ) errors.Add( $"{item.File}: '{item.Name}' uses ammo that does not exist: '{item.Type}'" );
		}
		foreach ( var agenda in WhiteRP.Agendas ) { Jobs( agenda, agenda.Managers ); Jobs( agenda, agenda.Listeners ); }
		foreach ( var group in WhiteRP.DoorGroups.Cast<RPGroup>().Concat( WhiteRP.GroupChats ).Concat( WhiteRP.DemoteGroups ) ) Jobs( group, group.Jobs );
	}

	/// <summary>
	/// Reloads when a file has changed, once it stops changing.
	/// </summary>
	internal static void Watch()
	{
		if ( !WhiteRP.Config.AutoReload || _nextCheck > 0 ) return;
		_nextCheck = 2;

		string signature;
		try { signature = Sign( ReadAll() ); }
		catch ( Exception ) { return; } // the text editor is still writing

		if ( signature == _signature ) return;
		if ( signature != _pendingSignature ) { _pendingSignature = signature; return; }
		Load();
	}
}
