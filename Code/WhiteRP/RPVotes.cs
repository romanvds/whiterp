/// <summary>
/// The votes and the questions. The host keeps the count, players answer yes or no.
/// </summary>
public static class RPVotes
{
	public record Shown( int Id, string Question, RealTimeUntil End, float Duration );

	/// <summary>On the client: the questions waiting for an answer.</summary>
	public static readonly List<Shown> Pending = new();

	sealed class Vote
	{
		public int Id;
		public PlayerData Subject;
		public HashSet<PlayerData> Waiting;
		public int Yes, No;
		public RealTimeUntil End;
		public Action<bool> Result;
		/// <summary>Called at each answer, with the player.</summary>
		public Action<PlayerData, bool> Answered;
	}

	static readonly List<Vote> _votes = new();
	static int _nextId;
	internal static int LastId => _nextId;

	internal static void Reset()
	{
		_votes.Clear();
		Pending.Clear();
	}

	public static void Start( string question, IEnumerable<PlayerData> voters, Action<bool> result, float seconds = 0 ) => Create( null, question, voters, result, null, seconds );

	/// <summary>Only one vote at a time about the same player. Returns false if there already is one.</summary>
	internal static bool StartFor( PlayerData subject, string question, IEnumerable<PlayerData> voters, Action<bool> result )
	{
		if ( _votes.Any( x => x.Subject == subject ) ) return false;
		Create( subject, question, voters, result, null, 0 );
		return true;
	}

	/// <summary>Asks everyone a question, with one answer per player.</summary>
	internal static void Ask( string question, IEnumerable<PlayerData> players, Action<PlayerData, bool> answered, Action finished, float seconds = 0 )
		=> Create( null, question, players, _ => finished?.Invoke(), answered, seconds );

	static void Create( PlayerData subject, string question, IEnumerable<PlayerData> voters, Action<bool> result, Action<PlayerData, bool> answered, float seconds )
	{
		Assert.True( Networking.IsHost );
		if ( seconds <= 0 ) seconds = WhiteRP.Config.VoteTime;
		var vote = new Vote { Id = ++_nextId, Subject = subject, Waiting = voters.ToHashSet(), End = seconds, Result = result, Answered = answered };
		_votes.Add( vote );
		var connections = vote.Waiting.Select( x => x.Network.Owner ).Where( x => x is not null ).ToList();
		if ( connections.Count == 0 ) return;
		using ( Rpc.FilterInclude( connections ) ) RpcShow( vote.Id, question, seconds );
	}

	internal static void Tick()
	{
		foreach ( var vote in _votes.ToArray() )
		{
			if ( vote.End > 0 && vote.Waiting.Any( x => x.IsValid() ) ) continue;
			_votes.Remove( vote );
			RpcHide( vote.Id );
			try { vote.Result?.Invoke( vote.Yes > vote.No ); }
			catch ( Exception e ) { Log.Error( e, "[WhiteRP] Error after a vote" ); }
		}
	}

	internal static void Answer( PlayerData ply, int id, bool yes )
	{
		var vote = _votes.FirstOrDefault( x => x.Id == id );
		if ( vote is null || !vote.Waiting.Remove( ply ) ) return;
		if ( yes ) vote.Yes++; else vote.No++;
		vote.Answered?.Invoke( ply, yes );
	}

	[Rpc.Host]
	static void RpcAnswer( int id, bool yes )
	{
		if ( PlayerData.For( Rpc.Caller ) is { } ply && ply.IsValid() ) Answer( ply, id, yes );
	}

	/// <summary>Answers the oldest question.</summary>
	public static void Reply( bool yes )
	{
		if ( Pending.Count == 0 ) return;
		var vote = Pending[0];
		Pending.RemoveAt( 0 );
		RpcAnswer( vote.Id, yes );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void RpcShow( int id, string question, float seconds ) => Pending.Add( new( id, question, seconds, seconds ) );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	static void RpcHide( int id ) => Pending.RemoveAll( x => x.Id == id );
}
