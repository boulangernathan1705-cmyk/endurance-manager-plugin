using System;

namespace EnduranceManager.Commands;

public sealed class PreparedKey
{
	public string Control;

	public string Role;

	public string Device;

	public int LmuId;

	public int Button;

	public bool Bridge;

	public DateTime Utc;
}
