/// <summary>
/// The settings of the server. Change them in whiterpmodification/whiterp_config/settings.csx
/// </summary>
public class RPSettings
{
	// General
	public string ServerName { get; set; } = "WhiteRP";
	/// <summary>The name of a file of whiterp_language: en, fr, es...</summary>
	public string Language { get; set; } = "en";
	public string Currency { get; set; } = "€";
	public bool CurrencyLeft { get; set; }
	public string DefaultJob { get; set; } = "citizen";
	/// <summary>Reloads whiterpmodification by itself when a file changes.</summary>
	public bool AutoReload { get; set; } = true;
	public bool Logging { get; set; } = true;

	// Money
	public long StartingMoney { get; set; } = 500;
	public float PayDelay { get; set; } = 160;
	public bool DropMoneyOnDeath { get; set; }
	public int DeathFee { get; set; } = 30;
	public int MaxMoneyPiles { get; set; } = 20;
	public float MoneyRemoveTime { get; set; } = 600;
	/// <summary>From which amount each model is shown.</summary>
	public Dictionary<int, string> MoneyModels { get; set; } = new()
	{
		[0] = "models/whiterp/money_notes.vmdl",
		[1000] = "models/whiterp/money_bundle.vmdl",
		[10000] = "models/whiterp/money_stack.vmdl"
	};
	public float MoneyScale { get; set; } = 1.25f;

	// Jobs
	public float ChangeJobTime { get; set; } = 10;
	public float DemoteTime { get; set; } = 120;
	public bool AllowRPNames { get; set; } = true;
	public bool AllowCustomJobs { get; set; } = true;
	public bool AdminBypassJobs { get; set; }
	public List<string> DefaultWeapons { get; set; } = new() { "weapons/fists/fists.prefab", "weapons/physgun/physgun.prefab", "weapons/toolgun/toolgun.prefab", "keys", "bag" };

	// Votes
	public float VoteTime { get; set; } = 20;

	// Doors
	public int DoorCost { get; set; } = 30;
	public int DoorSellPercent { get; set; } = 66;
	public int MaxDoors { get; set; } = 20;
	public float LockpickTime { get; set; } = 12;
	public float DoorRamTime { get; set; } = 3;

	// Building
	/// <summary>Players can only touch their own objects, except admins.</summary>
	public bool PropProtection { get; set; } = true;
	public int MaxKeypads { get; set; } = 4;
	public int MaxSecretDoors { get; set; } = 8;
	public float KeypadMinTime { get; set; } = 3;
	public float KeypadMaxTime { get; set; } = 20;
	public float KeypadCrackTime { get; set; } = 15;
	public int MaxDoorButtons { get; set; } = 4;
	/// <summary>A keypad or a button can leave the door open until the next time.</summary>
	public bool AllowStayOpen { get; set; } = true;
	/// <summary>A fading door can be opened with a key of its owner.</summary>
	public bool AllowFadingDoorKeys { get; set; } = true;
	/// <summary>How far the key works, in units. 0 = everywhere.</summary>
	public float FadingDoorKeyDistance { get; set; } = 1000;
	/// <summary>Seconds to wait before a key or a button can open a door that just closed.</summary>
	public float FadingDoorDelay { get; set; } = 1;

	// Police
	public float JailTime { get; set; } = 120;
	public float WantedTime { get; set; } = 120;
	public float WarrantTime { get; set; } = 120;
	public bool NeedWantedForArrest { get; set; }
	public bool CopsCanArrestCops { get; set; } = true;
	public bool RespawnInJail { get; set; } = true;
	public float ArrestDistance { get; set; } = 130;

	// Mayor
	public bool Lockdown { get; set; } = true;
	public float LockdownDelay { get; set; } = 120;
	public bool Lottery { get; set; } = true;
	public int MinLotteryCost { get; set; } = 30;
	public int MaxLotteryCost { get; set; } = 250;
	public int MaxLaws { get; set; } = 12;
	/// <summary>Law boards the mayor can place. 0 = none.</summary>
	public int MaxLawBoards { get; set; } = 2;
	public List<string> DefaultLaws { get; set; } = new() { "Do not attack other citizens.", "Do not steal or break into homes.", "Money printers are illegal." };

	// Chat: distances in units
	public bool AllTalk { get; set; }
	public bool OOC { get; set; } = true;
	public float TalkDistance { get; set; } = 250;
	public float WhisperDistance { get; set; } = 90;
	public float YellDistance { get; set; } = 550;
	public float MeDistance { get; set; } = 250;

	// Printers
	public float PrinterMinTime { get; set; } = 100;
	public float PrinterMaxTime { get; set; } = 350;
	public bool PrinterOverheat { get; set; } = true;
	/// <summary>One chance out of this number, at each print.</summary>
	public int PrinterOverheatChance { get; set; } = 22;
	/// <summary>How loud a printer hums, from 0 (silent) to 1.</summary>
	public float PrinterVolume { get; set; } = 0.3f;

