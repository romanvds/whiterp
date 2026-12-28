/// <summary>
/// An object bought and placed in the city. The host decides everything.
/// </summary>
public class RPItem : Component, Component.IPressable, Component.IDamageable
{
	[Sync( SyncFlags.FromHost )] public string Title { get; set; }
	[Sync( SyncFlags.FromHost )] public string UseText { get; set; }
	[Sync( SyncFlags.FromHost )] public string OwnerName { get; set; }
	/// <summary>Free counter, shown under the name when above 0.</summary>
	[Sync( SyncFlags.FromHost )] public int Count { get; set; }
	[Sync( SyncFlags.FromHost )] public float Health { get; set; } = 100;
	public float MaxHealth { get; set; } = 100;

	/// <summary>SteamID of the owner, 0 if nobody. Host only.</summary>
	public long OwnerId { get; set; }
	/// <summary>Command of the RPEntity, to count it and find its definition.</summary>
	[Sync( SyncFlags.FromHost )] public string Command { get; set; }

	public PlayerData Owner => OwnerId == 0 ? null : PlayerData.All.FirstOrDefault( x => x.RPSteamId == OwnerId );
	public RPEntity Definition => string.IsNullOrEmpty( Command ) ? null : WhiteRP.Entities.FirstOrDefault( x => x.Command == Command );

	RealTimeUntil _nextThink = 1;
	/// <summary>Already removed, but still there until the end of the frame.</summary>
	internal bool Gone { get; private set; }

	/// <summary>Can go in a pocket.</summary>
	internal virtual bool CanPocket => Definition?.NoPocket != true;
	/// <summary>Whoever picks it up becomes the owner.</summary>
	internal virtual bool CanChangeOwner => true;

	public void Remove()
	{
		End();
		GameObject.Destroy();
	}

	void End()
	{
		if ( Gone ) return;
		Gone = true;
		OnRemoved();
	}

	/// <summary>Only once, on the host, however the object disappears.</summary>
	protected virtual void OnRemoved() { }

	protected override void OnDestroy()
	{
		if ( Networking.IsHost ) End();
		base.OnDestroy();
	}

	protected override void OnUpdate()
	{
		if ( !Networking.IsHost || Gone || _nextThink > 0 ) return;
		_nextThink = 1;
		Think();
	}

	/// <summary>Every second, on the host.</summary>
	protected virtual void Think()
	{
		if ( Definition?.OnThink is { } think ) Guard( () => think( this ) );
	}

	/// <summary>A player pressed E, on the host.</summary>
	protected virtual void OnUse( PlayerData ply )
	{
		if ( Definition?.OnUse is { } use ) Guard( () => use( ply, this ) );
	}

	internal void TestUse( PlayerData ply ) => OnUse( ply );

	void Guard( Action action )
	{
		try { action(); }
		catch ( Exception e ) { Log.Error( e, $"[WhiteRP] Error in the entity {Title}" ); }
	}

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !OnPress() ) RpcUse();
		return true;
	}

	/// <summary>On the client of whoever presses. true = nothing to ask the host.</summary>
	protected virtual bool OnPress() => false;

	[Rpc.Host]
	void RpcUse()
	{
		if ( Gone || PlayerData.For( Rpc.Caller ) is not { } ply || !ply.IsValid() || ply.RPArrested ) return;
		if ( WhiteRP.Body( ply ) is not { } body || body.EyeTransform.Position.Distance( WorldPosition ) > 180 ) return;
		OnUse( ply );
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e ) => new( Title ?? "", Icon, Describe() );

	protected virtual string Icon => "touch_app";

	protected virtual string Describe()
	{
		var lines = new List<string>();
		if ( !string.IsNullOrEmpty( OwnerName ) ) lines.Add( RPLanguage.Get( "item_owner", OwnerName ) );
		if ( Count > 0 ) lines.Add( RPLanguage.Get( "item_count", Count ) );
		if ( !string.IsNullOrEmpty( UseText ) ) lines.Add( RPLanguage.Get( UseText ) );
		return string.Join( " - ", lines );
	}

	void Component.IDamageable.OnDamage( in DamageInfo damage )
	{
		if ( !Networking.IsHost || Gone || damage.Tags.Contains( "impact" ) ) return;
		Health -= damage.Damage;
		if ( Health > 0 ) return;
		Broken();
		Remove();
	}

	protected virtual void Broken()
	{
		if ( Owner is { } owner ) RPActions.Refuse( owner, RPLanguage.Get( "item_broken", Title ) );
	}
}

/// <summary>Banknotes on the ground.</summary>
public sealed class RPMoneyPile : RPItem
{
	[Sync( SyncFlags.FromHost )] public long Amount { get; set; }
	internal RealTimeUntil Expires;

	internal override bool CanPocket => false;
	protected override string Icon => "payments";
	protected override string Describe() => WhiteRP.FormatMoney( Amount );

	protected override void Think()
	{
		if ( Expires <= 0 ) Remove();
	}

	protected override void OnUse( PlayerData ply )
	{
		if ( !RPActions.Give( ply, Amount ) ) return;
		Remove();
		RPActions.Notify( ply, RPLanguage.Get( "money_found", WhiteRP.FormatMoney( Amount ) ), "payments" );
	}

