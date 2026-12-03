namespace DeepDimmer;

/// <summary>Contains application identity, IPC synchronization names, and file-format values shared across features.</summary>
internal static class AppConstants
{
    internal const bool IsLogEnabled = true;

    public const bool PublishMode = false;
    public const string AppTitle = "DeepDimmer";
    public const string CommentPrefix = "#";
    public const string KeyValueSeparator = "=";

    public const string SingleInstanceMutexName = @"Local\DeepDimmer_SingleInstanceMutex";
    public const string ShowSettingsEventName = @"Local\DeepDimmer_ShowSettingsEvent";

    public static readonly string ThisExePath = Environment.ProcessPath!;
    public static readonly string ThisExeFolder = Path.GetDirectoryName(ThisExePath)!;
    public static readonly string ConfigFileName = Path.Combine(AppPaths.UserData, "settings.txt");
}
