// author: Jay, Josh
// I would like to acknowledge that we partially had the help of ai usage for this section of code.

namespace Mp3Editor.Services;

public interface IAccountStore
{
    Task<bool> RegisterAsync(string username, string password, CancellationToken cancellationToken);
    Task<bool> AuthenticateAsync(string username, string password, CancellationToken cancellationToken);
}
