using Sandbox.UI;

/// <summary>
/// The rules of the game. Everything here is for the host: players go through RPCommands, which checks their rights.
/// </summary>
public static class RPActions
{
	public const long MaxMoney = 1_000_000_000_000;

	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	public static void Notify( PlayerData ply, string text, string icon = "info", Color? color = null )
	{
		if ( !ply.IsValid() || ply.Network.Owner is not { } owner ) return;
		Notices.SendNotice( owner, icon, color ?? (Color.Parse( WhiteRP.Config.AccentColor ) ?? Notices.DefaultColor), text );
	}

	public static void Refuse( PlayerData ply, string text ) => Notify( ply, text, "block", new Color( 0.85f, 0.33f, 0.28f ) );

	internal static void Report( string text )
	{
		if ( WhiteRP.Config.Logging ) Log.Info( $"[WhiteRP] {text}" );
	}

	// ------------------------------------------------------------------ Money

	public static bool Give( PlayerData ply, long amount )
	{
		Assert.True( Networking.IsHost, "Only the host can give money" );
		if ( !ply.IsValid() || amount <= 0 || amount > MaxMoney - ply.RPMoney ) return false;
		ply.RPMoney += amount;
		ply.RPDirty = true;
		return true;
	}

	/// <summary>Takes the money only if the player has enough.</summary>
	public static bool Take( PlayerData ply, long amount )
	{
		Assert.True( Networking.IsHost, "Only the host can take money" );
		if ( !ply.IsValid() || amount < 0 || ply.RPMoney < amount ) return false;
		ply.RPMoney -= amount;
		ply.RPDirty = true;
		return true;
	}

	public static bool Transfer( PlayerData from, PlayerData to, long amount )
	{
		if ( from == to || amount <= 0 || !to.IsValid() || amount > MaxMoney - to.RPMoney ) return false;
		return Take( from, amount ) && Give( to, amount );
	}

	/// <summary>Holds money for a cheque or a contract. It still counts in the player's save.</summary>
	internal static bool Hold( PlayerData ply, long amount )
	{
		if ( amount <= 0 || !Take( ply, amount ) ) return false;
		ply.RPHeld += amount;
		return true;
	}

	/// <summary>Gives the held money back, or leaves it to whoever was just paid.</summary>
	internal static void Unhold( PlayerData ply, long amount, bool giveBack )
	{
		if ( !ply.IsValid() ) return;
		ply.RPHeld = Math.Max( 0, ply.RPHeld - amount );
		ply.RPDirty = true;
		if ( giveBack ) Give( ply, amount );
	}

	internal static void Pay( PlayerData ply )
	{
		if ( ply.RPAfk ) return;
		if ( ply.RPArrested ) { Notify( ply, L( "salary_jail" ), "payments" ); return; }
		var e = new RPEvent { Name = "PlayerSalary", Player = ply, Job = ply.RPJob, Amount = ply.RPJob.Salary };
		if ( !WhiteRP.HookRun( e ) ) return;
		if ( Give( ply, e.Amount ) ) Notify( ply, L( "salary", WhiteRP.FormatMoney( e.Amount ) ), "payments" );
	}

	// ------------------------------------------------------------------ Jobs

	public static int CountJob( RPJob job, PlayerData except = null ) => PlayerData.All.Count( x => x != except && x.RPJob == job );

	/// <summary>Number of slots. 0 = unlimited.</summary>
	public static int Slots( RPJob job ) => job.Max <= 0 ? 0 : job.Max < 1 ? Math.Max( 1, (int)MathF.Ceiling( job.Max * PlayerData.All.Count() ) ) : (int)job.Max;

