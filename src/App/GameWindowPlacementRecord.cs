using System.Runtime.Serialization;

[DataContract]
internal sealed class GameWindowPlacementRecord
{
	[DataMember]
	public int Left;

	[DataMember]
	public int Top;

	[DataMember]
	public int ProcessId;

	[DataMember]
	public string StartedAt;
}
