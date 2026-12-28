/// <summary>
/// Base of everything created in whiterpmodification.
/// </summary>
public abstract class RPDefinition
{
	public string Name { get; set; }
	/// <summary>The name in the language of the server. Name itself never changes.</summary>
	public string Label => RPLanguage.Get( Name );
	/// <summary>Smaller = higher in the menus.</summary>
	public int SortOrder { get; set; } = 100;
	/// <summary>The whiterpmodification file that created it.</summary>
	internal string File { get; set; }
}

public class RPJob : RPDefinition
{
	/// <summary>Short unique name, no space. Also the command: /police</summary>
	public string Command { get; set; }
	public string Description { get; set; } = "";
	/// <summary>Color as #rrggbb.</summary>
	public string Color { get; set; } = "#7fb069";
	/// <summary>Icon, to pick on fonts.google.com/icons</summary>
	public string Icon { get; set; } = "person";
	public string Category { get; set; } = "Other";
	/// <summary>Weapons given, on top of WhiteRP.Config.DefaultWeapons.</summary>
	public List<string> Weapons { get; set; } = new();
	/// <summary>Ammo given. Example: { "ammo/9mm.ammo", 60 }</summary>
	public Dictionary<string, int> Ammo { get; set; } = new();
	/// <summary>Outfit of the job. Empty = the player keeps the clothes of their avatar.</summary>
	public List<string> Clothes { get; set; } = new();
	/// <summary>0 = unlimited. Between 0 and 1 = share of the players (0.2 = 20 %).</summary>
	public float Max { get; set; }
	public int Salary { get; set; } = 45;
	/// <summary>Minimum rank level: 0 everybody, 1 moderator, 2 admin, 3 superadmin.</summary>
	public int Admin { get; set; }
	/// <summary>The other players vote before the job is given.</summary>
	public bool Vote { get; set; }
	public bool HasLicense { get; set; }
	public bool CanDemote { get; set; } = true;
	/// <summary>Can arrest, search and mark as wanted.</summary>
	public bool Police { get; set; }
	/// <summary>Police who approve warrants when there is no mayor.</summary>
	public bool Chief { get; set; }
	/// <summary>Can write the laws, start a curfew and a lottery.</summary>
	public bool Mayor { get; set; }
	/// <summary>Can heal other players.</summary>
	public bool Medic { get; set; }
	/// <summary>Feeds the city: without one, hunger stops (HungerNeedsCook).</summary>
	public bool Cook { get; set; }
	/// <summary>Accepts contracts for money.</summary>
	public bool Hitman { get; set; }
	/// <summary>Can lockpick doors.</summary>
	public bool Lockpick { get; set; }
	public int Health { get; set; }
	public int Armor { get; set; }
	/// <summary>0 = normal speed of the server.</summary>
	public float WalkSpeed { get; set; }
	public float RunSpeed { get; set; }
	/// <summary>One of these jobs is needed before taking this one.</summary>
	public List<string> NeedToChangeFrom { get; set; } = new();
	/// <summary>Free condition. Example: ply => ply.RPMoney > 1000</summary>
	public Func<PlayerData, bool> CustomCheck { get; set; }
	public string CustomCheckFail { get; set; }
	/// <summary>Called on the host at each respawn with this job.</summary>
	public Action<PlayerData> PlayerSpawn { get; set; }

	public Color GetColor() => global::Color.Parse( Color ) ?? global::Color.White;
}

/// <summary>
/// What everything on sale has in common.
/// </summary>
public abstract class RPBuyable : RPDefinition
{
	public string Description { get; set; } = "";
	public string Category { get; set; } = "Other";
	public string Model { get; set; }
	public int Price { get; set; }
	/// <summary>Commands of the jobs that can buy it. Empty = everybody.</summary>
	public List<string> Allowed { get; set; } = new();
	public Func<PlayerData, bool> CustomCheck { get; set; }
	public string CustomCheckFail { get; set; }
}

public class RPShipment : RPBuyable
{
	/// <summary>The prefab of the weapon.</summary>
	public string Weapon { get; set; }
	/// <summary>Number of weapons in the crate.</summary>
	public int Amount { get; set; } = 10;
	/// <summary>Also sold one by one.</summary>
	public bool Separate { get; set; }
	public int PriceSeparate { get; set; }
	/// <summary>Only sold one by one.</summary>
	public bool NoShip { get; set; }
	/// <summary>Jobs that can buy it one by one. Empty = same as Allowed.</summary>
	public List<string> AllowedSeparate { get; set; } = new();
}

