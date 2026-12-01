namespace Mp3Editor.Services;

public interface IAccountStore
{
    Task<bool> RegisterAsync(string username, string password, CancellationToken cancellationToken);
    Task<bool> AuthenticateAsync(string username, string password, CancellationToken cancellationToken);
}