	/// <summary>
	/// Null if the player can take this job, otherwise the reason. Also works on the client, to grey out the menu.
	/// </summary>
	public static string WhyNotJob( PlayerData ply, RPJob job )
	{
		if ( ply.RPJob == job ) return L( "job_already" );
		if ( ply.RPArrested ) return L( "in_jail" );
		if ( WhiteRP.Config.AdminBypassJobs && ply.RPRank.Level >= 3 ) return null;
		if ( ply.RPRank.Level < job.Admin ) return L( "job_admin" );
		if ( Slots( job ) is > 0 and var slots && CountJob( job, ply ) >= slots ) return L( "job_full" );
		if ( job.NeedToChangeFrom.Count > 0 && !job.NeedToChangeFrom.Any( x => WhiteRP.GetJob( x ) == ply.RPJob ) )
			return L( "job_need", string.Join( ", ", job.NeedToChangeFrom.Select( x => WhiteRP.GetJob( x )?.Label ?? x ) ) );
		return CheckCustom( ply, job.Name, job.CustomCheck, job.CustomCheckFail );
	}

	internal static string CheckCustom( PlayerData ply, string name, Func<PlayerData, bool> check, string fail )
	{
		if ( check is null ) return null;
		try { return check( ply ) ? null : L( fail ?? "not_allowed" ); }
		catch ( Exception e )
		{
			Log.Error( e, $"[WhiteRP] Error in the CustomCheck of {name}" );
			return L( "not_allowed" );
		}
	}

	/// <param name="force">Ignores slots, votes and conditions.</param>
	public static bool ChangeJob( PlayerData ply, RPJob job, bool force, out string reason )
	{
		Assert.True( Networking.IsHost, "Only the host can change a job" );
		reason = null;
		if ( !ply.IsValid() ) return false;
		if ( job is null ) { reason = L( "job_unknown" ); return false; }
		if ( !force && (reason = WhyNotJob( ply, job )) is not null ) return false;

		var old = ply.RPJob;
		var e = new RPEvent { Name = "PlayerCanChangeJob", Player = ply, Job = job, OldJob = old };
		if ( !WhiteRP.HookRun( e ) && !force ) { reason = e.Reason ?? L( "not_allowed" ); return false; }

		ply.RPJobCommand = job.Command;
		ply.RPJobTitle = null;
		ply.RPLicense = job.HasLicense;
		ply.RPNextPay = WhiteRP.Config.PayDelay;
		ply.RPNextJob = WhiteRP.Config.ChangeJobTime;
		if ( old.Mayor && !job.Mayor ) RPWorld.Current?.OnMayorLeft();
		if ( !job.Hitman ) RPHits.Drop( ply );
		RPShop.RemoveForbidden( ply );

		if ( WhiteRP.Body( ply ) is { } body ) _ = Reequip( ply, body );
		WhiteRP.HookRun( new RPEvent { Name = "PlayerChangedJob", Player = ply, Job = job, OldJob = old } );
		Report( $"{ply.RPName} : {old.Name} -> {job.Name}" );
		return true;
	}

	/// <summary>A normal request from a player: delay, ban, vote.</summary>
	internal static void RequestJob( PlayerData ply, RPJob job )
	{
		if ( job is null ) { Refuse( ply, L( "job_unknown" ) ); return; }
		if ( WhyNotJob( ply, job ) is { } why ) { Refuse( ply, why ); return; }
		if ( ply.RPNextJob > 0 ) { Refuse( ply, L( "wait", MathF.Ceiling( ply.RPNextJob ) ) ); return; }
		if ( ply.RPJobBans.TryGetValue( job.Command, out var ban ) && ban > 0 ) { Refuse( ply, L( "job_banned", MathF.Ceiling( ban ) ) ); return; }

		if ( job.Vote && PlayerData.All.Count( x => x != ply ) > 0 )
		{
			if ( !RPVotes.StartFor( ply, L( "vote_job", ply.RPName, job.Label ), PlayerData.All.Where( x => x != ply ), won =>
			{
				if ( !ply.IsValid() ) return;
				if ( !won ) Refuse( ply, L( "vote_lost" ) );
				else Finish();
			} ) ) { Refuse( ply, L( "vote_running" ) ); return; }
			Notify( ply, L( "vote_started" ), "how_to_vote" );
			return;
		}

		Finish();

		void Finish()
		{
			if ( !ChangeJob( ply, job, false, out var reason ) ) { Refuse( ply, reason ); return; }
			WhiteRP.NotifyAll( L( "job_changed", ply.RPName, job.Label ), job.Icon );
		}
	}