	protected override void Broken() { }
}

/// <summary>A crate of weapons: each press on E takes one out.</summary>
public sealed class RPCrate : RPItem
{
	public string Weapon { get; set; }
	RealTimeUntil _next;

	protected override string Icon => "inventory_2";

	protected override void OnUse( PlayerData ply )
	{
		if ( _next > 0 || Count <= 0 ) return;
		_next = 0.5f;
		if ( RPShop.SpawnWeapon( Weapon, WorldPosition + Vector3.Up * 45 ) is null ) return;
		if ( --Count <= 0 ) Remove();
	}
}

/// <summary>Prints money from time to time, and can catch fire.</summary>
public sealed class RPPrinter : RPItem
{
	[Sync( SyncFlags.FromHost )] public bool Overheating { get; set; }
	RealTimeUntil _nextPrint = 60;
	RealTimeUntil _explode;

	internal override bool CanPocket => false;
	protected override string Icon => Overheating ? "local_fire_department" : "print";
	protected override string Describe() => Overheating ? RPLanguage.Get( "printer_hot" ) : base.Describe();

	protected override void OnStart()
	{
		if ( Networking.IsHost ) Schedule();
	}

	void Schedule()
	{
		var time = Definition?.PrintTime ?? 0;
		_nextPrint = time > 0 ? time : Game.Random.Float( WhiteRP.Config.PrinterMinTime, Math.Max( WhiteRP.Config.PrinterMinTime, WhiteRP.Config.PrinterMaxTime ) );
	}

	protected override void Think()
	{
		if ( Overheating )
		{
			if ( _explode > 0 ) return;
			Broken();
			Remove();
			return;
		}

		if ( _nextPrint > 0 ) return;
		Schedule();
		Print();

		var config = WhiteRP.Config;
		if ( !config.PrinterOverheat || config.PrinterOverheatChance <= 0 || Game.Random.Int( 1, config.PrinterOverheatChance ) != 1 ) return;
		Overheating = true;
		_explode = Game.Random.Float( 8, 18 );
		if ( Owner is { } owner ) RPActions.Refuse( owner, RPLanguage.Get( "printer_hot_owner" ) );
	}

	internal void Print()
	{
		var e = new RPEvent { Name = "PrinterPrinted", Player = Owner, Object = GameObject, Amount = Definition?.PrintAmount ?? 0 };
		if ( !WhiteRP.HookRun( e ) || e.Amount <= 0 ) return;
		if ( WhiteRP.Config.PrinterVolume > 0 ) WhiteRP.PlaySound( "sounds/whiterp/printer_cash.vsnd", WorldPosition, WhiteRP.Config.PrinterVolume.Clamp( 0, 1 ) );
		RPShop.SpawnMoney( e.Amount, WorldTransform.PointToWorld( Exit() ), WorldRotation.Angles().yaw + Game.Random.Float( 70, 110 ) );
	}

	SoundHandle _hum;

	/// <summary>A soft hum, only heard from up close. Higher when it overheats.</summary>
	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( Application.IsDedicatedServer || Application.IsHeadless ) return;
		var volume = WhiteRP.Config.PrinterVolume.Clamp( 0, 1 );
		if ( volume <= 0 || Gone || Sound.Listener.Position.Distance( WorldPosition ) > HumRange * 1.2f ) { Silence(); return; }
		if ( !_hum.IsValid() || _hum.IsStopped )
		{
			_hum = Sound.Play( new SoundEvent( "sounds/whiterp/printer_loop.vsnd", 1 ), WorldPosition );
			if ( !_hum.IsValid() ) return;
			_hum.Distance = HumRange;
		}
		_hum.Position = WorldPosition;
		_hum.Volume = volume * (Overheating ? 1.5f : 1);
		_hum.Pitch = Overheating ? 1.35f : 1;
	}

	const float HumRange = 350;

	void Silence()
	{
		if ( _hum.IsValid() ) _hum.Stop( 0.1f );
		_hum = null;
	}

	protected override void OnDisabled()
	{
		Silence();
		base.OnDisabled();
	}

	/// <summary>Where the banknotes come out: PrintOffset, or right in front of the model.</summary>
	Vector3 Exit()
	{
		if ( Definition is { } definition && definition.PrintOffset != Vector3.Zero ) return definition.PrintOffset;
		var bounds = GetComponent<ModelRenderer>()?.Model?.Bounds ?? default;
		return new Vector3( bounds.Maxs.x + 6, bounds.Center.y, bounds.Center.z );
	}

	/// <summary>E cools down an overheating printer.</summary>
	protected override void OnUse( PlayerData ply )
	{
		if ( !Overheating ) { base.OnUse( ply ); return; }
		Overheating = false;
		RPActions.Notify( ply, RPLanguage.Get( "printer_cooled" ), "ac_unit" );
	}
}

/// <summary>Eaten with E.</summary>
public sealed class RPFoodItem : RPItem
{
	public int Energy { get; set; }

	protected override string Icon => "restaurant";

	protected override void OnUse( PlayerData ply )
	{
		Remove();
		RPShop.Eat( ply, Energy );
		RPActions.Notify( ply, RPLanguage.Get( "food_eaten", Title ), "restaurant" );
	}
}
