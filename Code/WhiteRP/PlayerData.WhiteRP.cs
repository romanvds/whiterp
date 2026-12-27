/// <summary>
/// The WhiteRP part of a player. Only the host changes these values, through RPActions.
/// </summary>
public sealed partial class PlayerData
{
	[Sync( SyncFlags.FromHost )] public long RPMoney { get; internal set; }
	[Sync( SyncFlags.FromHost )] public string RPJobCommand { get; internal set; }
	/// <summary>Title chosen with /job. Empty = the name of the job.</summary>
	[Sync( SyncFlags.FromHost )] public string RPJobTitle { get; internal set; }
	/// <summary>Name chosen with /rpname. Empty = Steam name.</summary>
	[Sync( SyncFlags.FromHost )] public string RPCustomName { get; internal set; }
	[Sync( SyncFlags.FromHost )] public bool RPLicense { get; internal set; }
	/// <summary>Why the player is wanted. Empty = not wanted.</summary>
	[Sync( SyncFlags.FromHost )] public string RPWantedReason { get; internal set; }
	[Sync( SyncFlags.FromHost )] public bool RPArrested { get; internal set; }
	[Sync( SyncFlags.FromHost )] public TimeUntil RPJailLeft { get; internal set; }
	[Sync( SyncFlags.FromHost )] public float RPHunger { get; internal set; } = 100;
	[Sync( SyncFlags.FromHost )] public string RPRankName { get; internal set; }
	[Sync( SyncFlags.FromHost )] public bool RPFrozen { get; internal set; }
	/// <summary>The current action (lockpicking...). Empty = nothing.</summary>
	[Sync( SyncFlags.FromHost )] public string RPWorkLabel { get; internal set; }
	[Sync( SyncFlags.FromHost )] public float RPWorkTime { get; internal set; }
	[Sync( SyncFlags.FromHost )] public TimeUntil RPWorkLeft { get; internal set; }
	/// <summary>Dazed by a baton: white screen and slow steps.</summary>
	[Sync( SyncFlags.FromHost )] public float RPStunTime { get; internal set; }
	[Sync( SyncFlags.FromHost )] public TimeUntil RPStunLeft { get; internal set; }

	/// <summary>The names of what is in the pocket.</summary>
	[Sync( SyncFlags.FromHost )] public NetList<string> RPPocket { get; set; } = new();
	[Sync( SyncFlags.FromHost )] public bool RPAfk { get; internal set; }
	/// <summary>The effect of a drug, then the tiredness.</summary>
	[Sync( SyncFlags.FromHost )] public float RPDrugTime { get; internal set; }
	[Sync( SyncFlags.FromHost )] public TimeUntil RPDrugLeft { get; internal set; }
	[Sync( SyncFlags.FromHost )] public float RPDrugSpeed { get; internal set; } = 1;
	[Sync( SyncFlags.FromHost )] public bool RPTired { get; internal set; }
	/// <summary>The hitman's contract: the name of the target, empty = none.</summary>
	[Sync( SyncFlags.FromHost )] public string RPHitTarget { get; internal set; }
	[Sync( SyncFlags.FromHost )] public long RPHitReward { get; internal set; }
	[Sync( SyncFlags.FromHost )] public TimeUntil RPHitLeft { get; internal set; }
	/// <summary>The price they ask. 0 = the price of the server.</summary>
	[Sync( SyncFlags.FromHost )] public long RPHitPrice { get; internal set; }

	public RPJob RPJob => WhiteRP.GetJob( RPJobCommand ) ?? WhiteRP.DefaultJob;
	public string RPJobName => string.IsNullOrEmpty( RPJobTitle ) ? RPJob.Label : RPJobTitle;
	public string RPName => !string.IsNullOrEmpty( RPCustomName ) ? RPCustomName : Network.Owner?.DisplayName ?? GameObject.Name;
	public bool RPWorking => !string.IsNullOrEmpty( RPWorkLabel );
	public bool RPStunned => RPStunTime > 0 && RPStunLeft > 0;
	public bool RPDrugged => RPDrugTime > 0 && RPDrugLeft > 0;
	public bool RPWanted => !string.IsNullOrEmpty( RPWantedReason );
	public bool RPIsCop => RPJob is { } job && (job.Police || job.Chief || job.Mayor);
	public RPRank RPRank => RPAdmin.Rank( RPRankName );
	public long RPSteamId => RPHostSteamId != 0 ? RPHostSteamId : (long)(Network.Owner?.SteamId ?? default);

	// Host only
	internal long RPHostSteamId;
	internal RealTimeUntil RPNextPay;
	internal RealTimeUntil RPNextJob;
	internal RealTimeUntil RPNextBuy;
	internal RealTimeUntil RPNextHeal;
	internal RealTimeUntil RPNextHunger;
	internal RealTimeUntil RPWantedEnd;
	internal RealTimeUntil RPWarrantEnd;
	internal float RPCommandBudget = 10;
	internal readonly Dictionary<string, RealTimeUntil> RPJobBans = new();
	/// <summary>The weapons given by the job: they cannot be dropped.</summary>
	internal readonly HashSet<Guid> RPJobWeapons = new();
	/// <summary>The confiscated weapons: the prefab and the bullets left in the magazine.</summary>
	internal readonly List<(string Prefab, int Clip)> RPConfiscated = new();
	internal Vector3? RPReturnTo;
	internal readonly List<global::RPPocket.Entry> RPPocketItems = new();
	/// <summary>Money held for a cheque or a contract: still theirs as long as nobody received it.</summary>
	internal long RPHeld;
	internal float RPDrugGuard;
	internal float RPDrugAfter;
	internal RealTimeUntil RPNextHit;
	internal RealTimeUntil RPHitRest;
	internal RealTimeSince RPActive;
	internal Vector3 RPLastPlace;
	internal Rotation RPLastLook;
	internal bool RPDirty;
	/// <summary>The profile could not be read: never overwrite it.</summary>
	internal bool RPSaveBlocked;
}
