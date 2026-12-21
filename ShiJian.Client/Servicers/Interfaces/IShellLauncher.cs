using System.Threading;
using System.Threading.Tasks;

namespace ShiJian.Client.Servicers.Interfaces;

public interface IShellLauncher
{
    Task<bool> EnsureBackendReadyAsync(CancellationToken cancellationToken = default);
}
