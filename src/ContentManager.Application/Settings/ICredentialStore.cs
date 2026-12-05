using System.Security;

namespace ContentManager.Application.Settings;

public interface ICredentialStore
{
    bool Contains(string target);

    SecureString? Read(string target);

    void Save(string target, SecureString secret);

    void Delete(string target);
}