	/// <summary>Sends back to the default job and bans the old one for a while.</summary>
	internal static void Demote( PlayerData ply )
	{
		var job = ply.RPJob;
		if ( job == WhiteRP.DefaultJob ) return;
		var commands = WhiteRP.DemoteGroups.Where( x => x.Jobs.Contains( job.Command ) ).SelectMany( x => x.Jobs ).Append( job.Command );
		ChangeJob( ply, WhiteRP.DefaultJob, true, out _ );
		foreach ( var command in commands ) ply.RPJobBans[command] = WhiteRP.Config.DemoteTime;
		WhiteRP.NotifyAll( L( "demoted", ply.RPName, job.Label ), "person_remove" );
	}

	/// <summary>Changes the RP name. A name already used by another connected player is refused.</summary>
	public static bool SetName( PlayerData ply, string name, out string reason )
	{
		name = string.Join( ' ', (name ?? "").Split( ' ', StringSplitOptions.RemoveEmptyEntries ) );
		reason = null;
		if ( name.Length is < 3 or > 30 || !name.All( x => char.IsLetterOrDigit( x ) || x is ' ' or '-' or '\'' or '.' ) ) { reason = L( "name_bad" ); return false; }
		if ( PlayerData.All.Any( x => x != ply && WhiteRP.Same( x.RPName, name ) ) ) { reason = L( "name_taken" ); return false; }

		var old = ply.RPName;
		ply.RPCustomName = name;
		ply.RPDirty = true;
		RPWorld.Current?.RefreshOwner( ply );
		WhiteRP.NotifyAll( L( "name_changed", old, name ), "badge" );
		return true;
	}

	// ------------------------------------------------------------------ Body, weapons and clothes

	public static List<string> Weapons( RPJob job ) => WhiteRP.Config.DefaultWeapons.Concat( job.Weapons ).Distinct( StringComparer.OrdinalIgnoreCase ).ToList();

	internal static void ApplyBody( Player body, RPJob job, bool heal )
	{
		body.MaxHealth = job.Health > 0 ? job.Health : WhiteRP.Config.StartingHealth;
		body.Health = heal ? body.MaxHealth : Math.Min( body.Health, body.MaxHealth );
		body.MaxArmour = Math.Max( 100, job.Armor );
		body.Armour = job.Armor;
	}

	internal static void GiveWeapons( PlayerData ply, Player body )
	{
		var inventory = body.GetComponent<PlayerInventory>();
		if ( !inventory.IsValid() || ply.RPArrested ) return;

		var before = inventory.Weapons.Select( x => x.GameObject.Id ).ToHashSet();
		foreach ( var weapon in Weapons( ply.RPJob ) )
		{
			if ( WhiteRP.GetTool( weapon ) is { } tool ) RPToolWeapon.Give( body, tool );
			else if ( weapon.EndsWith( ".prefab" ) ) inventory.Pickup( weapon, false );
		}
		foreach ( var weapon in inventory.Weapons )
			if ( !before.Contains( weapon.GameObject.Id ) ) ply.RPJobWeapons.Add( weapon.GameObject.Id );

		foreach ( var (path, amount) in ply.RPJob.Ammo )
			if ( ResourceLibrary.Get<BaseAmmoResource>( path ) is { } type ) inventory.GiveAmmo( type, amount );

		if ( !inventory.ActiveItem.IsValid() && inventory.GetBestWeapon() is { } best && best.IsValid() ) inventory.SwitchWeapon( best );
	}

