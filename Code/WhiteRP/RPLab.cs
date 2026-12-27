/// <summary>
/// A machine that makes something for money: gun lab, drug lab...
/// The owner pays the cost. The others pay the owner's price, and the owner keeps the difference.
/// </summary>
public sealed class RPLab : RPItem
{
	[Sync( SyncFlags.FromHost )] public long Price { get; set; }
	[Sync( SyncFlags.FromHost )] public bool Working { get; set; }

	RealTimeUntil _ready;
	PlayerData _customer;

	internal override bool CanPocket => false;
	protected override string Icon => Working ? "hourglass_top" : "precision_manufacturing";

	protected override string Describe()
	{
		if ( Working ) return RPLanguage.Get( "Being made..." );
		var mine = PlayerData.For( Connection.Local ) is { } me && me.RPName == OwnerName;
		var offer = RPLanguage.Get( "E: make one for {0}", WhiteRP.FormatMoney( mine ? Definition?.ProductCost ?? 0 : Price ) );
		return string.IsNullOrEmpty( OwnerName ) ? offer : $"{RPLanguage.Get( "item_owner", OwnerName )} - {offer}";
	}

	/// <summary>The owner chooses what the others pay.</summary>
	internal bool SetPrice( PlayerData ply, long price )
	{
		if ( OwnerId != ply.RPSteamId || Definition is not { } definition ) { RPActions.Refuse( ply, RPLanguage.Get( "This object is not yours." ) ); return false; }
		var most = definition.ProductMaxPrice > 0 ? definition.ProductMaxPrice : RPActions.MaxMoney;
		if ( price < definition.ProductCost || price > most ) { RPActions.Refuse( ply, RPLanguage.Get( "lottery_cost", WhiteRP.FormatMoney( definition.ProductCost ), WhiteRP.FormatMoney( most ) ) ); return false; }
		Price = price;
		RPActions.Notify( ply, RPLanguage.Get( "Your price is now {0}.", WhiteRP.FormatMoney( price ) ), "sell" );
		return true;
	}

	protected override void OnUse( PlayerData ply )
	{
		if ( Definition is not { } definition ) return;
		if ( Working ) { RPActions.Refuse( ply, RPLanguage.Get( "Being made..." ) ); return; }

		var product = Product( definition );
		if ( product is { Max: > 0 } && RPShop.Items( ply ).Count( x => x.Command == product.Command ) >= product.Max ) { RPActions.Refuse( ply, RPLanguage.Get( "item_max", product.Max ) ); return; }

		var owner = Owner;
		var e = new RPEvent { Name = "LabUsed", Player = ply, Target = owner, Object = GameObject, Item = definition, Amount = ply == owner ? definition.ProductCost : Math.Max( Price, definition.ProductCost ) };
		if ( !WhiteRP.HookRun( e ) ) { RPActions.Refuse( ply, RPLanguage.Get( e.Reason ?? "not_allowed" ) ); return; }
		var price = Math.Max( 0, e.Amount );
		if ( !RPActions.Take( ply, price ) ) { RPActions.Refuse( ply, RPLanguage.Get( "need_money", WhiteRP.FormatMoney( price ) ) ); return; }

		var profit = price - definition.ProductCost;
		if ( ply != owner && profit > 0 && RPActions.Give( owner, profit ) ) RPActions.Notify( owner, RPLanguage.Get( "{0} used your {1}: +{2}", ply.RPName, Title, WhiteRP.FormatMoney( profit ) ), "payments" );
		Working = true;
		_customer = ply;
		_ready = definition.ProductTime;
	}

	static RPEntity Product( RPEntity definition ) => WhiteRP.Entities.FirstOrDefault( x => WhiteRP.Same( x.Command, definition.Product ) );

	protected override void Think()
	{
		base.Think();
		if ( Working && _ready <= 0 ) Finish();
	}

