namespace ContentManager.Application.Settings;

public sealed class SettingsValidationException(string message) : Exception(message);

public sealed class SettingsStoreException(string message, Exception? innerException = null)
    : Exception(message, innerException);