	static async Task Reequip( PlayerData ply, Player body )
	{
		// No free healing by changing job
		ApplyBody( body, ply.RPJob, false );
		Dress( ply, body );

		var inventory = body.GetComponent<PlayerInventory>();
		if ( !inventory.IsValid() ) return;
		var old = inventory.Weapons.Where( x => ply.RPJobWeapons.Contains( x.GameObject.Id ) ).ToList();
		// Holster before destroying, otherwise the inventory keeps holding a weapon that no longer exists
		if ( old.Contains( inventory.ActiveWeapon ) ) inventory.ForceHolster();
		foreach ( var weapon in old ) weapon.DestroyGameObject();
		ply.RPJobWeapons.Clear();

		await GameTask.DelaySeconds( 0.1f );
		if ( !body.IsValid() || !ply.IsValid() ) return;
		GiveWeapons( ply, body );
	}

	internal static void Dress( PlayerData ply, Player body )
	{
		var dresser = body.GetComponentInChildren<Dresser>( true );
		if ( dresser.IsValid() && ply.Network.Owner is { } owner ) _ = DressAsync( dresser, body, Outfit( ClothingContainer.CreateFromConnection( owner ), ply.RPJob ) );
	}

	/// <summary>The player's Steam clothes may have to be downloaded.</summary>
	static async Task DressAsync( Dresser dresser, Player body, ClothingContainer outfit )
	{
		try { await dresser.ApplyAsync( outfit ); }
		catch ( OperationCanceledException ) { return; } // they changed clothes in the meantime
		if ( body.IsValid() ) body.GameObject.Network.Refresh();
	}

	/// <summary>Keeps the head and hair of the avatar, and puts the job outfit on top.</summary>
	public static ClothingContainer Outfit( ClothingContainer avatar, RPJob job )
	{
		foreach ( var path in job.Clothes )
			if ( ResourceLibrary.Get<Clothing>( path ) is { } clothing && !avatar.Has( clothing ) ) avatar.Add( clothing );
		avatar.Normalize();
		return avatar;
	}