	internal GameObject Finish()
	{
		Working = false;
		if ( Definition is not { } definition ) return null;
		var bounds = GetComponent<ModelRenderer>()?.Model?.Bounds ?? default;
		var exit = definition.PrintOffset != Vector3.Zero ? definition.PrintOffset : new Vector3( bounds.Center.x, bounds.Center.y, bounds.Maxs.z + 8 );
		var position = WorldTransform.PointToWorld( exit );
		return Product( definition ) is { } product
			? RPShop.SpawnEntity( product, position, _customer.IsValid() ? _customer : Owner )?.GameObject
			: RPShop.SpawnWeapon( definition.Product, position );
	}
}

/// <summary>
/// The effects of a drug: faster and tougher for a while, then tired. Host, except Show.
/// </summary>
public static class RPDrugs
{
	/// <param name="speed">1.2 = 20 % faster.</param>
	/// <param name="guard">0.25 = 25 % less damage.</param>
	/// <param name="tired">Seconds of tiredness at the end.</param>
	public static bool Take( PlayerData ply, float seconds, float speed, float guard, float tired )
	{
		if ( !Networking.IsHost || !ply.IsValid() || seconds <= 0 ) return false;
		if ( !WhiteRP.HookRun( new RPEvent { Name = "DrugTaken", Player = ply, Amount = (long)seconds } ) ) return false;
		var again = ply.RPDrugged && !ply.RPTired;
		ply.RPTired = false;
		ply.RPDrugTime = seconds;
		ply.RPDrugLeft = seconds;
		ply.RPDrugSpeed = speed;
		ply.RPDrugGuard = Math.Clamp( guard, 0, 1 );
		ply.RPDrugAfter = tired;
		if ( !again ) return true;
		RPActions.Refuse( ply, RPLanguage.Get( "Too much at once: it hurts you." ) );
		if ( WhiteRP.Body( ply ) is { } body ) body.OnDamage( new DamageInfo( WhiteRP.Config.OverdoseDamage, body.GameObject, null ) );
		return true;
	}

	internal static void Tick( PlayerData ply )
	{
		if ( ply.RPDrugTime <= 0 || ply.RPDrugLeft > 0 ) return;
		var after = ply.RPTired ? 0 : ply.RPDrugAfter;
		Clear( ply );
		if ( after <= 0 ) return;
		ply.RPTired = true;
		ply.RPDrugTime = after;
		ply.RPDrugLeft = after;
		ply.RPDrugSpeed = 0.75f;
	}

	internal static void Clear( PlayerData ply )
	{
		ply.RPTired = false;
		ply.RPDrugTime = ply.RPDrugGuard = 0;
		ply.RPDrugSpeed = 1;
	}

	static ColorAdjustments _color;
	static ChromaticAberration _blur;

	/// <summary>On the client: colors pulse, then turn dull.</summary>
	internal static void Show( Scene scene, PlayerData ply )
	{
		var active = ply.RPDrugged;
		if ( !active && !_color.IsValid() ) return;
		if ( !scene.Camera.IsValid() ) return;
		if ( active && !_color.IsValid() )
		{
			_color = scene.Camera.AddComponent<ColorAdjustments>();
			_blur = scene.Camera.AddComponent<ChromaticAberration>();
			_color.Flags |= ComponentFlags.NotSaved | ComponentFlags.NotNetworked;
			_blur.Flags |= ComponentFlags.NotSaved | ComponentFlags.NotNetworked;
		}
		// Fades in and out in two seconds
		var power = active ? Math.Clamp( Math.Min( ply.RPDrugTime - ply.RPDrugLeft, ply.RPDrugLeft ) / 2, 0, 1 ) : 0;
		if ( power <= 0 && !active )
		{
			_color.Destroy();
			_blur.Destroy();
			_color = null;
			return;
		}
		var wave = MathF.Sin( RealTime.Now * 2.2f );
		_color.Saturation = 1 + power * (ply.RPTired ? -0.6f : 0.55f + wave * 0.15f);
		_color.Brightness = 1 - power * (ply.RPTired ? 0.12f : 0);
		_color.HueRotate = ply.RPTired ? 0 : power * (8 + 8 * wave);
		_blur.Scale = power * (ply.RPTired ? 0.08f : 0.24f + wave * 0.1f);
	}
}
