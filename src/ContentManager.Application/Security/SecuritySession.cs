namespace ContentManager.Application.Security;

public sealed class SecuritySession : ISecuritySession
{
    private readonly object _sync = new();
    private bool _isAuthenticated;
    private bool _isLocked;
    private DateTimeOffset? _loginTimeUtc;

    public bool IsAuthenticated
    {
        get
        {
            lock (_sync)
            {
                return _isAuthenticated;
            }
        }
    }

    public bool IsLocked
    {
        get
        {
            lock (_sync)
            {
                return _isLocked;
            }
        }
    }

    public DateTimeOffset? LoginTimeUtc
    {
        get
        {
            lock (_sync)
            {
                return _loginTimeUtc;
            }
        }
    }

    public event EventHandler<SecuritySessionChangedEventArgs>? Changed;

    public void Establish()
    {
        var now = DateTimeOffset.UtcNow;
        lock (_sync)
        {
            _isAuthenticated = true;
            _isLocked = false;
            _loginTimeUtc = now;
        }

        Changed?.Invoke(this, new SecuritySessionChangedEventArgs(true, false));
    }

    public void Lock()
    {
        lock (_sync)
        {
            if (!_isAuthenticated || _isLocked)
            {
                return;
            }

            _isLocked = true;
        }

        Changed?.Invoke(this, new SecuritySessionChangedEventArgs(true, true));
    }

    public void Unlock()
    {
        lock (_sync)
        {
            if (!_isAuthenticated || !_isLocked)
            {
                return;
            }

            _isLocked = false;
        }

        Changed?.Invoke(this, new SecuritySessionChangedEventArgs(true, false));
    }

    public void Clear()
    {
        lock (_sync)
        {
            _isAuthenticated = false;
            _isLocked = false;
            _loginTimeUtc = null;
        }

        Changed?.Invoke(this, new SecuritySessionChangedEventArgs(false, false));
    }

}

public sealed class SecuritySessionChangedEventArgs(bool isAuthenticated, bool isLocked) : EventArgs
{
    public bool IsAuthenticated { get; } = isAuthenticated;

    public bool IsLocked { get; } = isLocked;
}