	internal static void Teleport( PlayerData ply, Vector3 position )
	{
		if ( WhiteRP.Body( ply ) is not { } body || ply.Network.Owner is not { } owner ) return;
		using ( Rpc.FilterInclude( owner ) ) RpcTeleport( body.GameObject, position );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void RpcTeleport( GameObject body, Vector3 position )
	{
		if ( !body.IsValid() || body.IsProxy ) return;
		body.WorldPosition = position;
		body.Transform.ClearInterpolation();
		if ( body.GetComponent<Player>()?.Controller is { } controller && controller.Body.IsValid() ) controller.Body.Velocity = Vector3.Zero;
	}

	// ------------------------------------------------------------------ Police

	public static bool Arrest( PlayerData target, PlayerData cop, float seconds = 0 )
	{
		if ( !target.IsValid() || target.RPArrested ) return false;
		var e = new RPEvent { Name = "PlayerArrested", Player = target, Target = cop, Amount = (long)(seconds > 0 ? seconds : WhiteRP.Config.JailTime) };
		if ( !WhiteRP.HookRun( e ) ) return false;

		target.RPArrested = true;
		target.RPJailLeft = e.Amount;
		target.RPWantedReason = null;
		target.RPDirty = true;
		RPHits.Drop( target );

		if ( WhiteRP.Body( target )?.GetComponent<PlayerInventory>() is { } inventory )
		{
			inventory.ForceHolster();
			foreach ( var weapon in inventory.Weapons.ToList() ) weapon.DestroyGameObject();
		}
		target.RPJobWeapons.Clear();

		if ( RPWorld.Current?.JailPosition() is { } jail ) Teleport( target, jail );
		WhiteRP.NotifyAll( cop.IsValid() ? L( "arrested_by", target.RPName, cop.RPName ) : L( "arrested", target.RPName ), "gavel" );
		Report( $"{target.RPName} arrested by {(cop.IsValid() ? cop.RPName : "the server")}" );
		return true;
	}

	/// <summary>A police officer arrests someone: every rule of the server is checked.</summary>
	public static bool TryArrest( PlayerData cop, PlayerData target )
	{
		if ( !target.IsValid() || target == cop || target.RPArrested ) return false;
		if ( !cop.RPIsCop || (target.RPIsCop && !WhiteRP.Config.CopsCanArrestCops) ) { Refuse( cop, L( "not_allowed" ) ); return false; }
		if ( WhiteRP.Config.NeedWantedForArrest && !target.RPWanted ) { Refuse( cop, L( "need_wanted" ) ); return false; }
		if ( RPWorld.Current?.HasJail != true ) Refuse( cop, L( "no_jail" ) );
		return Arrest( target, cop );
	}

	/// <summary>The weapon in hand can be dropped. Hand tools cannot.</summary>
	public static bool CanDrop( Player body ) => body?.GetComponent<PlayerInventory>()?.ActiveWeapon is { CanBeDropped: true } held && held.IsValid() && held is not RPToolWeapon;

	/// <summary>Drops the weapon in hand, with the same rules as the G key.</summary>
	public static bool DropWeapon( PlayerData ply )
	{
		if ( WhiteRP.Body( ply ) is not { } body || !CanDrop( body ) ) { Refuse( ply, L( "You cannot drop this object." ) ); return false; }
		var inventory = body.GetComponent<PlayerInventory>();
		var held = inventory.ActiveWeapon;
		inventory.Drop( held );
		return !inventory.Weapons.Contains( held );
	}

	/// <summary>Heals someone, or oneself, with the delay and the amount from the settings.</summary>
	public static bool Heal( PlayerData medic, PlayerData target )
	{
		if ( WhiteRP.Body( target ) is not { } body ) return false;
		if ( medic.RPNextHeal > 0 ) { Refuse( medic, L( "wait", MathF.Ceiling( medic.RPNextHeal ) ) ); return false; }
		if ( body.Health >= body.MaxHealth ) { Refuse( medic, L( medic == target ? "You do not need healing." : "heal_full" ) ); return false; }
		medic.RPNextHeal = WhiteRP.Config.MedicDelay;
		body.Health = Math.Min( body.MaxHealth, body.Health + WhiteRP.Config.MedicHeal );
		Notify( medic, L( "healed", target.RPName ), "healing" );
		if ( target != medic ) Notify( target, L( "healed_by", medic.RPName ), "healing" );
		return true;
	}

	// ------------------------------------------------------------------ Batons and searches

	public static void Stun( PlayerData target, float seconds )
	{
		if ( WhiteRP.Body( target ) is not { } body || target.IsGodMode ) return;
		target.RPStunTime = seconds;
		target.RPStunLeft = seconds;
		WhiteRP.PlaySound( "sounds/whiterp/zap.vsnd", body.EyeTransform.Position );
	}

	/// <summary>The weapons the player carries on top of those of their job.</summary>
	static IEnumerable<BaseCombatWeapon> OwnWeapons( PlayerData ply ) =>
		WhiteRP.Body( ply )?.GetComponent<PlayerInventory>()?.Weapons.Where( x => x is not RPToolWeapon && !ply.RPJobWeapons.Contains( x.GameObject.Id ) ).ToArray() ?? [];

	internal static string NameOf( BaseCombatWeapon weapon ) =>
		WhiteRP.Shipments.FirstOrDefault( x => WhiteRP.Same( x.Weapon, weapon.GameObject.PrefabInstanceSource ) )?.Label ?? Language.GetPhrase( weapon.DisplayName.TrimStart( '#' ) );

	/// <summary>Tells the officer what someone carries, and whether they have the licence.</summary>
	public static void Search( PlayerData cop, PlayerData target )
	{
		var names = OwnWeapons( target ).Select( NameOf ).Concat( RPPocket.Suspicious( target ) ).ToList();
		Notify( cop, names.Count == 0 ? L( "{0} carries no weapon.", target.RPName ) : L( "{0} carries: {1}", target.RPName, string.Join( ", ", names ) ), "search" );
		Notify( cop, L( target.RPLicense ? "{0} has a gun licence." : "{0} has no gun licence.", target.RPName ), "badge" );
	}

	/// <summary>Takes someone's weapons. Those of their job stay.</summary>
	public static int Confiscate( PlayerData cop, PlayerData target )
	{
		var weapons = OwnWeapons( target ).Where( x => !string.IsNullOrEmpty( x.GameObject.PrefabInstanceSource ) ).ToList();
		var hidden = RPPocket.Seize( target );
		if ( weapons.Count + hidden == 0 ) { Notify( cop, L( "{0} carries no weapon.", target.RPName ), "search" ); return 0; }
		var inventory = WhiteRP.Body( target ).GetComponent<PlayerInventory>();
		if ( weapons.Contains( inventory.ActiveWeapon ) ) inventory.ForceHolster();
		foreach ( var weapon in weapons )
		{
			target.RPConfiscated.Add( (weapon.GameObject.PrefabInstanceSource, weapon.Clip1) );
			weapon.DestroyGameObject();
		}
		Notify( cop, L( "Weapons taken from {0}: {1}", target.RPName, weapons.Count + hidden ), "search" );
		Refuse( target, L( "{0} took your weapons.", cop.RPName ) );
		return weapons.Count + hidden;
	}

	/// <summary>Gives the confiscated weapons back, with the bullets they had.</summary>
	public static int GiveBack( PlayerData cop, PlayerData target )
	{
		if ( WhiteRP.Body( target )?.GetComponent<PlayerInventory>() is not { } inventory ) return 0;
		var given = target.RPConfiscated.ToList();
		target.RPConfiscated.Clear();
		foreach ( var (prefab, clip) in given )
		{
			if ( !inventory.Pickup( prefab, false ) ) continue;
			if ( inventory.Weapons.FirstOrDefault( x => x.GameObject.PrefabInstanceSource == prefab ) is { } weapon && clip >= 0 ) weapon.Clip1 = clip;
		}
		if ( given.Count == 0 ) Refuse( cop, L( "Nothing to give back." ) );
		else foreach ( var ply in new[] { cop, target }.Distinct() ) Notify( ply, L( "The weapons were given back to {0}.", target.RPName ), "search" );
		return given.Count;
	}

	public static void Release( PlayerData target )
	{
		if ( !target.IsValid() || !target.RPArrested ) return;
		target.RPArrested = false;
		target.RPDirty = true;
		WhiteRP.HookRun( new RPEvent { Name = "PlayerUnArrested", Player = target } );
		Notify( target, L( "released" ), "lock_open" );
		if ( WhiteRP.Body( target ) is not { } body ) return;
		if ( RPWorld.Current?.SpawnFor( target ) is { } spawn ) Teleport( target, spawn );
		GiveWeapons( target, body );
	}

	public static void Want( PlayerData target, PlayerData cop, string reason )
	{
		if ( !WhiteRP.HookRun( new RPEvent { Name = "PlayerWanted", Player = target, Target = cop, Text = reason } ) ) return;
		target.RPWantedReason = reason;
		target.RPWantedEnd = WhiteRP.Config.WantedTime;
		WhiteRP.NotifyAll( L( "wanted_all", target.RPName, reason ), "local_police" );
	}

	public static void Unwant( PlayerData target )
	{
		if ( !target.IsValid() || !target.RPWanted ) return;
		target.RPWantedReason = null;
		WhiteRP.HookRun( new RPEvent { Name = "PlayerUnWanted", Player = target } );
		WhiteRP.NotifyAll( L( "unwanted_all", target.RPName ), "local_police" );
	}
}
