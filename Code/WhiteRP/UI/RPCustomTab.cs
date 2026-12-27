using Sandbox.UI;

namespace WhiteRPUI;

/// <summary>
/// A tab added by WhiteRP.AddF4Tab.
/// </summary>
public sealed class RPCustomTab : Panel
{
	[Parameter] public string Name { get; set; }
	bool _built;

	public RPCustomTab() => AddClass( "custom scroll" );

	public override void Tick()
	{
		base.Tick();
		if ( _built || WhiteRP.Tabs.FirstOrDefault( x => x.Name == Name ) is not { } tab ) return;
		_built = true;
		try { tab.Build?.Invoke( this ); }
		catch ( Exception e ) { Log.Error( e, $"[WhiteRP] Error in the tab {Name}" ); }
	}
}
