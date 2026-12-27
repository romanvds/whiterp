/// <summary>
/// The purchases and the objects placed in the city. Host only, except WhyNot.
/// </summary>
public static class RPShop
{
	const string CrateModel = "models/sbox/warehouse/cardboard_carton_01/cardboard_carton_01.vmdl";

	static string L( string key, params object[] args ) => RPLanguage.Get( key, args );

	public static int PriceOf( RPBuyable item, bool single ) => single && item is RPShipment shipment ? shipment.PriceSeparate : item.Price;

	/// <summary>
	/// Null if the player can buy, otherwise the reason. Money is checked separately.
	/// </summary>
	public static string WhyNot( PlayerData ply, RPBuyable item, bool single = false )
	{
		if ( ply.RPArrested ) return L( "in_jail" );
		var allowed = single && item is RPShipment { AllowedSeparate.Count: > 0 } shipment ? shipment.AllowedSeparate : item.Allowed;
		if ( allowed.Count > 0 && !allowed.Any( x => WhiteRP.GetJob( x ) == ply.RPJob ) && !(WhiteRP.Config.AdminBypassJobs && ply.RPRank.Level >= 3) )
			return L( "job_only", string.Join( ", ", allowed.Select( x => WhiteRP.GetJob( x )?.Label ?? x ) ) );
		if ( item is RPFood && !WhiteRP.Config.HungerMod ) return L( "not_allowed" );
		return RPActions.CheckCustom( ply, item.Name, item.CustomCheck, item.CustomCheckFail );
	}

	/// <summary>Finds an item for sale. kind: entity, shipment, weapon, ammo or food.</summary>
	static RPBuyable Find( string kind, string name ) => kind switch
	{
		"entity" => WhiteRP.Entities.FirstOrDefault( x => WhiteRP.Same( x.Command, name ) || WhiteRP.Same( x.Name, name ) ),
		"shipment" => WhiteRP.Shipments.FirstOrDefault( x => !x.NoShip && WhiteRP.Same( x.Name, name ) ),
		"weapon" => WhiteRP.Shipments.FirstOrDefault( x => (x.Separate || x.NoShip) && WhiteRP.Same( x.Name, name ) ),
		"ammo" => WhiteRP.Ammo.FirstOrDefault( x => WhiteRP.Same( x.Name, name ) ),
		"food" => WhiteRP.Food.FirstOrDefault( x => WhiteRP.Same( x.Name, name ) ),
		_ => null
	};

