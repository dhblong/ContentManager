namespace ContentManager.Application.Security;

public sealed class SecurityValidationException(string message) : Exception(message);

public sealed class SecurityStoreException(string message, Exception? innerException = null)
    : Exception(message, innerException);