public class RPEntity : RPBuyable
{
	/// <summary>Short unique name: /buy printer</summary>
	public string Command { get; set; }
	public int Max { get; set; } = 1;
	public int Health { get; set; } = 100;
	public float Scale { get; set; } = 1;
	public string Tint { get; set; } = "#ffffff";
	/// <summary>Money printed each time. 0 = not a printer.</summary>
	public int PrintAmount { get; set; }
	/// <summary>Where the banknotes come out, in inches from the bottom of the model: forward, left, up.</summary>
	public Vector3 PrintOffset { get; set; }
	/// <summary>Seconds between two prints. 0 = server setting.</summary>
	public float PrintTime { get; set; }
	/// <summary>
	/// What this machine makes: the Command of another entity, or the prefab of a weapon. Empty = nothing.
	/// </summary>
	public string Product { get; set; }
	/// <summary>What making it costs, paid by the owner.</summary>
	public int ProductCost { get; set; }
	/// <summary>The starting price for the other players. The owner changes it in the K menu.</summary>
	public int ProductPrice { get; set; }
	/// <summary>The highest price. 0 = no limit.</summary>
	public int ProductMaxPrice { get; set; }
	public float ProductTime { get; set; } = 5;
	/// <summary>Not in the shop: made by a machine or given by a module.</summary>
	public bool NotForSale { get; set; }
	/// <summary>Does not fit in the bag.</summary>
	public bool NoBag { get; set; }
	/// <summary>The older name of NoBag.</summary>
	public bool NoPocket { get => NoBag; set => NoBag = value; }
	/// <summary>Found and destroyed by a police search.</summary>
	public bool Illegal { get; set; }
	/// <summary>Text shown when looking at the object.</summary>
	public string UseText { get; set; }
	/// <summary>Called on the host when a player presses E: (player, item) => { }</summary>
	public Action<PlayerData, RPItem> OnUse { get; set; }
	/// <summary>Called on the host every second.</summary>
	public Action<RPItem> OnThink { get; set; }
	/// <summary>Your own Component to add to the object.</summary>
	public string Component { get; set; }
}

public class RPAmmo : RPBuyable
{
	public string Type { get; set; }
	public int Amount { get; set; } = 30;
}

public class RPFood : RPBuyable
{
	/// <summary>Hunger given back, out of 100.</summary>
	public int Energy { get; set; } = 25;
	public float Scale { get; set; } = 1;
}

public class RPCategory : RPDefinition
{
	/// <summary>jobs, entities, shipments, weapons, ammo or food</summary>
	public string Categorises { get; set; } = "jobs";
	public string Color { get; set; } = "#8a8f98";
}

public class RPAgenda : RPDefinition
{
	/// <summary>Jobs that write the agenda.</summary>
	public List<string> Managers { get; set; } = new();
	/// <summary>Jobs that read it.</summary>
	public List<string> Listeners { get; set; } = new();
	public bool Sees( string job ) => Managers.Contains( job ) || Listeners.Contains( job );
}

/// <summary>A group of jobs: doors, group chat or shared demotion.</summary>
public class RPGroup : RPDefinition
{
	public List<string> Jobs { get; set; } = new();
}

public class RPRank : RPDefinition
{
	public string Title { get; set; }
	public string Color { get; set; } = "#c9ced6";
	/// <summary>You can only act on a lower rank.</summary>
	public int Level { get; set; }
	/// <summary>
	/// kick, ban, goto, bring, freeze, slay, heal, god, noclip, setjob, setmoney, setname, arrest, announce, setrank, map, reload. "*" = everything.
	/// </summary>
	public List<string> Permissions { get; set; } = new();
	/// <summary>Can spawn anything and change the settings of the Sandbox menu.</summary>
	public bool SandboxAdmin { get; set; }

	public bool Can( string permission ) => Permissions.Contains( "*" ) || Permissions.Contains( permission );
}

public class RPCommand : RPDefinition
{
	public string Usage { get; set; } = "";
	public string Help { get; set; } = "";
	public string Category { get; set; } = "General";
	/// <summary>Rank permission needed, or nothing.</summary>
	public string Permission { get; set; }
	public Action<PlayerData, string> Action { get; set; }
}

public class RPTab : RPDefinition
{
	public string Icon { get; set; } = "extension";
	/// <summary>Fills the tab.</summary>
	public Action<Sandbox.UI.Panel> Build { get; set; }
}

/// <summary>
/// What WhiteRP.HookAdd receives. Set Cancel to true to prevent the action.
/// </summary>
public class RPEvent
{
	public string Name { get; init; }
	public PlayerData Player { get; init; }
	/// <summary>The other player, when there is one.</summary>
	public PlayerData Target { get; init; }
	public RPJob Job { get; init; }
	public RPJob OldJob { get; init; }
	public RPBuyable Item { get; init; }
	public GameObject Object { get; init; }
	public long Amount { get; set; }
	public string Text { get; set; }
	public bool Cancel { get; set; }
	public string Reason { get; set; }
}
