namespace EnduranceManager.Commands;

public sealed class CommandFunction
{
	public string Id;

	public string Family;

	public string Group;

	public string Label;

	public FunctionKind Kind;

	public string LmuControl;

	public string PitCommand;

	public string ApiPath;

	public string Modifiers;

	public string SeatId;

	public bool DefaultVisible;

	// « Voiture - TC suivant »: the role's name without its prefix (Identity.cs).
	public string RoleSuffix => Family + " - " + Label;

	public string Role => Identity.Role(RoleSuffix);
}