	// Hunger
	public bool HungerMod { get; set; } = true;
	/// <summary>Hunger only goes down when there is a cook in the city.</summary>
	public bool HungerNeedsCook { get; set; } = true;
	/// <summary>Seconds to lose 1 point of hunger.</summary>
	public float HungerSpeed { get; set; } = 12;
	public int StarveDamage { get; set; } = 2;

	// Players
	public int StartingHealth { get; set; } = 100;
	public float WalkSpeed { get; set; } = 130;
	public float RunSpeed { get; set; } = 280;
	public int MedicHeal { get; set; } = 25;
	public float MedicDelay { get; set; } = 5;
	public bool ShowName { get; set; } = true;
	public bool ShowJob { get; set; } = true;
	public bool ShowHealth { get; set; } = true;

	// Bag
	/// <summary>Number of objects in the bag. 0 = no bag.</summary>
	public int BagSize { get; set; } = 10;
	/// <summary>The objects of others can be put in the bag: it is a theft.</summary>
	public bool BagSteal { get; set; } = true;
	public bool DropBagOnDeath { get; set; } = true;
	// The older names, for the servers made before 0.9.0
	public int PocketSize { get => BagSize; set => BagSize = value; }
	public bool PocketSteal { get => BagSteal; set => BagSteal = value; }
	public bool DropPocketOnDeath { get => DropBagOnDeath; set => DropBagOnDeath = value; }

	// Contracts
	public int HitPrice { get; set; } = 500;
	public int MinHitPrice { get; set; } = 200;
	public int MaxHitPrice { get; set; } = 50000;
	/// <summary>Seconds to finish a contract.</summary>
	public float HitTime { get; set; } = 600;
	/// <summary>Seconds between two contracts of the same customer.</summary>
	public float HitDelay { get; set; } = 120;
	/// <summary>Seconds of peace for a target after a completed contract.</summary>
	public float HitTargetDelay { get; set; } = 300;
	/// <summary>The whole city learns that a contract was done.</summary>
	public bool HitAnnounce { get; set; } = true;

	// Letters, cheques and drugs
	public int MaxLetters { get; set; } = 5;
	public int MaxCheques { get; set; } = 5;
	/// <summary>Damage when taking more before the effect ends.</summary>
	public int OverdoseDamage { get; set; } = 30;

	// Away
	/// <summary>Seconds without moving before being marked as away. 0 = never.</summary>
	public float AfkTime { get; set; } = 600;
	/// <summary>Seconds without moving before losing a job with limited slots. 0 = never.</summary>
	public float AfkDemoteTime { get; set; } = 900;
	/// <summary>Seconds to stand still after /afk.</summary>
	public float AfkDelay { get; set; } = 5;
	/// <summary>An away player cannot be hurt.</summary>
	public bool AfkProtected { get; set; }

	// Purchases and building
	public float BuyDelay { get; set; } = 1;
	public bool PropSpawning { get; set; } = true;
	public bool RemoveOnDisconnect { get; set; } = true;
	/// <summary>Sandbox settings applied at the start.</summary>
	public Dictionary<string, string> ConsoleVars { get; set; } = new()
	{
		["sandbox.allow.noclip"] = "false",
		["sandbox.allow.godmode"] = "false",
		["sandbox.allow.physgunplayers"] = "false",
		["sandbox.reequiplast"] = "false",
		["sandbox.limit.props"] = "40",
		["sandbox.limit.dynamite"] = "0",
		["sandbox.limit.explosives"] = "0"
	};

	// Interface
	public bool HudEnabled { get; set; } = true;
	public string AccentColor { get; set; } = "#d9a441";
	public string PanelColor { get; set; } = "#15171bf2";
	public string PanelLightColor { get; set; } = "#20242b";
	public string TextColor { get; set; } = "#eceae4";
	public string MoneyColor { get; set; } = "#8fc46a";
	public string HealthColor { get; set; } = "#c8463c";
	public string ArmorColor { get; set; } = "#4b83c4";
	public string HungerColor { get; set; } = "#d58a35";
	/// <summary>The round map at the top right, and the large one.</summary>
	public bool MiniMap { get; set; } = true;
	public bool BigMap { get; set; } = true;
	public float MiniMapSize { get; set; } = 220;
	/// <summary>Distance shown from the player to the edge, in units. Each player can then zoom in or out in the menu.</summary>
	public float MiniMapZoom { get; set; } = 3000;
	/// <summary>The map turns with the player. False = the north stays up.</summary>
	public bool MiniMapRotate { get; set; } = true;
	/// <summary>Text shown at the top of the help.</summary>
	public string HelpText { get; set; } = "Welcome! Pick a job, earn money and follow the laws of the city.";
}
