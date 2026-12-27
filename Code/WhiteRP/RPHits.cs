/// <summary>
/// The hitman contracts. The customer's money is held, then paid to the hitman or given back. Host only, except PriceOf and WhyNot.
/// </summary>
public static class RPHits
{
	sealed class Contract
	{
		public PlayerData Killer, Customer, Target;
		public string Name;
		public long Price;
		public RealTimeUntil End;
	}

	static readonly List<Contract> _all = new();
	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	internal static void Reset() => _all.Clear();

	/// <summary>The price asked by this hitman.</summary>
	public static long PriceOf( PlayerData killer ) => Math.Clamp( killer.RPHitPrice > 0 ? killer.RPHitPrice : WhiteRP.Config.HitPrice, WhiteRP.Config.MinHitPrice, Math.Max( WhiteRP.Config.MinHitPrice, WhiteRP.Config.MaxHitPrice ) );

	/// <summary>Null if this contract is possible, otherwise the reason.</summary>
	static string WhyNot( PlayerData killer, PlayerData customer, PlayerData target )
	{
		if ( !killer.RPJob.Hitman ) return L( "This player does not take contracts." );
		if ( killer.RPArrested || killer.RPAfk || !string.IsNullOrEmpty( killer.RPHitTarget ) ) return L( "This hitman is busy." );
		if ( target == customer || target == killer ) return L( "not_allowed" );
		if ( target.RPArrested || target.RPAfk ) return L( "This target is not available for now." );
		if ( target.RPHitRest > 0 ) return L( "This target is not available for now." );
		if ( customer.RPNextHit > 0 ) return L( "wait", MathF.Ceiling( customer.RPNextHit ) );
		var price = PriceOf( killer );
		return customer.RPMoney < price ? L( "need_money", WhiteRP.FormatMoney( price ) ) : null;
	}

	/// <summary>A customer offers a contract: the hitman accepts or refuses.</summary>
	internal static void Ask( PlayerData customer, PlayerData killer, PlayerData target )
	{
		if ( WhyNot( killer, customer, target ) is { } why ) { RPActions.Refuse( customer, why ); return; }
		var price = PriceOf( killer );
		var e = new RPEvent { Name = "HitRequested", Player = customer, Target = target, Amount = price };
		if ( !WhiteRP.HookRun( e ) ) { RPActions.Refuse( customer, L( e.Reason ?? "not_allowed" ) ); return; }

		var asked = RPVotes.StartFor( killer, L( "{0} offers you {1} to kill {2}. Accept?", customer.RPName, WhiteRP.FormatMoney( price ), target.RPName ), [killer], yes =>
		{
			if ( !customer.IsValid() ) return;
			if ( !yes || !killer.IsValid() || !target.IsValid() ) { RPActions.Refuse( customer, L( "The hitman refused." ) ); return; }
			// Everything may have changed while they were thinking
			if ( WhyNot( killer, customer, target ) is { } late ) { RPActions.Refuse( customer, late ); RPActions.Refuse( killer, L( "This contract is no longer possible." ) ); return; }
			Accept( killer, customer, target, price );
		} );
		if ( asked ) RPActions.Notify( customer, L( "warrant_asked", killer.RPName ), "my_location" );
		else RPActions.Refuse( customer, L( "This hitman is busy." ) );
	}

	internal static bool Accept( PlayerData killer, PlayerData customer, PlayerData target, long price )
	{
		if ( !RPActions.Hold( customer, price ) ) return false;
		customer.RPNextHit = WhiteRP.Config.HitDelay;
		_all.Add( new() { Killer = killer, Customer = customer, Target = target, Name = target.RPName, Price = price, End = WhiteRP.Config.HitTime } );
		killer.RPHitTarget = target.RPName;
		killer.RPHitReward = price;
		killer.RPHitLeft = WhiteRP.Config.HitTime;
		RPActions.Notify( customer, L( "{0} accepted your contract.", killer.RPName ), "my_location" );
		RPActions.Report( $"[Contract] {customer.RPName} pays {price} to {killer.RPName} for {target.RPName}" );
		WhiteRP.HookRun( new RPEvent { Name = "HitAccepted", Player = killer, Target = target, Amount = price } );
		return true;
	}

	static void Close( Contract contract, bool refund )
	{
		_all.Remove( contract );
		RPActions.Unhold( contract.Customer, contract.Price, refund );
		if ( contract.Killer.IsValid() ) contract.Killer.RPHitTarget = null;
	}

	/// <summary>The contract is off: the customer gets the money back.</summary>
	static void Fail( Contract contract )
	{
		Close( contract, true );
		RPActions.Refuse( contract.Killer, L( "Contract cancelled: {0}", contract.Name ) );
		RPActions.Refuse( contract.Customer, L( "Contract cancelled: {0}", contract.Name ) );
		if ( contract.Customer.IsValid() ) RPActions.Notify( contract.Customer, L( "You got {0} back.", WhiteRP.FormatMoney( contract.Price ) ), "payments" );
		WhiteRP.HookRun( new RPEvent { Name = "HitFailed", Player = contract.Killer, Target = contract.Target, Amount = contract.Price } );
	}

	/// <summary>The hitman gives up, dies, goes to jail or changes job.</summary>
	internal static bool Drop( PlayerData killer )
	{
		if ( _all.FirstOrDefault( x => x.Killer == killer ) is not { } contract ) return false;
		Fail( contract );
		return true;
	}

	/// <summary>When someone leaves, everything about them is cancelled.</summary>
	internal static void Forget( PlayerData ply )
	{
		foreach ( var contract in _all.Where( x => x.Killer == ply || x.Customer == ply || x.Target == ply ).ToArray() ) Fail( contract );
	}

	/// <summary>A target who dies another way does not finish the contract: killing yourself does not save you.</summary>
	internal static void OnDeath( PlayerData ply, PlayerData killer )
	{
		foreach ( var contract in _all.Where( x => x.Target == ply && x.Killer == killer ).ToArray() )
		{
			Close( contract, false );
			ply.RPHitRest = WhiteRP.Config.HitTargetDelay;
			RPActions.Give( killer, contract.Price );
			RPActions.Notify( killer, L( "Contract done: +{0}", WhiteRP.FormatMoney( contract.Price ) ), "my_location" );
			RPActions.Notify( contract.Customer, L( "Your contract is done: {0}", contract.Name ), "my_location" );
			if ( WhiteRP.Config.HitAnnounce ) WhiteRP.NotifyAll( L( "{0} was killed by a hitman.", contract.Name ), "my_location" );
			RPActions.Report( $"[Contract] {killer.RPName} killed {contract.Name} for {contract.Price}" );
			WhiteRP.HookRun( new RPEvent { Name = "HitCompleted", Player = killer, Target = ply, Amount = contract.Price } );
		}
		Drop( ply );
	}

	internal static void Tick()
	{
		foreach ( var contract in _all.ToArray() )
			if ( contract.End <= 0 || !contract.Killer.IsValid() || !contract.Target.IsValid() || !contract.Customer.IsValid() || contract.Killer.RPArrested || !contract.Killer.RPJob.Hitman ) Fail( contract );
	}
}
