/// <summary>
/// A letter on the ground. E opens it for whoever reads it.
/// </summary>
public sealed class RPLetter : RPItem
{
	public const int MaxLength = 600;

	[Sync( SyncFlags.FromHost )] public string Text { get; set; }
	/// <summary>Empty = anonymous letter.</summary>
	[Sync( SyncFlags.FromHost )] public string Signature { get; set; }

	internal override bool CanChangeOwner => false;
	protected override string Icon => "mail";
	protected override string Describe() => string.IsNullOrEmpty( Signature ) ? RPLanguage.Get( "E: read" ) : $"{RPLanguage.Get( "From {0}", Signature )} - {RPLanguage.Get( "E: read" )}";

	protected override bool OnPress()
	{
		WhiteRPUI.RPInterface.Read( this );
		return true;
	}

	protected override void OnUse( PlayerData ply ) { }

	/// <summary>Tearing up a letter: anyone can do it, as with a real one.</summary>
	[Rpc.Host]
	public void RpcTear()
	{
		if ( Gone || PlayerData.For( Rpc.Caller ) is not { RPArrested: false } ply ) return;
		if ( WhiteRP.Body( ply ) is { } body && body.EyeTransform.Position.Distance( WorldPosition ) <= 200 ) Remove();
	}

	/// <summary>Writes a letter and puts it in front of the player.</summary>
	public static RPLetter Write( PlayerData ply, string text, bool signed, Vector3 position )
	{
		text = text?.Trim().Truncate( MaxLength );
		if ( string.IsNullOrEmpty( text ) ) return null;
		if ( RPShop.Items( ply ).OfType<RPLetter>().Count() >= WhiteRP.Config.MaxLetters ) { RPActions.Refuse( ply, RPLanguage.Get( "item_max", WhiteRP.Config.MaxLetters ) ); return null; }
		var e = new RPEvent { Name = "LetterWritten", Player = ply, Text = text };
		if ( !WhiteRP.HookRun( e ) ) { RPActions.Refuse( ply, RPLanguage.Get( e.Reason ?? "not_allowed" ) ); return null; }
		RPActions.Report( $"{ply.RPName} writes a letter{(signed ? "" : " (anonymous)")}: {e.Text}" );
		return RPShop.Spawn<RPLetter>( RPLanguage.Get( "Letter" ), "models/whiterp/letter.vmdl", position, ply, x =>
		{
			x.Text = e.Text;
			x.Signature = signed ? ply.RPName : null;
			x.OwnerName = null;
			x.WorldRotation = Rotation.FromYaw( Facing( ply ) );
		} );
	}

	/// <summary>The paper faces the way of the writer.</summary>
	internal static float Facing( PlayerData ply ) => WhiteRP.Body( ply )?.EyeTransform.Rotation.Angles().yaw ?? 0;
}

/// <summary>
/// A cheque. The money is held right away: only the receiver can cash it, and the author can tear it up.
/// </summary>
public sealed class RPCheque : RPItem
{
	[Sync( SyncFlags.FromHost )] public long Amount { get; set; }
	[Sync( SyncFlags.FromHost )] public string Recipient { get; set; }
	public long RecipientId { get; set; }
	bool _cashed;

	internal override bool CanChangeOwner => false;
	protected override string Icon => "request_quote";
	protected override string Describe() => $"{RPLanguage.Get( "{0} for {1}", WhiteRP.FormatMoney( Amount ), Recipient )} - {RPLanguage.Get( "From {0}", OwnerName )}";

	protected override void OnUse( PlayerData ply )
	{
		if ( ply.RPSteamId == RecipientId )
		{
			var owner = Owner;
			if ( !RPActions.Give( ply, Amount ) ) return;
			_cashed = true;
			RPActions.Unhold( owner, Amount, false );
			Remove();
			RPActions.Notify( ply, RPLanguage.Get( "You cashed the cheque: +{0}", WhiteRP.FormatMoney( Amount ) ), "payments" );
			RPActions.Notify( owner, RPLanguage.Get( "{0} cashed your cheque of {1}.", ply.RPName, WhiteRP.FormatMoney( Amount ) ), "payments" );
			RPActions.Report( $"{ply.RPName} cashes a cheque of {Amount} from {OwnerName}" );
			return;
		}
		if ( ply.RPSteamId != OwnerId ) { RPActions.Refuse( ply, RPLanguage.Get( "This cheque is for {0}.", Recipient ) ); return; }
		Remove();
		RPActions.Notify( ply, RPLanguage.Get( "Cheque torn up: +{0}", WhiteRP.FormatMoney( Amount ) ), "payments" );
	}

	/// <summary>Torn, burnt or removed by an admin: the money goes back to the author.</summary>
	protected override void OnRemoved()
	{
		if ( !_cashed ) RPActions.Unhold( Owner, Amount, true );
	}

	public static RPCheque Write( PlayerData ply, PlayerData target, long amount, Vector3 position )
	{
		if ( !target.IsValid() || target == ply ) { RPActions.Refuse( ply, RPLanguage.Get( "not_self" ) ); return null; }
		if ( RPShop.Items( ply ).OfType<RPCheque>().Count() >= WhiteRP.Config.MaxCheques ) { RPActions.Refuse( ply, RPLanguage.Get( "item_max", WhiteRP.Config.MaxCheques ) ); return null; }
		var e = new RPEvent { Name = "ChequeWritten", Player = ply, Target = target, Amount = amount };
		if ( !WhiteRP.HookRun( e ) || e.Amount <= 0 ) { RPActions.Refuse( ply, RPLanguage.Get( e.Reason ?? "not_allowed" ) ); return null; }
		if ( !RPActions.Hold( ply, e.Amount ) ) { RPActions.Refuse( ply, RPLanguage.Get( "need_money", WhiteRP.FormatMoney( e.Amount ) ) ); return null; }

		var cheque = RPShop.Spawn<RPCheque>( RPLanguage.Get( "Cheque" ), "models/whiterp/cheque.vmdl", position, ply, x =>
		{
			x.Amount = e.Amount;
			x.Recipient = target.RPName;
			x.RecipientId = target.RPSteamId;
			x.WorldRotation = Rotation.FromYaw( RPLetter.Facing( ply ) );
		} );
		if ( cheque is null ) { RPActions.Unhold( ply, e.Amount, true ); return null; }
		RPActions.Notify( ply, RPLanguage.Get( "Cheque of {0} for {1}. E: tear it up.", WhiteRP.FormatMoney( e.Amount ), target.RPName ), "request_quote" );
		RPActions.Report( $"{ply.RPName} writes a cheque of {e.Amount} for {target.RPName}" );
		return cheque;
	}
}
