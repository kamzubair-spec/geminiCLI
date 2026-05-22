namespace GeminiCliChatTester;

public static class Settings
{
    public static string Get(string name, string fallback = "")
    {
        return FirstNonBlank(
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process),
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User),
            Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine),
            fallback);
    }

    private static string FirstNonBlank(params string?[] values)
    {
        return values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? string.Empty;
    }
}
