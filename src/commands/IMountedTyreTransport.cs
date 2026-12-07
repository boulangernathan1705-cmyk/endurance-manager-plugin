using System.Threading;
using System.Threading.Tasks;

namespace EnduranceManager.Commands;

public interface IMountedTyreTransport
{
	Task<MountedTyreState> ReadMountedTyres(CancellationToken ct);
}