	internal static bool Buy( PlayerData ply, string kind, string name )
	{
		var single = kind == "weapon";
		if ( Find( kind, name ) is not { } item ) { RPActions.Refuse( ply, L( "item_unknown" ) ); return false; }
		if ( item is RPEntity { NotForSale: true } ) { RPActions.Refuse( ply, L( "item_unknown" ) ); return false; }
		if ( WhyNot( ply, item, single ) is { } why ) { RPActions.Refuse( ply, why ); return false; }
		if ( WhiteRP.Body( ply ) is not { } body ) { RPActions.Refuse( ply, L( "dead" ) ); return false; }
		if ( ply.RPNextBuy > 0 ) { RPActions.Refuse( ply, L( "wait", MathF.Ceiling( ply.RPNextBuy ) ) ); return false; }
		if ( item is RPEntity { Max: > 0 } limited && Items( ply ).Count( x => x.Command == limited.Command ) >= limited.Max ) { RPActions.Refuse( ply, L( "item_max", limited.Max ) ); return false; }

		var ammo = item is RPAmmo a ? ResourceLibrary.Get<BaseAmmoResource>( a.Type ) : null;
		var inventory = body.GetComponent<PlayerInventory>();
		if ( item is RPAmmo && (ammo is null || !inventory.IsValid()) ) { RPActions.Refuse( ply, L( "item_unknown" ) ); return false; }

		var e = new RPEvent { Name = "PlayerCanBuy", Player = ply, Item = item, Amount = PriceOf( item, single ) };
		if ( !WhiteRP.HookRun( e ) ) { RPActions.Refuse( ply, e.Reason ?? L( "not_allowed" ) ); return false; }

		var price = Math.Max( 0, e.Amount );
		if ( ply.RPMoney < price ) { RPActions.Refuse( ply, L( "need_money", WhiteRP.FormatMoney( price ) ) ); return false; }

		var place = Place( body );
		GameObject spawned = null;
		switch ( item )
		{
			case RPShipment s when single:
				spawned = SpawnWeapon( s.Weapon, place );
				break;
			case RPShipment s:
				spawned = Spawn<RPCrate>( s.Label, CrateModel, place, ply, x => { x.Weapon = s.Weapon; x.Count = s.Amount; x.UseText = L( "crate_use" ); } )?.GameObject;
				break;
			case RPEntity entity:
				spawned = SpawnEntity( entity, place, ply )?.GameObject;
				break;
			case RPFood food:
				spawned = Spawn<RPFoodItem>( food.Label, food.Model, place, ply, x => { x.Energy = food.Energy; x.UseText = L( "food_use" ); }, food.Scale )?.GameObject;
				break;
			case RPAmmo pack:
				if ( inventory.GiveAmmo( ammo, pack.Amount ) <= 0 ) { RPActions.Refuse( ply, L( "ammo_full" ) ); return false; }
				break;
		}
		if ( spawned is null && item is not RPAmmo ) { RPActions.Refuse( ply, L( "item_failed" ) ); return false; }

		RPActions.Take( ply, price );
		ply.RPNextBuy = WhiteRP.Config.BuyDelay;
		WhiteRP.HookRun( new RPEvent { Name = "PlayerBought", Player = ply, Item = item, Amount = price, Object = spawned } );
		RPActions.Notify( ply, L( "bought", item.Label, WhiteRP.FormatMoney( price ) ), "shopping_cart" );
		RPActions.Report( $"{ply.RPName} buys {item.Name} for {price}" );
		return true;
	}

	/// <summary>What is placed in the city, and what is in pockets.</summary>
	static IEnumerable<RPItem> AllItems => Game.ActiveScene.GetAll<RPItem>().Concat( PlayerData.All.SelectMany( x => x.RPPocketItems ).Select( x => x.Item ).Where( x => x.IsValid() ) ).Where( x => !x.Gone ).Distinct();
	internal static IEnumerable<RPItem> Items( PlayerData ply ) => AllItems.Where( x => x.OwnerId == ply.RPSteamId );

	/// <summary>In front of the player's eyes, without going through a wall.</summary>
	internal static Vector3 Place( Player body )
	{
		var eyes = body.EyeTransform;
		var hit = Game.SceneTrace.Ray( eyes.Position, eyes.Position + eyes.Forward * 85 ).IgnoreGameObjectHierarchy( body.GameObject ).Run();
		return hit.EndPosition - eyes.Forward * 12;
	}

	/// <summary>Creates an RP object with a model and physics.</summary>
	public static T Spawn<T>( string title, string model, Vector3 position, PlayerData owner, Action<T> setup = null, float scale = 1, string tint = null, string command = null ) where T : RPItem, new()
	{
		Assert.True( Networking.IsHost );
		var loaded = string.IsNullOrEmpty( model ) ? null : Model.Load( model );
		if ( loaded is null || loaded.IsError ) { Log.Warning( $"[WhiteRP] Model not found for '{title}': {model}" ); return null; }

		var go = new GameObject( false, title ) { WorldPosition = position, WorldScale = scale };
		var renderer = go.AddComponent<ModelRenderer>();
		renderer.Model = loaded;
		if ( tint is not null && Color.TryParse( tint, out var color ) ) renderer.Tint = color;

		if ( loaded.Physics?.Parts.Count > 0 ) go.AddComponent<ModelCollider>().Model = loaded;
		else
		{
			var box = go.AddComponent<BoxCollider>();
			box.Center = loaded.Bounds.Center;
			box.Scale = loaded.Bounds.Size;
		}
		go.AddComponent<Rigidbody>();

		var item = go.AddComponent<T>();
		item.Title = title;
		item.Command = command;
		if ( owner.IsValid() ) { item.OwnerId = owner.RPSteamId; item.OwnerName = owner.RPName; }
		setup?.Invoke( item );
		go.Enabled = true;
		go.NetworkSpawn( null );
		return item;
	}

	/// <summary>Places an entity of entities.csx. Also useful in a module.</summary>
	public static RPItem SpawnEntity( RPEntity entity, Vector3 position, PlayerData owner )
	{
		void Setup( RPItem item )
		{
			item.Health = item.MaxHealth = Math.Max( 1, entity.Health );
			item.UseText = entity.UseText;
			if ( string.IsNullOrEmpty( entity.Component ) ) return;
			if ( Game.TypeLibrary.GetType<Component>( entity.Component ) is { } type ) item.GameObject.Components.Create( type );
			else Log.Warning( $"[WhiteRP] {entity.File} : Component not found: '{entity.Component}'" );
		}

		if ( !string.IsNullOrEmpty( entity.Product ) ) return Spawn<RPLab>( entity.Label, entity.Model, position, owner, x => { Setup( x ); x.Price = entity.ProductPrice; }, entity.Scale, entity.Tint, entity.Command );
		return entity.PrintAmount > 0
			? Spawn<RPPrinter>( entity.Label, entity.Model, position, owner, Setup, entity.Scale, entity.Tint, entity.Command )
			: Spawn<RPItem>( entity.Label, entity.Model, position, owner, Setup, entity.Scale, entity.Tint, entity.Command );
	}

	public static GameObject SpawnWeapon( string path, Vector3 position )
	{
		if ( GameObject.GetPrefab( path ) is not { } prefab ) { Log.Warning( $"[WhiteRP] Weapon not found: {path}" ); return null; }
		var weapon = prefab.Clone( new Transform( position ) );
		weapon.Tags.Add( "removable" );
		weapon.NetworkSpawn( null );
		return weapon;
	}

	/// <summary>The model depends on the amount, see MoneyModels in settings.csx.</summary>
	public static RPMoneyPile SpawnMoney( long amount, Vector3 position, float? yaw = null )
	{
		if ( amount <= 0 ) return null;
		// Too many piles: the oldest one disappears
		var piles = Game.ActiveScene.GetAll<RPMoneyPile>().OrderBy( x => (float)x.Expires ).ToList();
		for ( var i = 0; i <= piles.Count - Math.Max( 1, WhiteRP.Config.MaxMoneyPiles ); i++ ) piles[i].Remove();

		var model = WhiteRP.Config.MoneyModels.Where( x => x.Key <= amount ).OrderByDescending( x => x.Key ).Select( x => x.Value ).FirstOrDefault() ?? "models/whiterp/money_notes.vmdl";
		var pile = Spawn<RPMoneyPile>( L( "money" ), model, position, null, x =>
		{
			x.Amount = amount;
			x.Expires = WhiteRP.Config.MoneyRemoveTime;
			x.WorldRotation = Rotation.FromYaw( yaw ?? Game.Random.Float( 0, 360 ) );
		}, WhiteRP.Config.MoneyScale );
		return pile;
	}

	internal static void Eat( PlayerData ply, int energy ) => ply.RPHunger = Math.Clamp( ply.RPHunger + energy, 0, 100 );

	internal static void RemoveAll( PlayerData ply )
	{
		foreach ( var item in Items( ply ).ToArray() ) item.Remove();
	}

	/// <summary>Removes what a player built with the Q menu: props, tools, NPCs, weapons on the ground. Host only.</summary>
	internal static int RemoveBuilds( Guid owner )
	{
		if ( owner == Guid.Empty ) return 0;
		var builds = Game.ActiveScene.GetComponentsInChildren<Ownable>( true ).Where( x => x.OwnedBy( owner ) && !x.GameObject.FindPlayer().IsValid() ).Select( x => x.GameObject ).ToList();
		foreach ( var go in builds ) if ( go.IsValid() ) go.Destroy();
		return builds.Count;
	}

	/// <summary>After a job change, removes what the new job is not allowed to have.</summary>
	internal static void RemoveForbidden( PlayerData ply )
	{
		foreach ( var item in Items( ply ).ToArray() )
			if ( item.Definition is { Allowed.Count: > 0 } definition && !definition.Allowed.Any( x => WhiteRP.GetJob( x ) == ply.RPJob ) ) item.Remove();
	}
}
